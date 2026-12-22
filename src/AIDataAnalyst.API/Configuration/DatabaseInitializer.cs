using AIDataAnalyst.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AIDataAnalyst.API.Configuration;

/// <summary>
/// Applies pending EF Core migrations at startup when configured to.
/// </summary>
/// <remarks>
/// <para>
/// Enabled by default for local and container use, where the alternative is that a fresh
/// <c>docker compose up</c> starts an API against an empty database and every request fails with a
/// missing-table error. It can be turned off with <c>Database:MigrateOnStartup</c> for deployments
/// that run migrations as a separate step — which is what a multi-instance deployment should do, to
/// avoid several instances racing to migrate the same database.
/// </para>
/// <para>
/// A database that is not reachable yet is retried rather than fatal: in Compose the API regularly
/// starts before PostgreSQL is accepting connections, and crash-looping through that is noisier
/// than waiting for it.
/// </para>
/// </remarks>
public static class DatabaseInitializer
{
    private const int MaxAttempts = 10;

    public static async Task MigrateDatabaseAsync(this WebApplication app)
    {
        var configuration = app.Services.GetRequiredService<IConfiguration>();

        if (!configuration.GetValue("Database:MigrateOnStartup", true))
        {
            app.Logger.LogInformation(
                "Database:MigrateOnStartup is false; skipping migrations. Run 'dotnet ef database update' separately.");

            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                var pending = (await context.Database.GetPendingMigrationsAsync()).ToArray();

                if (pending.Length == 0)
                {
                    app.Logger.LogInformation("Database schema is up to date.");
                    return;
                }

                app.Logger.LogInformation(
                    "Applying {Count} pending migration(s): {Migrations}",
                    pending.Length,
                    string.Join(", ", pending));

                await context.Database.MigrateAsync();

                app.Logger.LogInformation("Database migrations applied.");

                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(2 * attempt, 10));

                app.Logger.LogWarning(
                    "Database not ready (attempt {Attempt} of {MaxAttempts}): {Reason}. Retrying in {Delay}s.",
                    attempt,
                    MaxAttempts,
                    ex.Message,
                    delay.TotalSeconds);

                await Task.Delay(delay);
            }
        }

        // Starting without a schema would mean every request failing with an obscure error. Failing
        // here, loudly, is the more useful outcome.
        throw new InvalidOperationException(
            $"Could not connect to the database after {MaxAttempts} attempts. Check the DefaultConnection " +
            "connection string and that PostgreSQL is running.");
    }
}
