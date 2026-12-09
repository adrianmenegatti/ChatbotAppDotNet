using ChatbotAppDotNet.Application.Services;
using Microsoft.Extensions.AI;

namespace ChatbotAppDotNet.Infrastructure.Services;

// One instance represents one conversation; calls within a session are sequential.
public sealed class ChatService(ILlmClientFactory llmClientFactory) : IChatService
{
    private readonly List<ChatMessage> history =
    [
        new(ChatRole.System,
            "You are a helpful chat assistant. Answer clearly and respect the question language.")
    ];

    public async Task<string> ChatAsync(string prompt, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        using var client = llmClientFactory.CreateChatClient();
        var userMessage = new ChatMessage(ChatRole.User, prompt);
        // Only commit a turn after success, so failed requests do not pollute history.
        List<ChatMessage> messages = [.. history, userMessage];
        var response = await client.GetResponseAsync(messages, cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        history.Add(userMessage);
        history.AddRange(response.Messages);
        return response.Text;
    }
}
