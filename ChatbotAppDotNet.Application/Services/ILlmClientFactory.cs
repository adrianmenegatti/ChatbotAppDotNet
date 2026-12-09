using Microsoft.Extensions.AI;

namespace ChatbotAppDotNet.Application.Services;

public interface ILlmClientFactory
{
    IChatClient CreateChatClient();
}