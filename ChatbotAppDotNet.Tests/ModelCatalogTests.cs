using System.Net;
using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Infrastructure.Configuration;
using ChatbotAppDotNet.Infrastructure.Services;
using Microsoft.Extensions.Options;

namespace ChatbotAppDotNet.Tests;

public sealed class ModelCatalogTests
{
    [Fact]
    public async Task Discovery_UsesProviderEndpointAndCredentials_CachesAndValidatesSelection()
    {
        var handler = new Handler("""{"data":[{"id":"model-b"},{"id":"model-a"},{"id":"model-b"}]}""");
        var catalog = Create(handler);
        Assert.Equal(new[] { "model-a", "model-b" }, await catalog.GetModelsAsync(default));
        Assert.Equal("model-b", await catalog.ResolveAsync("model-b", default));
        Assert.Equal("default-model", await catalog.ResolveAsync(null, default));
        await Assert.ThrowsAsync<InvalidModelException>(() => catalog.ResolveAsync("unknown", default));
        Assert.Equal(1, handler.Calls);
        Assert.Equal("https://provider.example/v1/models", handler.Url);
        Assert.Equal("Bearer test-key", handler.Authorization);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("{}")]
    [InlineData("{\"data\":[]}")]
    public async Task InvalidProviderResponses_AreSanitizedAndNotCached(string json)
    {
        var handler = new Handler(json);
        var catalog = Create(handler);
        await Assert.ThrowsAsync<ChatProviderException>(() => catalog.GetModelsAsync(default));
        await Assert.ThrowsAsync<ChatProviderException>(() => catalog.GetModelsAsync(default));
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task DefaultModel_DoesNotRequireDiscoveryAndCancellationPropagates()
    {
        var handler = new Handler("{}");
        var catalog = Create(handler);
        Assert.Equal("default-model", await catalog.ResolveAsync(null, default));
        Assert.Equal(0, handler.Calls);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.GetModelsAsync(cts.Token));
    }

    private static ModelCatalog Create(Handler handler) => new(new HttpClient(handler), Options.Create(new LlmOptions
    {
        ApiKey = "test-key", Endpoint = "https://provider.example/v1/", Model = "default-model"
    }));

    private sealed class Handler(string json) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? Url { get; private set; }
        public string? Authorization { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Url = request.RequestUri!.ToString();
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
