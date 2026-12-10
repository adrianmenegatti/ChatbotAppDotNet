namespace ChatbotAppDotNet.Application.Models;

public sealed record ChatHistoryMessage(string Role, string Content, IReadOnlyList<ChatImage>? Images = null, TokenUsage? Usage = null);
