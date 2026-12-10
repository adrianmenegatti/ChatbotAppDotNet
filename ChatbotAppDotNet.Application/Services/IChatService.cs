using ChatbotAppDotNet.Application.Models;

namespace ChatbotAppDotNet.Application.Services;

public interface IChatService
{
    // When supplied, onDelta receives incremental text. The result is the complete reply.
    Task<ChatResult> ChatAsync(string prompt, IReadOnlyList<ChatHistoryMessage> history,
        CancellationToken cancellationToken = default, IReadOnlyList<ChatImage>? images = null,
        Func<string, CancellationToken, Task>? onDelta = null, string? model = null);
}
