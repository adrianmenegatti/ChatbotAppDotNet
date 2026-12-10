using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using Microsoft.Extensions.AI;

namespace ChatbotAppDotNet.Infrastructure.Services;

public sealed class ChatService(ILlmClientFactory llmClientFactory) : IChatService
{
    public async Task<string> ChatAsync(string prompt, IReadOnlyList<ChatHistoryMessage> history,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentNullException.ThrowIfNull(history);
        using var client = llmClientFactory.CreateChatClient();
        List<ChatMessage> messages =
        [
            new(ChatRole.System,
                "You are a helpful chat assistant. Answer clearly and respect the question language.")
        ];
        messages.AddRange(history.Select(message => new ChatMessage(new ChatRole(message.Role), message.Content)));
        messages.Add(new ChatMessage(ChatRole.User, prompt));
        var response = await client.GetResponseAsync(messages, cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return response.Text;
    }
}
