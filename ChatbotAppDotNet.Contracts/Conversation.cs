using System.ComponentModel.DataAnnotations;

namespace ChatbotAppDotNet.Contracts;

public sealed record Conversation(Guid Id, IReadOnlyList<ConversationMessage> Messages);
public sealed record ConversationMessage(string Role, string Content);
public sealed record SendMessageResponse(string Reply);

public sealed class SendMessageRequest
{
    [Required]
    [StringLength(16000)]
    public string Message { get; set; } = string.Empty;
}
