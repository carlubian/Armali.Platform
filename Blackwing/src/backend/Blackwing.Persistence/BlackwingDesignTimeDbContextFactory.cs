using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Blackwing.Persistence;

/// <summary>
/// Used only by <c>dotnet ef</c>. Migrations are generated without a live database,
/// so the connection string is a placeholder unless one is passed with --connection.
/// </summary>
public sealed class BlackwingDesignTimeDbContextFactory : IDesignTimeDbContextFactory<BlackwingDbContext>
{
    public BlackwingDbContext CreateDbContext(string[] args)
    {
        var index = Array.FindIndex(args, value => value.Equals("--connection", StringComparison.OrdinalIgnoreCase));
        var connectionString = index >= 0 && index + 1 < args.Length
            ? args[index + 1]
            : "Host=localhost;Port=5433;Database=blackwing_design;Username=blackwing;Password=blackwing";

        var options = new DbContextOptionsBuilder<BlackwingDbContext>();
        BlackwingDbContextOptions.Configure(options, connectionString);
        return new BlackwingDbContext(options.Options);
    }
}
