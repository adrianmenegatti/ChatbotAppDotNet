using ChatbotAppDotNet.Application.Models;

namespace ChatbotAppDotNet.Application.Services;

public interface IConversationService
{
    Task<ConversationSnapshot> CreateAsync(CancellationToken cancellationToken);
    Task<ConversationSnapshot?> GetAsync(Guid id, CancellationToken cancellationToken);
    // Null means the conversation does not exist. Deltas are provisional until this task succeeds.
    // Failed or cancelled generation does not persist a partial turn.
    Task<ChatHistoryMessage?> SendAsync(Guid id, string message, CancellationToken cancellationToken, IReadOnlyList<ChatImage>? images = null,
        Func<string, CancellationToken, Task>? onDelta = null, string? model = null);
    Task<ChatHistoryMessage?> GenerateImageAsync(Guid id, string prompt, string model, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
