using System.Reflection;
using Microsoft.OpenApi.Models;

namespace AIDataAnalyst.API.Configuration;

/// <summary>Configures the OpenAPI document.</summary>
public static class SwaggerSetup
{
    public static IServiceCollection AddApiDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "AI Data Analyst API",
                Version = "v1",
                Description =
                    "Upload a CSV or Excel file and the platform profiles it, computes statistics, detects quality " +
                    "issues and outliers, recommends charts, and answers questions about it.\n\n" +
                    "**How the AI features are grounded.** Statistics are computed by this application from the " +
                    "complete dataset. A language model is used to interpret questions and to write prose around " +
                    "computed results — never to produce a number. Chat questions become a structured plan, which is " +
                    "validated against the real schema, compiled to parameterised SQL and executed; the answer is " +
                    "written from the rows that come back, and every response includes the SQL and the result so it " +
                    "can be checked.\n\n" +
                    "**Where generated SQL runs.** Each dataset is materialised into its own single-table SQLite " +
                    "database. Generated queries execute there, read-only. The application database is not " +
                    "reachable from any query endpoint.\n\n" +
                    "**Without an API key.** Profiling, statistics, correlations, outliers, charts, reports, SQL " +
                    "execution and a deterministic chat path all work with no model configured.",
                Contact = new OpenApiContact { Name = "AI Data Analyst" },
                License = new OpenApiLicense { Name = "MIT", Url = new Uri("https://opensource.org/licenses/MIT") }
            });

            // XML comments carry the endpoint descriptions, so the docs stay next to the code.
            var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);

            if (File.Exists(xmlPath))
            {
                options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
            }

            options.EnableAnnotations();
            options.SupportNonNullableReferenceTypes();

            options.CustomSchemaIds(BuildSchemaId);
        });

        return services;
    }

    /// <summary>
    /// Produces readable, collision-free schema names for generic types: <c>ApiResponse&lt;ChatResponseDto&gt;</c>
    /// becomes <c>ApiResponseOfChatResponseDto</c>. Every endpoint returns a different closed
    /// generic of the same envelope, so these names have to be distinct.
    /// </summary>
    private static string BuildSchemaId(Type type)
    {
        if (!type.IsGenericType)
        {
            return type.Name;
        }

        var name = type.Name[..type.Name.IndexOf('`')];
        var arguments = type.GetGenericArguments().Select(BuildSchemaId);

        return $"{name}Of{string.Join("And", arguments)}";
    }
}
