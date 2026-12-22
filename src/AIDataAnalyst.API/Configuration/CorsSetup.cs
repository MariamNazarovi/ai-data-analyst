namespace AIDataAnalyst.API.Configuration;

/// <summary>
/// Configures CORS from the allowed origins in configuration.
/// </summary>
/// <remarks>
/// Origins are listed explicitly rather than allowed wildcard. <c>AllowAnyOrigin</c> is convenient
/// in development and wrong everywhere else, and a policy that differs between environments is one
/// that gets tested in only one of them. The frontend origin is configuration, so a deployment
/// changes a variable rather than the code.
/// </remarks>
public static class CorsSetup
{
    public const string PolicyName = "frontend";

    public static IServiceCollection AddCorsPolicy(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                      ?? new[] { "http://localhost:5173" };

        services.AddCors(options =>
        {
            options.AddPolicy(PolicyName, policy =>
            {
                policy.WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    // Lets the browser read the download filename from a report response.
                    .WithExposedHeaders("Content-Disposition", "Retry-After");
            });
        });

        return services;
    }
}
