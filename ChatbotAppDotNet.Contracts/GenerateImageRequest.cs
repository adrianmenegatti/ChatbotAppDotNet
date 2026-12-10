using System.ComponentModel.DataAnnotations;

namespace ChatbotAppDotNet.Contracts;

public sealed class GenerateImageRequest
{
    [Required, StringLength(16000)]
    public string Prompt { get; init; } = string.Empty;
    [Required, StringLength(200)]
    public string Model { get; init; } = string.Empty;
}
