using System.ClientModel;
using System.ClientModel.Primitives;
using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Application.Models;
using OpenAI.Images;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Infrastructure.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;

namespace ChatbotAppDotNet.Infrastructure.Services;

public sealed class LlmClientFactory(IOptions<LlmOptions> options, IModelCatalog models) : ILlmClientFactory, IImageClientFactory
{
    public async Task<IChatClient> CreateChatClientAsync(string? model = null, CancellationToken cancellationToken = default)
    {
        var selectedModel = await models.ResolveAsync(model, cancellationToken);
        var settings = options.Value;
        var client = new OpenAIClient(new ApiKeyCredential(settings.ApiKey),
            new OpenAIClientOptions { Endpoint = new Uri(settings.Endpoint) });

        return client.GetChatClient(selectedModel).AsIChatClient();
    }
    public async Task<ImageClient> CreateImageClientAsync(string model, CancellationToken cancellationToken = default)
    {
        if (!ImageModels.SupportsGeneration(model)) throw new InvalidModelException();
        var selectedModel = await models.ResolveAsync(model, cancellationToken);
        var settings = options.Value;
        var client = new OpenAIClient(new ApiKeyCredential(settings.ApiKey), new OpenAIClientOptions
        {
            Endpoint = new Uri(settings.Endpoint),
            NetworkTimeout = TimeSpan.FromMinutes(4),
            // A retry can create and charge for a second image after a lost response.
            RetryPolicy = new ClientRetryPolicy(0)
        });
        return client.GetImageClient(selectedModel);
    }
}
