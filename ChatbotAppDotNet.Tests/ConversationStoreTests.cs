using ChatbotAppDotNet.Api.Services;
using ChatbotAppDotNet.Application.Services;

namespace ChatbotAppDotNet.Tests;

public sealed class ConversationStoreTests
{
    [Fact]
    public async Task Conversations_HaveIndependentServicesAndTranscripts()
    {
        var createdServices = new List<StubChat>();
        var store = new ConversationStore(() =>
        {
            var chat = new StubChat();
            createdServices.Add(chat);
            return chat;
        });
        var first = store.Create();
        var second = store.Create();
        await store.SendAsync(first.Id, "Hello", default);
        var snapshot = await store.GetAsync(first.Id, default);
        Assert.Equal(new[] { "user", "assistant" }, snapshot!.Messages.Select(m => m.Role));
        Assert.Equal(new[] { "Hello", "Reply: Hello" }, snapshot.Messages.Select(m => m.Content));
        Assert.Empty((await store.GetAsync(second.Id, default))!.Messages);
        Assert.NotSame(createdServices[0], createdServices[1]);
        await store.SendAsync(first.Id, "Follow-up", default);
        Assert.Equal(2, snapshot.Messages.Count); // Reads return a snapshot, not mutable state.
        Assert.Equal(4, (await store.GetAsync(first.Id, default))!.Messages.Count);
    }

    [Fact]
    public async Task DeletedAndUnknownConversations_AreNotFound()
    {
        var store = new ConversationStore(() => new StubChat());
        var conversation = store.Create();
        Assert.True(await store.DeleteAsync(conversation.Id, default));
        Assert.False(await store.DeleteAsync(conversation.Id, default));
        Assert.Null(await store.GetAsync(conversation.Id, default));
        Assert.Null(await store.SendAsync(conversation.Id, "Hello", default));
        Assert.Null(await store.GetAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task FailedTurn_DoesNotChangeTranscriptAndReleasesLock()
    {
        var chat = new StubChat { Failure = new HttpRequestException() };
        var store = new ConversationStore(() => chat);
        var id = store.Create().Id;
        await Assert.ThrowsAsync<HttpRequestException>(() => store.SendAsync(id, "Failed", default));
        Assert.Empty((await store.GetAsync(id, default))!.Messages);
        chat.Failure = null;
        Assert.NotNull(await store.SendAsync(id, "Retry", default));
    }

    [Fact]
    public async Task TurnsInSameConversation_AreSerializedWhileOtherSessionsProceed()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var store = new ConversationStore(() => new StubChat
        {
            Handler = async (prompt, token) =>
            {
                Interlocked.Increment(ref calls);
                if (prompt == "First")
                {
                    entered.SetResult();
                    await release.Task.WaitAsync(token);
                }
                return prompt;
            }
        });
        var id = store.Create().Id;
        var first = store.SendAsync(id, "First", default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = store.SendAsync(id, "Second", default);
        try
        {
            Assert.False(second.IsCompleted);
            Assert.Equal(1, calls);
            await store.SendAsync(store.Create().Id, "Independent", default).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(2, calls);
        }
        finally { release.TrySetResult(); }
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { "First", "First", "Second", "Second" },
            (await store.GetAsync(id, default))!.Messages.Select(m => m.Content));
    }

    [Fact]
    public async Task CancelledTurn_LeavesTranscriptEmptyAndAllowsRetry()
    {
        var store = new ConversationStore(() => new StubChat());
        var id = store.Create().Id;
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SendAsync(id, "Cancelled", cts.Token));
        Assert.Empty((await store.GetAsync(id, default))!.Messages);
        Assert.NotNull(await store.SendAsync(id, "Retry", default));
    }

    internal sealed class StubChat : IChatService
    {
        public Exception? Failure { get; set; }
        public Func<string, CancellationToken, Task<string>>? Handler { get; init; }
        public Task<string> ChatAsync(string prompt, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is not null) return Task.FromException<string>(Failure);
            return Handler?.Invoke(prompt, cancellationToken) ?? Task.FromResult($"Reply: {prompt}");
        }
    }
}
