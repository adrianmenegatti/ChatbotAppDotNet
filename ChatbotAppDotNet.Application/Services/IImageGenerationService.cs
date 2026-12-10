using ChatbotAppDotNet.Application.Models;

namespace ChatbotAppDotNet.Application.Services;

public interface IImageGenerationService
{
    Task<GeneratedImageResult> GenerateAsync(string prompt, string model, CancellationToken cancellationToken);
}
