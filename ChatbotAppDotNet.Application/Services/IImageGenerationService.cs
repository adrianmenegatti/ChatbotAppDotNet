using ChatbotAppDotNet.Application.Models;

namespace ChatbotAppDotNet.Application.Services;

public interface IImageGenerationService
{
    Task<ChatImage> GenerateAsync(string prompt, string model, CancellationToken cancellationToken);
}
