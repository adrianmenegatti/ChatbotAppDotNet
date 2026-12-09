using ChatbotAppDotNet.Application.Services;
using Microsoft.Extensions.AI;

namespace ChatbotAppDotNet.Infrastructure.Services;

public sealed class ChatService(ILlmClientFactory llmClientFactory) : IChatService
{
    public async Task<string> ChatAsync(string prompt, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        using var client = llmClientFactory.CreateChatClient();
        ChatMessage[] messages =
        [
            new(ChatRole.System,
                "You are a helpful chat assistant. Answer clearly and respect the question language."),
            new(ChatRole.User, prompt)
        ];

        var response = await client.GetResponseAsync(messages, cancellationToken: cancellationToken);
        return response.Text;
    }
}
