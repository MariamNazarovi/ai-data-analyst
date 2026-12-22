namespace AIDataAnalyst.Application.Configuration;

/// <summary>
/// Language model provider settings, bound from the <c>Ai</c> configuration section.
/// </summary>
/// <remarks>
/// <see cref="ApiKey"/> is expected to arrive from an environment variable or user secrets and is
/// never written to configuration files in the repository. It is also excluded from every log
/// statement — see the logging rules in the README.
/// </remarks>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>
    /// Master switch. When false, or when <see cref="ApiKey"/> is blank, the application runs
    /// entirely on its deterministic analysis path and says so in the UI.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Base address of an OpenAI-compatible chat completions API. Pointing this at Azure OpenAI,
    /// OpenRouter, Together or a local Ollama server is a configuration change, not a code change.
    /// </summary>
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";

    /// <summary>Never set this in appsettings.json. Supply it through the environment.</summary>
    public string? ApiKey { get; set; }

    public string Model { get; set; } = "gpt-4o-mini";

    /// <summary>Low by default: this is an analysis tool, not a creative writing one.</summary>
    public double Temperature { get; set; } = 0.2d;

    public int MaxOutputTokens { get; set; } = 2_000;

    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>Retries on transient transport failures and 429/5xx responses.</summary>
    public int MaxRetries { get; set; } = 2;

    /// <summary>
    /// Ask the provider for JSON-mode responses. Disable for providers that do not support the
    /// <c>response_format</c> parameter; the parser tolerates fenced JSON either way.
    /// </summary>
    public bool UseJsonResponseFormat { get; set; } = true;

    public bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(ApiKey);
}
