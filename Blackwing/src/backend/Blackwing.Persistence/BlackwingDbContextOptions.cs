using Microsoft.EntityFrameworkCore;

namespace Blackwing.Persistence;

public static class BlackwingDbContextOptions
{
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();
    }
}
