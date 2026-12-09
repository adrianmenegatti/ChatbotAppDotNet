namespace ChatbotAppDotNet.Infrastructure.Configuration;

public sealed class LlmOptions
{
    public const string SectionName = "Llm";

    public string ApiKey { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
}
