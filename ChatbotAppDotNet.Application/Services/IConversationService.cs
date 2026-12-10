using ChatbotAppDotNet.Application.Models;

namespace ChatbotAppDotNet.Application.Services;

public interface IConversationService
{
    Task<ConversationSnapshot> CreateAsync(CancellationToken cancellationToken);
    Task<ConversationSnapshot?> GetAsync(Guid id, CancellationToken cancellationToken);
    // Null means the conversation does not exist.
    Task<string?> SendAsync(Guid id, string message, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
