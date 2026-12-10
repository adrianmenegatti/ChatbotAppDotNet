namespace ChatbotAppDotNet.Contracts;

public sealed record TokenUsage(long? InputTokens, long? OutputTokens, long? TotalTokens);
public sealed record ConversationTokenUsage(long InputTokens, long OutputTokens, long TotalTokens, int CallsWithMissingUsage)
{
    public static ConversationTokenUsage FromMessages(IEnumerable<ConversationMessage> messages)
    {
        var calls = messages.Where(message => message.Role == "assistant").ToArray();
        return new(calls.Sum(m => m.Usage?.InputTokens ?? 0), calls.Sum(m => m.Usage?.OutputTokens ?? 0),
            calls.Sum(m => m.Usage?.TotalTokens ?? 0),
            calls.Count(m => m.Usage?.InputTokens is null || m.Usage.OutputTokens is null || m.Usage.TotalTokens is null));
    }
}
