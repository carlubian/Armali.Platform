using Blackwing.Api.Features.Images.Storage;
using Blackwing.Persistence;
using Blackwing.Persistence.Identity;
using Blackwing.Persistence.Images;
using Microsoft.EntityFrameworkCore;

namespace Blackwing.IntegrationTests.Infrastructure;

/// <summary>
/// Persistence and storage tests without an API host: each test gets its own
/// migrated PostgreSQL database with two users, a temporary storage root, and a
/// <see cref="LocalImageStore"/> on it.
/// </summary>
[Collection(PostgresCollection.Name)]
public abstract class PersistenceTestBase(PostgresContainerFixture postgres) : IAsyncLifetime
{
    private readonly string connectionString = postgres.CreateDatabaseConnectionString();

    protected static readonly DateTimeOffset Now = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    protected string StorageRoot { get; } =
        Path.Combine(Path.GetTempPath(), $"blackwing-persistence-{Guid.NewGuid():N}");

    internal LocalImageStore Store { get; private set; } = null!;

    protected int Alice { get; private set; }

    protected int Bob { get; private set; }

    public async Task InitializeAsync()
    {
        Store = new LocalImageStore(Path.Combine(StorageRoot, "images"));
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
        Alice = await AddUserAsync(context, "alice");
        Bob = await AddUserAsync(context, "bob");
    }

    public async Task DisposeAsync()
    {
        try
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }

        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    protected BlackwingDbContext CreateContext() =>
        new((DbContextOptions<BlackwingDbContext>)BlackwingDbContextOptions
            .Configure(new DbContextOptionsBuilder<BlackwingDbContext>(), connectionString)
            .Options);

    protected static Image NewImage(int ownerId, byte fill = 1, DateTimeOffset? capturedAt = null) => new()
    {
        Id = Guid.CreateVersion7(),
        OwnerId = ownerId,
        Status = ImageStatus.Processing,
        OriginalFileName = "IMG_0001.jpg",
        ContentType = "image/jpeg",
        Extension = "jpg",
        SizeBytes = 1024,
        Sha256 = Enumerable.Repeat(fill, Image.Sha256Length).ToArray(),
        CapturedAt = capturedAt,
        UploadedAt = Now,
    };

    private static async Task<int> AddUserAsync(BlackwingDbContext context, string userName)
    {
        var user = new BlackwingUser
        {
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            DisplayName = userName,
            SecurityStamp = Guid.NewGuid().ToString(),
            CreatedAt = Now,
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }
}
