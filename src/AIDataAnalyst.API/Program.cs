using AIDataAnalyst.API.Configuration;
using AIDataAnalyst.API.Controllers;
using AIDataAnalyst.API.Middleware;
using AIDataAnalyst.Application;
using AIDataAnalyst.Application.Configuration;
using AIDataAnalyst.Application.Dtos.Common;
using AIDataAnalyst.Infrastructure;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using Serilog.Events;

// A bootstrap logger so failures during startup are recorded. Without one, an exception thrown
// while building the host is written to nothing at all.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    ConfigureLogging(builder);
    ConfigureServices(builder);

    var app = builder.Build();

    await ConfigurePipelineAsync(app);

    await app.RunAsync();

    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "The application terminated unexpectedly during startup.");

    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

static void ConfigureLogging(WebApplicationBuilder builder)
{
    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "AIDataAnalyst"));
}

static void ConfigureServices(WebApplicationBuilder builder)
{
    var configuration = builder.Configuration;

    builder.Services.AddApplication(configuration);
    builder.Services.AddInfrastructure(configuration);

    builder.Services.AddControllers(options =>
    {
        // Applied globally so a new endpoint is validated without the author remembering to ask.
        options.Filters.Add<ValidationFilter>();
    });

    // The framework's automatic 400 would bypass the response envelope, so model-binding failures
    // are routed through the same handler as everything else.
    builder.Services.Configure<ApiBehaviorOptions>(options =>
    {
        options.SuppressModelStateInvalidFilter = true;
    });

    builder.Services.ConfigureHttpJsonOptions(options =>
    {
        options.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    });

    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
            options.JsonSerializerOptions.DefaultIgnoreCondition =
                System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
        });

    ConfigureUploadLimits(builder);
    ConfigureForwardedHeaders(builder);

    builder.Services.AddApiDocumentation();
    builder.Services.AddApiRateLimiting(configuration);
    builder.Services.AddCorsPolicy(configuration);

    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
    builder.Services.AddProblemDetails();

    builder.Services.AddHealthChecks()
        .AddDbContextCheck<AIDataAnalyst.Infrastructure.Persistence.ApplicationDbContext>("database");
}

// Applies the configured upload limit to the server as well as to the validator.
//
// Kestrel and the multipart reader have their own defaults — 30 MB and 128 MB respectively — and
// whichever is smallest wins. Leaving them at their defaults means the configured limit is silently
// ignored in one direction and enforced by a framework error in the other, which produces a raw 413
// instead of the application's own message.
static void ConfigureUploadLimits(WebApplicationBuilder builder)
{
    var maxUploadBytes = builder.Configuration
        .GetSection(FileUploadOptions.SectionName)
        .GetValue("MaxFileSizeBytes", 50L * 1024 * 1024);

    builder.Services.Configure<FormOptions>(options =>
    {
        options.MultipartBodyLengthLimit = maxUploadBytes;
        options.ValueLengthLimit = int.MaxValue;
        options.MemoryBufferThreshold = 1024 * 1024;
    });

    builder.WebHost.ConfigureKestrel(options =>
    {
        options.Limits.MaxRequestBodySize = maxUploadBytes;
    });
}

// Trusts X-Forwarded-For from the reverse proxy when enabled.
//
// Behind nginx every request arrives from the proxy's address, so without this all clients share
// one rate-limit partition and the logs show one IP. It is opt-in because trusting forwarded headers
// on an API reachable directly lets a client choose its own apparent address. The Docker Compose
// setup enables it for the container network; a production deployment should also restrict
// KnownProxies to the real proxy.
static void ConfigureForwardedHeaders(WebApplicationBuilder builder)
{
    if (!builder.Configuration.GetValue("ForwardedHeaders:Enabled", false))
    {
        return;
    }

    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

static async Task ConfigurePipelineAsync(WebApplication app)
{
    if (app.Configuration.GetValue("ForwardedHeaders:Enabled", false))
    {
        // Before anything that reads the client address — logging and rate limiting both do.
        app.UseForwardedHeaders();
    }

    // Anything thrown further down comes back as the standard envelope.
    app.UseExceptionHandler();

    app.UseSerilogRequestLogging(options =>
    {
        options.MessageTemplate =
            "{RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000}ms";

        // Successful noise at Information, client errors at Warning, faults at Error — so the log
        // level is a usable filter rather than uniform.
        options.GetLevel = (httpContext, _, exception) => exception is not null
            ? LogEventLevel.Error
            : httpContext.Response.StatusCode >= 500
                ? LogEventLevel.Error
                : httpContext.Response.StatusCode >= 400
                    ? LogEventLevel.Warning
                    : httpContext.Request.Path.StartsWithSegments("/health")
                        ? LogEventLevel.Verbose
                        : LogEventLevel.Information;

        options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
        {
            diagnosticContext.Set("Host", httpContext.Request.Host.Value ?? "unknown");
            diagnosticContext.Set("ContentLength", httpContext.Response.ContentLength ?? 0L);
        };
    });

    if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Swagger:Enabled", true))
    {
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "AI Data Analyst API v1");
            options.DocumentTitle = "AI Data Analyst API";
            options.DisplayRequestDuration();
        });
    }

    app.UseCors(CorsSetup.PolicyName);
    app.UseRateLimiter();

    app.MapControllers();

    app.MapHealthChecks("/health");

    // A liveness probe that does not touch the database, so a database outage does not get the
    // container killed and restarted while it is still able to report why it is unhealthy.
    app.MapGet("/health/live", () => Results.Ok(ApiResponse.Ok("Alive")))
        .ExcludeFromDescription();

    await app.MigrateDatabaseAsync();
}

/// <summary>
/// Exposed so the integration tests can host the application through
/// <c>WebApplicationFactory&lt;Program&gt;</c>.
/// </summary>
public partial class Program;
