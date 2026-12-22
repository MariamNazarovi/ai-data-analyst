using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Abstractions.Background;
using AIDataAnalyst.Application.Abstractions.FileProcessing;
using AIDataAnalyst.Application.Abstractions.Persistence;
using AIDataAnalyst.Application.Abstractions.Reporting;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Abstractions.Storage;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Infrastructure.Ai;
using AIDataAnalyst.Infrastructure.Background;
using AIDataAnalyst.Infrastructure.FileProcessing;
using AIDataAnalyst.Infrastructure.Persistence;
using AIDataAnalyst.Infrastructure.Persistence.Repositories;
using AIDataAnalyst.Infrastructure.Reporting;
using AIDataAnalyst.Infrastructure.Sandbox;
using AIDataAnalyst.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIDataAnalyst.Infrastructure;

/// <summary>Registers the infrastructure implementations of the application's abstractions.</summary>
public static class DependencyInjection
{
    /// <summary>Connection string name, also used by the design-time factory and the tests.</summary>
    public const string ConnectionStringName = "DefaultConnection";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddPersistence(configuration);
        services.AddStorageAndFileProcessing();
        services.AddSandbox();
        services.AddAiClient(configuration);
        services.AddReporting();
        services.AddBackgroundProcessing();

        return services;
    }

    private static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);

        services.AddDbContext<ApplicationDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                // Transient connection faults are routine in containerised and cloud databases;
                // retrying them here avoids surfacing them as request failures.
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorCodesToAdd: null);

                npgsql.MigrationsHistoryTable("__ef_migrations_history");
            });

            // Entities are read far more often than they are written, and most reads never save.
            options.UseQueryTrackingBehavior(QueryTrackingBehavior.TrackAll);
        });

        services.AddScoped<IDatasetRepository, DatasetRepository>();
        services.AddScoped<IAnalysisRepository, AnalysisRepository>();
        services.AddScoped<IChatRepository, ChatRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }

    private static IServiceCollection AddStorageAndFileProcessing(this IServiceCollection services)
    {
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IUploadValidator, UploadValidator>();

        // Registered as a collection so the factory can resolve a reader by file type. Adding a
        // format means adding an implementation and one line here.
        services.AddSingleton<ITabularFileReader, CsvFileReader>();
        services.AddSingleton<ITabularFileReader, ExcelFileReader>();
        services.AddSingleton<ITabularFileReaderFactory, TabularFileReaderFactory>();

        return services;
    }

    private static IServiceCollection AddSandbox(this IServiceCollection services)
    {
        // One instance implementing both roles: the reader and the writer share the file layout and
        // the connection-string rules, and splitting them would duplicate both.
        services.AddSingleton<SqliteDatasetSandbox>();
        services.AddSingleton<IDatasetSandboxWriter>(sp => sp.GetRequiredService<SqliteDatasetSandbox>());
        services.AddSingleton<IDatasetSandboxReader>(sp => sp.GetRequiredService<SqliteDatasetSandbox>());

        return services;
    }

    /// <summary>
    /// Registers the language model client, choosing the real one only when a key is configured.
    /// </summary>
    /// <remarks>
    /// The decision is made once here rather than checked at every call site. Consumers always get a
    /// working client and branch on <see cref="IChatCompletionClient.IsConfigured"/>, which they
    /// have to do anyway for the case where a configured provider is unreachable.
    /// </remarks>
    private static IServiceCollection AddAiClient(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var aiOptions = configuration.GetSection(AiOptions.SectionName).Get<AiOptions>() ?? new AiOptions();

        if (!aiOptions.IsConfigured)
        {
            services.AddSingleton<IChatCompletionClient, UnconfiguredChatCompletionClient>();

            return services;
        }

        services.AddHttpClient(OpenAiChatCompletionClient.HttpClientName, client =>
        {
            client.BaseAddress = new Uri(aiOptions.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(aiOptions.TimeoutSeconds);
            client.DefaultRequestHeaders.Add("User-Agent", "AIDataAnalyst/1.0");
        });

        services.AddSingleton<IChatCompletionClient, OpenAiChatCompletionClient>();

        return services;
    }

    private static IServiceCollection AddReporting(this IServiceCollection services)
    {
        services.AddSingleton<IReportGenerator, PdfReportGenerator>();

        return services;
    }

    private static IServiceCollection AddBackgroundProcessing(this IServiceCollection services)
    {
        services.AddSingleton<IBackgroundTaskQueue>(_ => new BackgroundTaskQueue(capacity: 100));
        services.AddHostedService<QueuedHostedService>();

        return services;
    }
}
