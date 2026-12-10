using System.ComponentModel.DataAnnotations;

namespace ChatbotAppDotNet.Contracts;

public sealed record Conversation(Guid Id, IReadOnlyList<ConversationMessage> Messages)
{
    public ConversationTokenUsage Usage => ConversationTokenUsage.FromMessages(Messages);
}
public sealed record ImageAttachment(string MediaType, string Base64Data);
public sealed record ConversationMessage(string Role, string Content, IReadOnlyList<ImageAttachment>? Images = null, TokenUsage? Usage = null);
public sealed record SendMessageResponse(string Reply, TokenUsage? Usage = null);

public sealed class SendMessageRequest : IValidatableObject
{
    private const int MaxImages = 4;
    public const int MaxImageBytes = 5 * 1024 * 1024;
    public const int MaxBase64Length = ((MaxImageBytes + 2) / 3) * 4;

    [StringLength(200, MinimumLength = 1)]
    public string? Model { get; init; }

    [StringLength(16000)]
    public string? Message { get; init; } = string.Empty;
    public List<ImageAttachment>? Images { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Message) && Images is not { Count: > 0 })
            yield return new ValidationResult("Enter a message or attach an image.", [nameof(Message)]);
        if (Images is null) yield break;
        if (Images.Count > MaxImages)
        {
            yield return new ValidationResult("Attach at most four images.", [nameof(Images)]);
            yield break;
        }
        foreach (var image in Images)
        {
            if (!IsValidImage(image))
                yield return new ValidationResult("Images must contain valid base64 PNG, JPEG or WebP data, at most 5 MB each.", [nameof(Images)]);
        }
    }

    private static bool IsValidImage(ImageAttachment? image)
    {
        if (image is null || string.IsNullOrEmpty(image.Base64Data) || image.Base64Data.Length > MaxBase64Length)
            return false;
        if (image.MediaType is not ("image/png" or "image/jpeg" or "image/webp")) return false;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(image.Base64Data); }
        catch (FormatException) { return false; }
        if (bytes.Length == 0 || bytes.Length > MaxImageBytes) return false;
        // Check the file signature as well as the declared MIME type. Decoding is left to the provider.
        return image.MediaType switch
        {
            "image/png" => bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "image/jpeg" => bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 }),
            "image/webp" => bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8)
                            && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        };
    }
}
