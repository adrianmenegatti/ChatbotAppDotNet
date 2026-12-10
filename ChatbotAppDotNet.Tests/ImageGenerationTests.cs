using System.ComponentModel.DataAnnotations;
using System.Net;
using System.ClientModel;
using System.ClientModel.Primitives;
using OpenAI;
using OpenAI.Images;
using System.Text.Json;
using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Contracts;
using ChatbotAppDotNet.Infrastructure.Configuration;
using ChatbotAppDotNet.Infrastructure.Services;
using Microsoft.Extensions.Options;

namespace ChatbotAppDotNet.Tests;

public sealed class ImageGenerationTests
{
    [Fact]
    public async Task Provider_UsesImageEndpointAndReturnsValidatedPng()
    {
        var handler = new Handler(JsonSerializer.Serialize(new { data = new[] { new { b64_json = ImageAttachmentTests.Png } } }));
        var service = Service(handler);
        var image = await service.GenerateAsync("A sailboat", "gpt-image-test", default);
        Assert.Equal(new ChatImage("image/png", ImageAttachmentTests.Png), image.Image);
        Assert.Null(image.Usage);
        Assert.Equal("https://provider.example/v1/images/generations", handler.Url);
        Assert.Equal("Bearer test-key", handler.Authorization);
        using var request = JsonDocument.Parse(handler.Body!);
        Assert.Equal("gpt-image-test", request.RootElement.GetProperty("model").GetString());
        Assert.Equal("A sailboat", request.RootElement.GetProperty("prompt").GetString());
        Assert.Equal("png", request.RootElement.GetProperty("output_format").GetString());
        Assert.Equal(1, request.RootElement.GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task ImageTokenUsage_ComesFromSdkResponse()
    {
        var handler = new Handler(JsonSerializer.Serialize(new {
            data = new[] { new { b64_json = ImageAttachmentTests.Png } },
            usage = new { input_tokens = 20, output_tokens = 200, total_tokens = 220 }
        }));
        var generated = await Service(handler).GenerateAsync("A sailboat", "gpt-image-test", default);
        Assert.Equal(new ChatbotAppDotNet.Application.Models.TokenUsage(20, 200, 220), generated.Usage);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"data\":[]}")]
    [InlineData("{\"data\":[{\"b64_json\":\"invalid!\"}]}")]
    [InlineData("{\"data\":[{\"b64_json\":\"aGVsbG8=\"}]}")]
    [InlineData("{\"data\":[{\"url\":\"https://example.com/image.png\"}]}")]
    public async Task Provider_RejectsMalformedOrNonPngResponses(string response) =>
        await Assert.ThrowsAsync<ChatProviderException>(() => Service(new Handler(response)).GenerateAsync("Hi", "gpt-image-test", default));

    [Fact]
    public async Task Provider_RejectsUnavailableAndNonImageModelsBeforePosting()
    {
        var handler = new Handler("{}");
        var service = Service(handler);
        await Assert.ThrowsAsync<InvalidModelException>(() => service.GenerateAsync("Hi", "chat-model", default));
        await Assert.ThrowsAsync<InvalidModelException>(() => service.GenerateAsync("Hi", "gpt-image-missing", default));
        Assert.Null(handler.Url);
    }

    [Fact]
    public async Task SdkFailures_AreTranslatedWithoutRetries()
    {
        var handler = new Handler("{\"error\":{\"message\":\"private detail\"}}") { Status = HttpStatusCode.TooManyRequests };
        var error = await Assert.ThrowsAsync<ChatProviderException>(() => Service(handler).GenerateAsync("Hi", "gpt-image-test", default));
        Assert.IsType<ClientResultException>(error.InnerException);
        Assert.DoesNotContain("private detail", error.Message);
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SdkCancellation_DistinguishesCallerCancellationFromTimeout(bool callerCancelled)
    {
        using var cts = new CancellationTokenSource();
        var handler = new Handler("{}") { Failure = () => {
            if (callerCancelled) cts.Cancel();
            return new OperationCanceledException();
        }};
        var task = Service(handler).GenerateAsync("Hi", "gpt-image-test", cts.Token);
        if (callerCancelled) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        else await Assert.ThrowsAsync<ChatProviderTimeoutException>(() => task);
    }

    [Fact]
    public async Task GeneratedImages_PersistAcrossReopenAndArePassedToChatHistory()
    {
        using var database = new SqliteTestDatabase();
        var store = database.Store();
        var id = (await store.CreateAsync(default)).Id;
        var generated = await store.GenerateImageAsync(id, "A boat", "gpt-image-test", default);
        Assert.Single(generated!.Images!);
        using var reopened = new SqliteTestDatabase(database.Filename);
        var chat = new StubChat();
        var restored = reopened.Store(chat);
        var messages = (await restored.GetAsync(id, default))!.Messages;
        Assert.Equal(2, messages.Count);
        Assert.Equal("A boat", messages[0].Content);
        Assert.Equal(ImageAttachmentTests.Png, Assert.Single(messages[1].Images!).Base64Data);
        await restored.SendAsync(id, "What color is it?", default);
        Assert.Single(Assert.Single(chat.Histories)[1].Images!);
        Assert.True(await restored.DeleteAsync(id, default));
        Assert.Null(await restored.GetAsync(id, default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedOrCancelledGeneration_DoesNotPersistPartialTurn(bool cancel)
    {
        using var database = new SqliteTestDatabase();
        using var cts = new CancellationTokenSource();
        var generator = new StubImageGeneration { Handler = token => {
            if (cancel) { cts.Cancel(); token.ThrowIfCancellationRequested(); }
            throw new HttpRequestException("private error");
        }};
        var store = database.Store(imageService: generator);
        var id = (await store.CreateAsync(default)).Id;
        var task = store.GenerateImageAsync(id, "A boat", "gpt-image-test", cts.Token);
        if (cancel) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        else await Assert.ThrowsAsync<ChatProviderException>(() => task);
        Assert.Empty((await store.GetAsync(id, default))!.Messages);
        generator.Handler = null;
        Assert.NotNull(await store.GenerateImageAsync(id, "Retry", "gpt-image-test", default).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task MissingConversation_DoesNotGenerate()
    {
        using var database = new SqliteTestDatabase();
        var store = database.Store(imageService: new StubImageGeneration { Handler = _ => throw new Exception("must not call") });
        Assert.Null(await store.GenerateImageAsync(Guid.NewGuid(), "A boat", "gpt-image-test", default));
    }

    [Theory]
    [InlineData("", "gpt-image-test")]
    [InlineData("  ", "gpt-image-test")]
    [InlineData("A boat", "")]
    public void Contract_RequiresPromptAndModel(string prompt, string model)
    {
        var request = new GenerateImageRequest { Prompt = prompt, Model = model };
        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
    }

    private static ImageGenerationService Service(Handler handler) => new(new TestImageClientFactory(handler));

    private sealed class TestImageClientFactory(Handler handler) : IImageClientFactory
    {
        public async Task<ImageClient> CreateImageClientAsync(string model, CancellationToken cancellationToken = default)
        {
            // Use the real SDK serialization pipeline over an in-memory HTTP transport.
            if (!ImageModels.SupportsGeneration(model)) throw new InvalidModelException();
            await new Catalog().ResolveAsync(model, cancellationToken);
            return new ImageClient(model, new ApiKeyCredential("test-key"), new OpenAIClientOptions
            {
                Endpoint = new Uri("https://provider.example/v1/"),
                Transport = new HttpClientPipelineTransport(new HttpClient(handler)),
                RetryPolicy = new ClientRetryPolicy(0)
            });
        }
    }

    [Fact]
    public async Task Factory_CreatesSdkClientWithConfiguredEndpointAndValidatesModels()
    {
        var factory = new LlmClientFactory(Options.Create(new LlmOptions
        {
            Endpoint = "https://provider.example/custom/v1", ApiKey = "test-key", Model = "chat-model"
        }), new Catalog());
        var client = await factory.CreateImageClientAsync("gpt-image-test");
#pragma warning disable OPENAI001 // Endpoint inspection is experimental in the pinned SDK.
        Assert.Equal(new Uri("https://provider.example/custom/v1"), client.Endpoint);
#pragma warning restore OPENAI001
        await Assert.ThrowsAsync<InvalidModelException>(() => factory.CreateImageClientAsync("chat-model"));
        await Assert.ThrowsAsync<InvalidModelException>(() => factory.CreateImageClientAsync("gpt-image-missing"));
    }

    private sealed class Catalog : IModelCatalog
    {
        public string DefaultModel => "chat-model";
        public Task<IReadOnlyList<string>> GetModelsAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<string>>(["gpt-image-test"]);
        public Task<string> ResolveAsync(string? model, CancellationToken token) => model == "gpt-image-test"
            ? Task.FromResult(model) : throw new InvalidModelException();
    }

    private sealed class Handler(string json) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public Func<Exception>? Failure { get; init; }
        public string? Url { get; private set; }
        public string? Body { get; private set; }
        public string? Authorization { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            if (Failure is not null) throw Failure();
            Url = request.RequestUri!.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Authorization = request.Headers.Authorization?.ToString();
            return new HttpResponseMessage(Status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        }
    }
}
