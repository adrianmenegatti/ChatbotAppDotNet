using Microsoft.Extensions.AI;

namespace ChatbotAppDotNet.Application.Services;

public interface ILlmClientFactory
{
    Task<IChatClient> CreateChatClientAsync(string? model = null, CancellationToken cancellationToken = default);
}