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
        var service = new ChatService(factory);

        var answer = await service.ChatAsync("What is 2 + 2?");

        Assert.Equal("4", answer);
        var client = Assert.Single(factory.Clients);
        var request = Assert.Single(client.Requests);
        Assert.Collection(request,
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
        await Assert.ThrowsAnyAsync<ArgumentException>(() => new ChatService(factory).ChatAsync(prompt!));
        Assert.Empty(factory.Clients);
    }

    [Fact]
    public async Task ChatAsync_DoesNotCarryHistoryBetweenRequests()
    {
        var factory = new FakeFactory();
        var service = new ChatService(factory);
        await service.ChatAsync("First question");
        await service.ChatAsync("Second question");

        Assert.Equal(2, factory.Clients.Count);
        var secondRequest = Assert.Single(factory.Clients[1].Requests);
        Assert.Equal(2, secondRequest.Count);
        Assert.Equal("Second question", secondRequest[1].Text);
        Assert.DoesNotContain(secondRequest, message => message.Text == "First question");
    }

    [Fact]
    public async Task ChatAsync_ForwardsCancellationAndDisposesClient()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var factory = new FakeFactory();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new ChatService(factory).ChatAsync("Question", cancellation.Token));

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
            () => new ChatService(factory).ChatAsync("Question"));

        Assert.Same(failure, actual);
        Assert.True(Assert.Single(factory.Clients).Disposed);
    }

    private sealed class FakeFactory : ILlmClientFactory
    {
        public List<FakeClient> Clients { get; } = [];
        public Exception? Failure { get; init; }
        public IChatClient CreateChatClient()
        {
            var client = new FakeClient { Failure = Failure };
            Clients.Add(client);
            return client;
        }
    }

    private sealed class FakeClient : IChatClient
    {
        public List<List<ChatMessage>> Requests { get; } = [];
        public CancellationToken Token { get; private set; }
        public bool Disposed { get; private set; }
        public Exception? Failure { get; init; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Requests.Add(messages.ToList());
            Token = cancellationToken;
            cancellationToken.ThrowIfCancellationRequested();
            return Failure is null
                ? Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "4")))
                : Task.FromException<ChatResponse>(Failure);
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() => Disposed = true;
    }
}
