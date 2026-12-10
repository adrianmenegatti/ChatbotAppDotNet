namespace ChatbotAppDotNet.Application.Models;

// This adapter implements the GPT Image generation contract, not image editing or DALL-E.
public static class ImageModels
{
    public static bool SupportsGeneration(string model) => model.StartsWith("gpt-image-", StringComparison.Ordinal);
}
