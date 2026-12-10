using ChatbotAppDotNet.Application.Models;

namespace ChatbotAppDotNet.Application.Services;

public interface IChatService
{
    Task<string> ChatAsync(string prompt, IReadOnlyList<ChatHistoryMessage> history,
        CancellationToken cancellationToken = default, IReadOnlyList<ChatImage>? images = null);
}
