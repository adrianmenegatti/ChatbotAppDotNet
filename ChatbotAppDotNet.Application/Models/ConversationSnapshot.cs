namespace ChatbotAppDotNet.Application.Models;

public sealed record ConversationSnapshot(Guid Id, IReadOnlyList<ChatHistoryMessage> Messages);
