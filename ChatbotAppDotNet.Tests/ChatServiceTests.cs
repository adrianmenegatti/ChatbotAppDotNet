using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Infrastructure.Services;
using Microsoft.Extensions.AI;

namespace ChatbotAppDotNet.Tests;

public sealed class ChatServiceTests
{
    [Fact]
    public async Task ChatAsync_SendsSystemAndUserMessagesAndReturnsAnswer()
    {
        var factory = new FakeFactory();
        var answer = await new ChatService(factory).ChatAsync("What is 2 + 2?", []);
        Assert.Equal("4", answer.Text);
        var client = Assert.Single(factory.Clients);
        Assert.Collection(Assert.Single(client.Requests),
            message => { Assert.Equal(ChatRole.System, message.Role); Assert.False(string.IsNullOrWhiteSpace(message.Text)); },
            message => { Assert.Equal(ChatRole.User, message.Role); Assert.Equal("What is 2 + 2?", message.Text); });
        Assert.True(client.Disposed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\n")]
    public async Task ChatAsync_RejectsEmptyPromptBeforeCreatingClient(string? prompt)
    {
        var factory = new FakeFactory();
        await Assert.ThrowsAnyAsync<ArgumentException>(() => new ChatService(factory).ChatAsync(prompt!, []));
        Assert.Empty(factory.Clients);
    }

    [Fact]
    public async Task ChatAsync_UsesSuppliedHistoryWithoutMutatingOrRetainingIt()
    {
        var factory = new FakeFactory();
        var service = new ChatService(factory);
        ChatHistoryMessage[] history = [new("user", "First question"), new("assistant", "4")];
        await service.ChatAsync("Second question", history);
        var request = Assert.Single(factory.Clients[0].Requests);
        Assert.Equal(new[] { ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User }, request.Select(m => m.Role));
        Assert.Equal(new[] { "First question", "4", "Second question" }, request.Skip(1).Select(m => m.Text));
        Assert.Equal(2, history.Length);
        await service.ChatAsync("Unrelated conversation", []);
        Assert.Equal(2, Assert.Single(factory.Clients[1].Requests).Count);
    }

    [Fact]
    public async Task ChatAsync_ForwardsCancellationAndDisposesClient()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var factory = new FakeFactory();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new ChatService(factory).ChatAsync("Question", [], cancellation.Token));
        var client = Assert.Single(factory.Clients);
        Assert.Equal(cancellation.Token, client.Token);
        Assert.True(client.Disposed);
    }

    [Fact]
    public async Task ChatAsync_PropagatesProviderFailureAndDisposesClient()
    {
        var failure = new HttpRequestException("Provider unavailable");
        var factory = new FakeFactory { Failure = failure };
        var actual = await Assert.ThrowsAsync<HttpRequestException>(
            () => new ChatService(factory).ChatAsync("Question", []));
        Assert.Same(failure, actual);
        Assert.True(Assert.Single(factory.Clients).Disposed);
    }

    [Fact]
    public async Task ChatAsync_SendsCurrentAndHistoricalImagesAsImageContent()
    {
        var factory = new FakeFactory();
        ChatImage[] images = [new("image/png", ImageAttachmentTests.Png)];
        await new ChatService(factory).ChatAsync("", [new("user", "Earlier", images)], default, images);
        var request = Assert.Single(Assert.Single(factory.Clients).Requests);
        foreach (var message in request.Skip(1))
        {
            var image = Assert.Single(message.Contents.OfType<DataContent>());
            Assert.Equal("image/png", image.MediaType);
            Assert.Equal(Convert.FromBase64String(ImageAttachmentTests.Png), image.Data.ToArray());
        }
        Assert.Equal("Earlier", request[1].Text);
        Assert.DoesNotContain(request[2].Contents, part => part is TextContent);
    }

    [Fact]
    public async Task Streaming_DeliversDeltasAndPreservesImagesAndHistory()
    {
        var factory = new FakeFactory();
        var deltas = new List<string>();
        ChatImage[] images = [new("image/png", ImageAttachmentTests.Png)];
        var reply = await new ChatService(factory).ChatAsync("Next", [new("user", "Earlier", images)],
            default, images, (text, _) => { deltas.Add(text); return Task.CompletedTask; });
        Assert.Equal(new[] { "Pur", "ple" }, deltas);
        Assert.Equal("Purple", reply.Text);
        var client = Assert.Single(factory.Clients);
        Assert.True(client.Disposed);
        Assert.All(Assert.Single(client.Requests).Skip(1), m => Assert.Single(m.Contents.OfType<DataContent>()));
    }

    [Fact]
    public async Task Streaming_PropagatesMidStreamFailureAndDisposesClient()
    {
        var factory = new FakeFactory { Failure = new HttpRequestException("interrupted") };
        var deltas = new List<string>();
        await Assert.ThrowsAsync<HttpRequestException>(() => new ChatService(factory).ChatAsync("Hello", [], default, null,
            (text, _) => { deltas.Add(text); return Task.CompletedTask; }));
        Assert.Equal(new[] { "Pur" }, deltas);
        Assert.True(Assert.Single(factory.Clients).Disposed);
    }

    [Fact]
    public async Task Streaming_CancellationStopsGenerationAndDisposesClient()
    {
        var factory = new FakeFactory();
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ChatService(factory).ChatAsync("Hello", [], cts.Token, null,
            (_, _) => { cts.Cancel(); return Task.CompletedTask; }));
        Assert.True(Assert.Single(factory.Clients).Disposed);
    }

    [Fact]
    public async Task ChatAsync_ForwardsSelectedModelToFactory()
    {
        var factory = new FakeFactory();
        await new ChatService(factory).ChatAsync("Hello", [], model: "model-b");
        Assert.Equal("model-b", factory.SelectedModel);
    }

    [Fact]
    public async Task GeneratedImages_AreSuppliedAsUserImageContextForChatFollowUps()
    {
        var factory = new FakeFactory();
        await new ChatService(factory).ChatAsync("What color?", [new("assistant", "Generated image.", [new("image/png", ImageAttachmentTests.Png)])]);
        var request = Assert.Single(Assert.Single(factory.Clients).Requests);
        Assert.Equal(ChatRole.Assistant, request[1].Role);
        Assert.Empty(request[1].Contents.OfType<DataContent>());
        Assert.Equal(ChatRole.User, request[2].Role);
        Assert.Single(request[2].Contents.OfType<DataContent>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TokenUsage_IsCapturedAfterTextCompletesWithoutDoubleCounting(bool stream)
    {
        var factory = new FakeFactory { Usage = new UsageDetails { InputTokenCount = 100, OutputTokenCount = 25, TotalTokenCount = 125 } };
        var reply = await new ChatService(factory).ChatAsync("Hello", [], onDelta: stream ? (_, _) => Task.CompletedTask : null);
        Assert.Equal(new TokenUsage(100, 25, 125), reply.Usage);
    }

    [Fact]
    public async Task TokenUsage_MissingStaysUnknownAndZeroRemainsZero()
    {
        Assert.Null((await new ChatService(new FakeFactory()).ChatAsync("Hello", [])).Usage);
        var factory = new FakeFactory { Usage = new UsageDetails { InputTokenCount = 0, OutputTokenCount = 0, TotalTokenCount = 0 } };
        Assert.Equal(new TokenUsage(0, 0, 0), (await new ChatService(factory).ChatAsync("Hello", [])).Usage);
    }

    private sealed class FakeFactory : ILlmClientFactory
    {
        public List<FakeClient> Clients { get; } = [];
        public string? SelectedModel { get; private set; }
        public Exception? Failure { get; set; }
        public UsageDetails? Usage { get; set; }
        public Task<IChatClient> CreateChatClientAsync(string? model = null, CancellationToken cancellationToken = default)
        {
            SelectedModel = model;
            var client = new FakeClient { Failure = Failure, Usage = Usage };
            Clients.Add(client);
            return Task.FromResult<IChatClient>(client);
        }
    }

    private sealed class FakeClient : IChatClient
    {
        public List<List<ChatMessage>> Requests { get; } = [];
        public CancellationToken Token { get; private set; }
        public bool Disposed { get; private set; }
        public Exception? Failure { get; set; }
        public UsageDetails? Usage { get; set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Requests.Add(messages.ToList());
            Token = cancellationToken;
            cancellationToken.ThrowIfCancellationRequested();
            return Failure is null
                ? Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "4")) { Usage = Usage })
                : Task.FromException<ChatResponse>(Failure);
        }
        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Requests.Add(messages.ToList());
            Token = cancellationToken;
            yield return new ChatResponseUpdate(ChatRole.Assistant, "Pur");
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is not null) throw Failure;
            yield return new ChatResponseUpdate(ChatRole.Assistant, "ple") { FinishReason = ChatFinishReason.Stop };
            if (Usage is not null)
            {
                // Duplicate cumulative reports must not be added together.
                yield return new ChatResponseUpdate { Contents = [new UsageContent(Usage)] };
                yield return new ChatResponseUpdate { Contents = [new UsageContent(Usage)] };
            }
        }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() => Disposed = true;
    }
}
