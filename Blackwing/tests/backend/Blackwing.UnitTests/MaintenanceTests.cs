using Blackwing.Api.Features.Maintenance;

namespace Blackwing.UnitTests;

public sealed class MaintenanceTests
{
    private static readonly TimeZoneInfo Madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");

    [Fact]
    public void Ordinary_arguments_start_the_web_host()
    {
        string[] args = ["--contentRoot", "/app"];
        Assert.Null(MaintenanceCommand.Parse(args, out var hostArgs, out var error));
        Assert.Null(error);
        Assert.Same(args, hostArgs);
    }

    [Fact]
    public void Maintenance_commands_take_their_options_and_pass_the_rest_to_the_host()
    {
        var sweep = MaintenanceCommand.Parse(["maintenance", "sweep-orphans", "--dry-run", "--contentRoot", "/app"], out var hostArgs, out var error);
        Assert.Null(error);
        Assert.Equal(new MaintenanceCommand("sweep-orphans", DryRun: true, All: false, Parallelism: 2), sweep);
        Assert.Equal(["--contentRoot", "/app"], hostArgs);

        var regenerate = MaintenanceCommand.Parse(["maintenance", "regenerate-derivatives", "--all", "--parallelism", "4"], out hostArgs, out error);
        Assert.Null(error);
        Assert.Equal(new MaintenanceCommand("regenerate-derivatives", DryRun: false, All: true, Parallelism: 4), regenerate);
        Assert.Empty(hostArgs);

        Assert.Equal("backup", MaintenanceCommand.Parse(["maintenance", "backup"], out _, out _)!.Name);
    }

    [Theory]
    [InlineData("maintenance")]
    [InlineData("maintenance", "restore")]
    [InlineData("maintenance", "regenerate-derivatives", "--parallelism")]
    [InlineData("maintenance", "regenerate-derivatives", "--parallelism", "0")]
    [InlineData("maintenance", "regenerate-derivatives", "--parallelism", "x")]
    public void Malformed_maintenance_commands_are_reported(params string[] args)
    {
        Assert.Null(MaintenanceCommand.Parse(args, out _, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void An_option_of_another_command_is_passed_to_the_host()
    {
        var backup = MaintenanceCommand.Parse(["maintenance", "backup", "--dry-run"], out var hostArgs, out _);
        Assert.False(backup!.DryRun);
        Assert.Equal(["--dry-run"], hostArgs);
    }

    [Theory]
    // 10:00 UTC on 6 Dec 2026 is 11:00 in Madrid: next 03:30 is the following night.
    [InlineData("2026-12-06T10:00:00Z", "2026-12-07T02:30:00Z")]
    // 01:00 UTC is 02:00 in Madrid: 03:30 is still ahead today.
    [InlineData("2026-12-06T01:00:00Z", "2026-12-06T02:30:00Z")]
    // Exactly at the run time: the next run is a day later.
    [InlineData("2026-12-06T02:30:00Z", "2026-12-07T02:30:00Z")]
    // Summer time (UTC+2).
    [InlineData("2027-07-01T12:00:00Z", "2027-07-02T01:30:00Z")]
    public void The_daily_run_happens_at_the_local_time(string now, string expected)
    {
        var utcNow = DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture);
        var delay = MaintenanceWorker.DelayUntilNextRun(utcNow, Madrid, new TimeOnly(3, 30));
        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), utcNow + delay);
    }

    [Fact]
    public void A_run_time_skipped_by_the_spring_change_runs_an_hour_later()
    {
        // 28 Mar 2027: clocks jump from 02:00 to 03:00 in Madrid; 02:30 does not exist.
        var utcNow = new DateTimeOffset(2027, 3, 27, 12, 0, 0, TimeSpan.Zero);
        var delay = MaintenanceWorker.DelayUntilNextRun(utcNow, Madrid, new TimeOnly(2, 30));
        Assert.Equal(new DateTimeOffset(2027, 3, 28, 1, 30, 0, TimeSpan.Zero), utcNow + delay);
    }

    [Fact]
    public void Mirror_copies_new_files_skips_unchanged_ones_and_removes_deleted_ones()
    {
        var root = Path.Combine(Path.GetTempPath(), $"blackwing-mirror-{Guid.NewGuid():N}");
        var source = Path.Combine(root, "source");
        var target = Path.Combine(root, "target");
        try
        {
            Write(Path.Combine(source, "1", "ab", "one.jpg"), "one");
            Write(Path.Combine(source, "1", "cd", "two.png"), "two!");
            Write(Path.Combine(source, "1", "cd", ".two.png.123.tmp"), "partial");

            var first = DirectoryMirror.Mirror(source, target, removeExtra: true, CancellationToken.None);
            Assert.Equal(new MirrorResult(2, 7, 2, 0), first);
            Assert.Equal("two!", File.ReadAllText(Path.Combine(target, "1", "cd", "two.png")));
            Assert.False(File.Exists(Path.Combine(target, "1", "cd", ".two.png.123.tmp")));

            File.Delete(Path.Combine(source, "1", "ab", "one.jpg"));
            Write(Path.Combine(source, "2", "ef", "three.webp"), "3");

            var addOnly = DirectoryMirror.Mirror(source, target, removeExtra: false, CancellationToken.None);
            Assert.Equal(new MirrorResult(2, 5, 1, 0), addOnly);
            Assert.True(File.Exists(Path.Combine(target, "1", "ab", "one.jpg")));

            var full = DirectoryMirror.Mirror(source, target, removeExtra: true, CancellationToken.None);
            Assert.Equal(new MirrorResult(2, 5, 0, 1), full);
            Assert.False(File.Exists(Path.Combine(target, "1", "ab", "one.jpg")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Mirror_of_a_missing_source_empties_the_target()
    {
        var root = Path.Combine(Path.GetTempPath(), $"blackwing-mirror-{Guid.NewGuid():N}");
        try
        {
            Write(Path.Combine(root, "target", "1", "ab", "old.jpg"), "old");
            var result = DirectoryMirror.Mirror(Path.Combine(root, "missing"), Path.Combine(root, "target"), removeExtra: true, CancellationToken.None);
            Assert.Equal(new MirrorResult(0, 0, 0, 1), result);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
