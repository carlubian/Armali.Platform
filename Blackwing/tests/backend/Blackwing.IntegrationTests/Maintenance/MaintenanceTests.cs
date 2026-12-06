using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Blackwing.Api.Features.Images.Storage;
using Blackwing.Api.Features.Maintenance;
using Blackwing.IntegrationTests.Infrastructure;
using Blackwing.Persistence;
using Blackwing.Tests.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Blackwing.IntegrationTests.Maintenance;

/// <summary>Backup, orphan sweep, and derivative regeneration against real storage.</summary>
public sealed class MaintenanceTests(PostgresContainerFixture postgres) : ApiTestBase(postgres)
{
    [Fact]
    public async Task Backup_mirrors_originals_incrementally_and_replaces_the_dump()
    {
        var dumper = new FakeDumper();
        await using var factory = new BlackwingApiFactory(Postgres, configureServices: services =>
            services.Replace(ServiceDescriptor.Singleton<IDatabaseDumper>(dumper)));
        using var client = await SignedInUserAsync("backup-user", factory);
        var image = await client.UploadImageAsync(TestImages.Jpeg(), "first.jpg");
        await client.WaitForProcessingAsync(image);
        var original = await OriginalPathAsync(factory, image);
        var backups = Path.Combine(factory.StorageRoot, "backups");
        var mirrored = Path.Combine(backups, "originals", Path.GetRelativePath(Path.Combine(factory.StorageRoot, "images", "originals"), original));

        var first = await RunBackupAsync(factory);
        Assert.Equal(1, first.OriginalFiles);
        Assert.Equal(1, first.OriginalsCopied);
        Assert.Equal(await File.ReadAllBytesAsync(original), await File.ReadAllBytesAsync(mirrored));
        Assert.Equal("dump 1", await File.ReadAllTextAsync(Path.Combine(backups, "db", BackupService.DumpFileName)));
        var summary = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(backups, BackupService.SummaryFileName)));
        Assert.Equal(1, summary.RootElement.GetProperty("originalFiles").GetInt32());

        // A file only in the mirror (its image was deleted) goes; unchanged files are not copied again.
        var stale = Path.Combine(backups, "originals", "999", "ab", $"{Guid.NewGuid():N}.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        await File.WriteAllTextAsync(stale, "gone");
        var second = await RunBackupAsync(factory);
        Assert.Equal(0, second.OriginalsCopied);
        Assert.Equal(1, second.OriginalsRemoved);
        Assert.False(File.Exists(stale));
        Assert.Equal("dump 2", await File.ReadAllTextAsync(Path.Combine(backups, "db", BackupService.DumpFileName)));

        // A failed dump leaves the previous dump and no temporary file.
        dumper.Fail = true;
        await Assert.ThrowsAsync<MaintenanceException>(() => RunBackupAsync(factory));
        Assert.Equal("dump 2", await File.ReadAllTextAsync(Path.Combine(backups, "db", BackupService.DumpFileName)));
        Assert.Single(Directory.GetFiles(Path.Combine(backups, "db")));
    }

    [Fact]
    public async Task Only_one_backup_runs_at_a_time()
    {
        await using var holder = Factory.Services.CreateAsyncScope();
        var database = holder.ServiceProvider.GetRequiredService<BlackwingDbContext>();
        await using var held = await MaintenanceLock.AcquireAsync(database, MaintenanceLock.Backup, "backup", CancellationToken.None);

        await Assert.ThrowsAsync<MaintenanceAlreadyRunningException>(() => RunBackupAsync(Factory));
    }

    [PgDumpFact]
    public async Task Backup_writes_a_pg_dump_that_pg_restore_can_read()
    {
        await using var factory = new BlackwingApiFactory(Postgres, new Dictionary<string, string?>
        {
            ["Blackwing:Maintenance:PgDumpPath"] = PgDumpFactAttribute.PgDump,
        });
        using var client = await SignedInUserAsync("pgdump-user", factory);

        var result = await RunBackupAsync(factory);

        var dump = Path.Combine(factory.StorageRoot, "backups", "db", BackupService.DumpFileName);
        Assert.True(result.DatabaseDumpBytes > 0);
        var header = new byte[5];
        await using (var stream = File.OpenRead(dump))
        {
            await stream.ReadExactlyAsync(header);
        }

        // Custom-format archives start with "PGDMP".
        Assert.Equal("PGDMP"u8.ToArray(), header);
    }

    [Fact]
    public async Task Orphan_sweep_deletes_old_unowned_files_and_keeps_everything_else()
    {
        using var client = await SignedInUserAsync("sweep-user");
        var image = await client.UploadImageAsync(TestImages.Jpeg(), "kept.jpg");
        await client.WaitForProcessingAsync(image);
        var key = await KeyAsync(Factory, image);
        var store = Factory.Services.GetRequiredService<IImageStore>();
        var images = Path.Combine(Factory.StorageRoot, "images");
        var old = DateTime.UtcNow.AddHours(-2);
        foreach (var variant in new[] { ImageVariant.Original, ImageVariant.Thumbnail, ImageVariant.Preview })
        {
            File.SetLastWriteTimeUtc(store.GetPath(key, variant), old);
        }

        var orphanId = Guid.CreateVersion7();
        var orphanKey = new ImageFileKey(key.OwnerId, orphanId, "jpg");
        string Plant(string path, DateTime writtenAt)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "orphan");
            File.SetLastWriteTimeUtc(path, writtenAt);
            return path;
        }

        var orphans = new[]
        {
            Plant(store.GetPath(orphanKey, ImageVariant.Original), old),
            Plant(store.GetPath(orphanKey, ImageVariant.Thumbnail), old),
            Plant(store.GetStagedPath(Guid.CreateVersion7()), old),
            Plant(Path.Combine(Path.GetDirectoryName(store.GetPath(key, ImageVariant.Preview))!, ".interrupted.webp.0a1b.tmp"), old),

            // Another owner's folder holding this image's id is not this image's file.
            Plant(store.GetPath(new ImageFileKey(key.OwnerId + 100, image, key.Extension), ImageVariant.Original), old),
        };
        var fresh = Plant(store.GetPath(new ImageFileKey(key.OwnerId, Guid.CreateVersion7(), "png"), ImageVariant.Original), DateTime.UtcNow);
        var unknown = Plant(Path.Combine(images, "originals", "notes.txt"), old);

        var dryRun = await SweepAsync(Factory, dryRun: true);
        Assert.Equal(orphans.Length, dryRun.OrphansDeleted);
        Assert.All(orphans, path => Assert.True(File.Exists(path)));

        var swept = await SweepAsync(Factory, dryRun: false);
        Assert.Equal(orphans.Length, swept.OrphansDeleted);
        Assert.Equal(1, swept.UnknownFiles);
        Assert.Equal(0, swept.MissingOriginals);
        Assert.Equal(0, swept.MissingDerivatives);
        Assert.All(orphans, path => Assert.False(File.Exists(path)));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(unknown));
        Assert.True(store.Exists(key, ImageVariant.Original));
        Assert.True(store.Exists(key, ImageVariant.Thumbnail));
        Assert.True(store.Exists(key, ImageVariant.Preview));

        File.Delete(store.GetPath(key, ImageVariant.Thumbnail));
        Assert.Equal(1, (await SweepAsync(Factory, dryRun: true)).MissingDerivatives);
    }

    [Fact]
    public async Task Regeneration_renders_missing_derivatives_from_the_original()
    {
        using var client = await SignedInUserAsync("regenerate-user");
        var image = await client.UploadImageAsync(TestImages.Jpeg(640, 480), "regen.jpg");
        await client.WaitForProcessingAsync(image);
        var key = await KeyAsync(Factory, image);
        var store = Factory.Services.GetRequiredService<IImageStore>();
        var thumbnail = await File.ReadAllBytesAsync(store.GetPath(key, ImageVariant.Thumbnail));
        File.Delete(store.GetPath(key, ImageVariant.Thumbnail));
        File.Delete(store.GetPath(key, ImageVariant.Preview));

        var first = await RegenerateAsync(Factory, all: false);
        Assert.Equal(new RegenerationResult(1, 1, 0, 0, 0), first);
        Assert.Equal(TestImages.SizeOf(thumbnail), TestImages.SizeOf(await File.ReadAllBytesAsync(store.GetPath(key, ImageVariant.Thumbnail))));
        Assert.True(store.Exists(key, ImageVariant.Preview));
        using (var served = await client.GetAsync($"/api/images/{image}/preview"))
        {
            Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        }

        Assert.Equal(new RegenerationResult(1, 0, 1, 0, 0), await RegenerateAsync(Factory, all: false));
        Assert.Equal(new RegenerationResult(1, 1, 0, 0, 0), await RegenerateAsync(Factory, all: true));

        File.Delete(store.GetPath(key, ImageVariant.Original));
        File.Delete(store.GetPath(key, ImageVariant.Thumbnail));
        Assert.Equal(new RegenerationResult(1, 0, 0, 1, 0), await RegenerateAsync(Factory, all: false));
    }

    private static async Task<BackupResult> RunBackupAsync(BlackwingApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BackupService>().RunAsync(CancellationToken.None);
    }

    private static async Task<SweepResult> SweepAsync(BlackwingApiFactory factory, bool dryRun)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OrphanSweeper>().SweepAsync(dryRun, CancellationToken.None);
    }

    private static async Task<RegenerationResult> RegenerateAsync(BlackwingApiFactory factory, bool all)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DerivativeRegenerator>().RegenerateAsync(all, parallelism: 2, CancellationToken.None);
    }

    private static async Task<ImageFileKey> KeyAsync(BlackwingApiFactory factory, Guid imageId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<BlackwingDbContext>();
        var image = await database.Images.SingleAsync(entity => entity.Id == imageId);
        return new ImageFileKey(image.OwnerId, image.Id, image.Extension);
    }

    private static async Task<string> OriginalPathAsync(BlackwingApiFactory factory, Guid imageId) =>
        factory.Services.GetRequiredService<IImageStore>().GetPath(await KeyAsync(factory, imageId), ImageVariant.Original);

    private sealed class FakeDumper : IDatabaseDumper
    {
        private int runs;

        public bool Fail { get; set; }

        public async Task DumpAsync(string outputPath, CancellationToken cancellationToken)
        {
            runs++;
            await File.WriteAllTextAsync(outputPath, $"dump {runs}", cancellationToken);
            if (Fail)
            {
                throw new MaintenanceException("The fake dump failed.");
            }
        }
    }
}

/// <summary>
/// A test that runs <c>pg_dump</c> (17). It is skipped when the tool is missing,
/// unless <c>BLACKWING_REQUIRE_PG_DUMP=true</c> (CI), where it must run.
/// <c>BLACKWING_PG_DUMP</c> names the executable (default <c>pg_dump</c> on PATH).
/// </summary>
public sealed class PgDumpFactAttribute : FactAttribute
{
    public PgDumpFactAttribute()
    {
        if (!IsAvailable() && !string.Equals(Environment.GetEnvironmentVariable("BLACKWING_REQUIRE_PG_DUMP"), "true", StringComparison.OrdinalIgnoreCase))
        {
            Skip = "pg_dump is not installed (set BLACKWING_PG_DUMP or install the PostgreSQL 17 client).";
        }
    }

    public static string PgDump => Environment.GetEnvironmentVariable("BLACKWING_PG_DUMP") is { Length: > 0 } path ? path : "pg_dump";

    private static bool IsAvailable()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(PgDump, "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (process is null)
            {
                return false;
            }

            process.WaitForExit(10_000);
            return process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
