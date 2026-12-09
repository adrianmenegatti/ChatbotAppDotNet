using System.Collections.Concurrent;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Contracts;

namespace ChatbotAppDotNet.Api.Services;

// In-memory, single-server storage. Each conversation owns a separate chat service.
public sealed class ConversationStore(Func<IChatService> createChatService)
{
    private readonly ConcurrentDictionary<Guid, Session> sessions = new();

    public Conversation Create()
    {
        var id = Guid.NewGuid();
        sessions[id] = new Session(createChatService());
        return new Conversation(id, []);
    }

    public async Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!sessions.TryGetValue(id, out var session)) return null;
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            return session.Deleted ? null : new Conversation(id, session.Messages.ToArray());
        }
        finally { session.Gate.Release(); }
    }

    public async Task<SendMessageResponse?> SendAsync(Guid id, string message, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!sessions.TryGetValue(id, out var session)) return null;
        // Serialize turns within one conversation; different conversations run independently.
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            if (session.Deleted) return null;
            var reply = await session.ChatService.ChatAsync(message, cancellationToken);
            session.Messages.Add(new ConversationMessage("user", message));
            session.Messages.Add(new ConversationMessage("assistant", reply));
            return new SendMessageResponse(reply);
        }
        finally { session.Gate.Release(); }
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!sessions.TryGetValue(id, out var session)) return false;
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            if (session.Deleted) return false;
            session.Deleted = true;
            return sessions.TryRemove(id, out _);
        }
        finally { session.Gate.Release(); }
    }

    private sealed class Session(IChatService chatService)
    {
        public IChatService ChatService { get; } = chatService;
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public List<ConversationMessage> Messages { get; } = [];
        public bool Deleted { get; set; }
    }
}
