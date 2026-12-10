using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace ChatbotAppDotNet.Infrastructure.Services;

// A short shared cache avoids querying the provider on every message.
public sealed class ModelCatalog(HttpClient http, IOptions<LlmOptions> options) : IModelCatalog
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IReadOnlyList<string>? cached;
    private DateTimeOffset expires;
    public string DefaultModel => options.Value.Model;

    public async Task<IReadOnlyList<string>> GetModelsAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (cached is not null && expires > DateTimeOffset.UtcNow) return cached;
            var settings = options.Value;
            using var request = new HttpRequestMessage(HttpMethod.Get, settings.Endpoint.TrimEnd('/') + "/models");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
            using var response = await http.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var payload = await response.Content.ReadFromJsonAsync<ProviderModels>(cancellationToken);
            var models = payload?.Data?.Where(m => !string.IsNullOrWhiteSpace(m?.Id))
                .Select(m => m!.Id!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            if (models is not { Length: > 0 }) throw new JsonException("No models returned.");
            cached = models;
            expires = DateTimeOffset.UtcNow.AddMinutes(1);
            return cached;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ChatProviderTimeoutException(ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            throw new ChatProviderException(ex);
        }
        finally { gate.Release(); }
    }

    public async Task<string> ResolveAsync(string? model, CancellationToken cancellationToken)
    {
        if (model is null) return DefaultModel; // Legacy CLI does not need discovery.
        if (!(await GetModelsAsync(cancellationToken)).Contains(model, StringComparer.Ordinal))
            throw new InvalidModelException();
        return model;
    }

    private sealed record ProviderModels([property: JsonPropertyName("data")] ProviderModel?[]? Data);
    private sealed record ProviderModel([property: JsonPropertyName("id")] string? Id);
}
