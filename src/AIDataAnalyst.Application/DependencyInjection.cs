using AIDataAnalyst.Application.Abstractions.Ai;
using AIDataAnalyst.Application.Abstractions.Analytics;
using AIDataAnalyst.Application.Abstractions.Sandbox;
using AIDataAnalyst.Application.Abstractions.Services;
using AIDataAnalyst.Application.Abstractions.Time;
using AIDataAnalyst.Application.Ai;
using AIDataAnalyst.Application.Ai.Prompts;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.DataProcessing.Charts;
using AIDataAnalyst.Application.DataProcessing.Profiling;
using AIDataAnalyst.Application.DataProcessing.Sql;
using AIDataAnalyst.Application.Services;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIDataAnalyst.Application;

/// <summary>
/// Registers everything the application layer owns.
/// </summary>
/// <remarks>
/// Each layer registers itself, so composition in <c>Program.cs</c> stays three lines and adding a
/// service does not require editing the host project. Nothing here binds to an infrastructure
/// type — the interfaces registered elsewhere are what connect the two.
/// </remarks>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddApplicationOptions(configuration);
        services.AddDataProcessing();
        services.AddAiServices();
        services.AddUseCases();

        // Picks up every AbstractValidator in this assembly, so a new validator is registered by
        // existing, rather than by remembering to add a line here.
        services.AddValidatorsFromAssemblyContaining<DependencyInjectionMarker>(ServiceLifetime.Singleton);

        return services;
    }

    private static IServiceCollection AddApplicationOptions(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<FileUploadOptions>(configuration.GetSection(FileUploadOptions.SectionName));
        services.Configure<DataProcessingOptions>(configuration.GetSection(DataProcessingOptions.SectionName));
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        services.Configure<DatasetSummaryOptions>(configuration.GetSection(DatasetSummaryOptions.SectionName));
        services.Configure<QuerySafetyOptions>(configuration.GetSection(QuerySafetyOptions.SectionName));

        return services;
    }

    /// <summary>
    /// The analytical engine. All of it is stateless and thread-safe, so it is registered as
    /// singletons — these are pure calculators, and creating one per request would be waste.
    /// </summary>
    private static IServiceCollection AddDataProcessing(this IServiceCollection services)
    {
        services.AddSingleton<DataProfiler>();
        services.AddSingleton<IDataProfiler>(sp => sp.GetRequiredService<DataProfiler>());
        services.AddSingleton<IChartBuilder, ChartBuilder>();
        services.AddSingleton<ISqlSafetyValidator, SqlSafetyValidator>();
        services.AddSingleton<IAnalysisPlanCompiler, AnalysisPlanCompiler>();
        services.AddSingleton<IClock, SystemClock>();

        return services;
    }

    private static IServiceCollection AddAiServices(this IServiceCollection services)
    {
        // Prompts are immutable and hold no state; one instance each is plenty.
        services.AddSingleton<DatasetAnalysisPrompt>();
        services.AddSingleton<DataQualityPrompt>();
        services.AddSingleton<InsightGenerationPrompt>();
        services.AddSingleton<RecommendationPrompt>();
        services.AddSingleton<NaturalLanguageQueryPrompt>();
        services.AddSingleton<AnswerCompositionPrompt>();
        services.AddSingleton<SqlGenerationPrompt>();
        services.AddSingleton<SqlExplanationPrompt>();

        services.AddSingleton<IStructuredResponseParser, StructuredResponseParser>();
        services.AddSingleton<DatasetSummaryBuilder>();
        services.AddSingleton<IHeuristicInsightGenerator, HeuristicInsightGenerator>();
        services.AddSingleton<HeuristicQuestionPlanner>();
        services.AddSingleton<QueryResultNarrator>();
        services.AddSingleton<IProfileQuestionAnswerer, ProfileQuestionAnswerer>();

        // Scoped: these depend on the sandbox reader and the profile reader, which are scoped
        // because they reach the database.
        services.AddScoped<IAiAnalysisService, AiAnalysisService>();
        services.AddScoped<IAnalysisPlanner, AnalysisPlanner>();
        services.AddScoped<IDataChatService, DataChatService>();
        services.AddScoped<INaturalLanguageSqlService, NaturalLanguageSqlService>();

        return services;
    }

    private static IServiceCollection AddUseCases(this IServiceCollection services)
    {
        services.AddScoped<IDatasetProfileReader, DatasetProfileReader>();
        services.AddScoped<IDatasetService, DatasetService>();
        services.AddScoped<IDatasetProcessingService, DatasetProcessingService>();
        services.AddScoped<IAnalysisService, AnalysisService>();
        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<ISqlAnalysisService, SqlAnalysisService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IChartService, ChartService>();

        return services;
    }
}

/// <summary>Anchors assembly scanning to this assembly without depending on a real type.</summary>
internal sealed class DependencyInjectionMarker;
