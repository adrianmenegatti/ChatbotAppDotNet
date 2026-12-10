using OpenAI.Images;

namespace ChatbotAppDotNet.Infrastructure.Services;

// SDK-specific factory stays in Infrastructure; the application depends on IImageGenerationService.
public interface IImageClientFactory
{
    Task<ImageClient> CreateImageClientAsync(string model, CancellationToken cancellationToken = default);
}
