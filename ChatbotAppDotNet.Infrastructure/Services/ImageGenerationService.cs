using System.ClientModel;
using System.Text.Json;
using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using OpenAI.Images;

namespace ChatbotAppDotNet.Infrastructure.Services;

public sealed class ImageGenerationService(IImageClientFactory clients) : IImageGenerationService
{
    public async Task<GeneratedImageResult> GenerateAsync(string prompt, string model, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        // Bound the entire generation operation, including discovery, not just individual network reads.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        try
        {
            var client = await clients.CreateImageClientAsync(model, timeout.Token);
            var response = await client.GenerateImagesAsync(prompt, 1, new ImageGenerationOptions
            {
                Size = GeneratedImageSize.W1024xH1024,
                // The pinned SDK marks its typed output-format option experimental.
#pragma warning disable OPENAI001
                OutputFileFormat = GeneratedImageFileFormat.Png
#pragma warning restore OPENAI001
                // GPT Image returns bytes by default; response_format is not supported by these models.
            }, timeout.Token);
            var bytes = response.Value.Count == 1 ? response.Value[0].ImageBytes?.ToMemory() : null;
            if (bytes is null || bytes.Value.Length > 20 * 1024 * 1024 ||
                !bytes.Value.Span.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
                throw new InvalidDataException("Expected one PNG image of at most 20 MiB.");
            timeout.Token.ThrowIfCancellationRequested();
#pragma warning disable OPENAI001 // Image token usage is experimental in the pinned SDK.
            var usage = response.Value.Usage;
            var tokens = usage is null ? null : TokenUsage.FromCounts(usage.InputTokenCount, usage.OutputTokenCount, usage.TotalTokenCount);
#pragma warning restore OPENAI001
            return new GeneratedImageResult(new ChatImage("image/png", Convert.ToBase64String(bytes.Value.Span)), tokens);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ChatProviderTimeoutException(ex);
        }
        catch (Exception ex) when (ex is ClientResultException or HttpRequestException or JsonException or FormatException or InvalidDataException)
        {
            throw new ChatProviderException(ex);
        }
    }
}
