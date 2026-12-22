using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace AIDataAnalyst.Infrastructure.Persistence;

/// <summary>
/// Builds a context for the EF Core command-line tools.
/// </summary>
/// <remarks>
/// <para>
/// Without this, <c>dotnet ef migrations add</c> has to start the API host to find a context, which
/// means it needs every environment variable the application needs and fails on a developer machine
/// that has no database configured yet. This factory needs nothing but a connection string, and
/// falls back to the Compose defaults so a first migration can be created on a clean checkout.
/// </para>
/// <para>
/// It is used only by the tooling; the running application always builds its context from dependency
/// injection.
/// </para>
/// </remarks>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    private const string FallbackConnectionString =
        "Host=localhost;Port=5432;Database=aidataanalyst;Username=postgres;Password=postgres";

    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString =
            configuration.GetConnectionString(DependencyInjection.ConnectionStringName)
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? FallbackConnectionString;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .Options;

        return new ApplicationDbContext(options);
    }
}
