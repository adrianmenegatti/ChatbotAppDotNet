using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using Microsoft.Extensions.AI;
using System.Text;

namespace ChatbotAppDotNet.Infrastructure.Services;

public sealed class ChatService(ILlmClientFactory llmClientFactory) : IChatService
{
    public async Task<string> ChatAsync(string prompt, IReadOnlyList<ChatHistoryMessage> history,
        CancellationToken cancellationToken = default, IReadOnlyList<ChatImage>? images = null,
        Func<string, CancellationToken, Task>? onDelta = null, string? model = null)
    {
        if (images is not { Count: > 0 }) ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentNullException.ThrowIfNull(history);
        using var client = await llmClientFactory.CreateChatClientAsync(model, cancellationToken);
        List<ChatMessage> messages =
        [
            new(ChatRole.System,
                "You are a helpful chat assistant. Answer clearly and respect the question language.")
        ];
        foreach (var message in history)
        {
            if (message.Role == "assistant" && message.Images is { Count: > 0 })
            {
                messages.Add(ToMessage(ChatRole.Assistant, message.Content, null));
                messages.Add(ToMessage(ChatRole.User, "Image generated earlier in this conversation:", message.Images));
            }
            else messages.Add(ToMessage(new ChatRole(message.Role), message.Content, message.Images));
        }
        messages.Add(ToMessage(ChatRole.User, prompt, images));
        if (onDelta is not null)
        {
            var text = new StringBuilder();
            var completed = false;
            await foreach (var update in client.GetStreamingResponseAsync(messages, cancellationToken: cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                completed |= update.FinishReason is not null;
                if (string.IsNullOrEmpty(update.Text)) continue;
                text.Append(update.Text);
                await onDelta(update.Text, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (!completed) throw new HttpRequestException("The provider stream ended without a finish reason.");
            return text.ToString();
        }
        var response = await client.GetResponseAsync(messages, cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return response.Text;
    }

    private static ChatMessage ToMessage(ChatRole role, string text, IReadOnlyList<ChatImage>? images)
    {
        List<AIContent> content = [];
        if (!string.IsNullOrWhiteSpace(text)) content.Add(new TextContent(text));
        if (images is not null)
            content.AddRange(images.Select(image => new DataContent(Convert.FromBase64String(image.Base64Data), image.MediaType)));
        return new ChatMessage(role, content);
    }
}
