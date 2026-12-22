using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace AIDataAnalyst.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API in-process, with PostgreSQL swapped for SQLite and storage in a temp folder.
/// </summary>
/// <remarks>
/// <para>
/// Everything else is the production composition: the same controllers, middleware, validators,
/// background worker, file readers, profiler, sandbox and PDF generator. A test that uploads a file
/// here exercises the same code path a user's upload does, which is the point of an integration
/// test.
/// </para>
/// <para>
/// PostgreSQL is swapped for SQLite so the suite runs anywhere with no database to provision. The
/// model was built for that: JSON columns are only typed <c>jsonb</c> when the provider is Npgsql.
/// </para>
/// </remarks>
public class ApiFactory : WebApplicationFactory<Program>
{
    // An in-memory SQLite database lives only as long as a connection to it is open, so one is held
    // for the lifetime of the factory and shared by every context the application creates.
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly string _storageRoot =
        Path.Combine(Path.GetTempPath(), "aidataanalyst-tests", Guid.NewGuid().ToString("N"));

    public ApiFactory()
    {
        _connection.Open();
    }

    /// <summary>When set, replaces the language model client — used to script model responses.</summary>
    public IChatCompletionClient? ChatClient { get; init; }

    /// <summary>Per-minute budget applied to every rate-limit policy.</summary>
    public int RateLimitPerMinute { get; init; } = 10_000;

    /// <summary>Execution time limit for sandbox queries.</summary>
    public int QueryTimeoutSeconds { get; init; } = 15;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // UseSetting rather than ConfigureAppConfiguration: Program reads several values while it is
        // still registering services, and only host settings are visible that early.
        builder.UseSetting("Database:MigrateOnStartup", "false");
        builder.UseSetting("FileUpload:StorageRootPath", _storageRoot);
        builder.UseSetting("Ai:ApiKey", string.Empty);
        builder.UseSetting("RateLimiting:GlobalPermitsPerMinute", RateLimitPerMinute.ToString());
        builder.UseSetting("RateLimiting:UploadPermitsPerMinute", RateLimitPerMinute.ToString());
        builder.UseSetting("RateLimiting:AiPermitsPerMinute", RateLimitPerMinute.ToString());
        builder.UseSetting("QuerySafety:TimeoutSeconds", QueryTimeoutSeconds.ToString());
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        builder.UseSetting("Serilog:WriteTo:1:Args:path", Path.Combine(_storageRoot, "logs", "test-.log"));

        builder.ConfigureServices(services =>
        {
            ReplaceDatabase(services);

            if (ChatClient is not null)
            {
                services.RemoveAll<IChatCompletionClient>();
                services.AddSingleton(ChatClient);
            }
        });
    }

    private void ReplaceDatabase(IServiceCollection services)
    {
        // EF Core 9 records provider configuration as IDbContextOptionsConfiguration entries; all of
        // them must go, or Npgsql and SQLite end up registered side by side.
        services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();

        services.AddDbContext<ApplicationDbContext>(options => options
            .UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, SqliteModelCustomizer>());
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();

        return host;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
        {
            return;
        }

        _connection.Dispose();
        SqliteConnection.ClearAllPools();

        try
        {
            Directory.Delete(_storageRoot, recursive: true);
        }
        catch (IOException)
        {
            // A file still held open by the OS should not fail the test run.
        }
    }

    /// <summary>
    /// Stores <see cref="DateTimeOffset"/> as a sortable integer on SQLite.
    /// </summary>
    /// <remarks>
    /// SQLite has no native offset-aware timestamp, and EF Core refuses to translate an ORDER BY on
    /// one. PostgreSQL handles them natively, so this lives in the test project rather than in the
    /// production model.
    /// </remarks>
    private sealed class SqliteModelCustomizer : RelationalModelCustomizer
    {
        public SqliteModelCustomizer(ModelCustomizerDependencies dependencies)
            : base(dependencies)
        {
        }

        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);

            foreach (var entity in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entity.GetProperties())
                {
                    if (property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?))
                    {
                        property.SetValueConverter(new DateTimeOffsetToBinaryConverter());
                    }
                }
            }
        }
    }
}
