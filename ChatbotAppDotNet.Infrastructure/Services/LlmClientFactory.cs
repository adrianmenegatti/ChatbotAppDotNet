using System.ClientModel;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Infrastructure.Configuration;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;

namespace ChatbotAppDotNet.Infrastructure.Services;

public sealed class LlmClientFactory(IOptions<LlmOptions> options) : ILlmClientFactory
{
    public IChatClient CreateChatClient()
    {
        var settings = options.Value;
        var client = new OpenAIClient(new ApiKeyCredential(settings.ApiKey),
            new OpenAIClientOptions { Endpoint = new Uri(settings.Endpoint) });

        return client.GetChatClient(settings.Model).AsIChatClient();
    }
}
