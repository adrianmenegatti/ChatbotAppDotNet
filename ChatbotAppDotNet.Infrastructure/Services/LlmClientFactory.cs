using System.ClientModel;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Infrastructure.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;

namespace ChatbotAppDotNet.Infrastructure.Services;

public sealed class LlmClientFactory(IOptions<LlmOptions> options, IModelCatalog models) : ILlmClientFactory
{
    public async Task<IChatClient> CreateChatClientAsync(string? model = null, CancellationToken cancellationToken = default)
    {
        var selectedModel = await models.ResolveAsync(model, cancellationToken);
        var settings = options.Value;
        var client = new OpenAIClient(new ApiKeyCredential(settings.ApiKey),
            new OpenAIClientOptions { Endpoint = new Uri(settings.Endpoint) });

        return client.GetChatClient(selectedModel).AsIChatClient();
    }
}
