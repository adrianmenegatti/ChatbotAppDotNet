using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Infrastructure.Services;
using ChatbotAppDotNet.Infrastructure.Persistence;
using ChatbotAppDotNet.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace ChatbotAppDotNet.Tests;

public sealed class SqliteConversationServiceTests
{
    [Fact]
    public async Task History_PersistsAcrossDatabaseAndServiceInstancesInSequenceOrder()
    {
        using var database = new SqliteTestDatabase();
        var firstStore = database.Store();
        var conversation = await firstStore.CreateAsync(default);
        await firstStore.SendAsync(conversation.Id, "First question", default);
        using var reopened = new SqliteTestDatabase(database.Filename);
        var chat = new StubChat();
        var newStore = reopened.Store(chat);
        var before = await newStore.GetAsync(conversation.Id, default);
        Assert.Equal(2, before!.Messages.Count);
        await newStore.SendAsync(conversation.Id, "Second question", default);
        Assert.Equal(new[] { new ChatHistoryMessage("user", "First question"), new("assistant", "Reply: First question") },
            Assert.Single(chat.Histories));
        var after = await newStore.GetAsync(conversation.Id, default);
        Assert.Equal(new[] { "First question", "Reply: First question", "Second question", "Reply: Second question" },
            after!.Messages.Select(message => message.Content));
        Assert.Equal(2, before.Messages.Count);
        await using var db = reopened.CreateDbContext();
        var stored = await db.Conversations.SingleAsync();
        Assert.Equal(2, stored.Version);
        Assert.True(stored.CreatedAtUtc <= stored.UpdatedAtUtc);
        Assert.Equal(new long[] { 0, 1, 2, 3 }, await db.Messages.OrderBy(m => m.Sequence).Select(m => m.Sequence).ToArrayAsync());
    }

    [Fact]
    public async Task Conversations_HaveIsolatedHistories()
    {
        using var database = new SqliteTestDatabase();
        var chat = new StubChat();
        var store = database.Store(chat);
        var first = await store.CreateAsync(default);
        var second = await store.CreateAsync(default);
        await store.SendAsync(first.Id, "Private", default);
        await store.SendAsync(second.Id, "Independent", default);
        Assert.All(chat.Histories, history => Assert.Empty(history));
        Assert.Equal(2, (await store.GetAsync(first.Id, default))!.Messages.Count);
        Assert.Equal("Independent", (await store.GetAsync(second.Id, default))!.Messages[0].Content);
    }

    [Fact]
    public async Task Delete_CascadesMessagesAndUnknownConversationsAreNotFound()
    {
        using var database = new SqliteTestDatabase();
        var store = database.Store();
        var conversation = await store.CreateAsync(default);
        await store.SendAsync(conversation.Id, "Hello", default);
        Assert.True(await store.DeleteAsync(conversation.Id, default));
        Assert.False(await store.DeleteAsync(conversation.Id, default));
        Assert.Null(await store.GetAsync(conversation.Id, default));
        Assert.Null(await store.SendAsync(conversation.Id, "Hello", default));
        Assert.Null(await store.GetAsync(Guid.NewGuid(), default));
        await using var db = database.CreateDbContext();
        Assert.Empty(await db.Messages.ToListAsync());
        Assert.Empty(await db.Conversations.ToListAsync());
    }

    [Fact]
    public async Task FailedTurn_DoesNotChangeHistoryAndAllowsRetry()
    {
        using var database = new SqliteTestDatabase();
        var chat = new StubChat();
        var store = database.Store(chat);
        var id = (await store.CreateAsync(default)).Id;
        await store.SendAsync(id, "Successful", default);
        chat.Failure = new HttpRequestException();
        await Assert.ThrowsAsync<ChatProviderException>(() => store.SendAsync(id, "Failed", default));
        Assert.Equal(2, (await store.GetAsync(id, default))!.Messages.Count);
        chat.Failure = null;
        await store.SendAsync(id, "Retry", default);
        Assert.DoesNotContain(chat.Histories.Last(), message => message.Content == "Failed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancellation_BeforeOrAfterProviderReplyDoesNotSaveTurn(bool afterReply)
    {
        using var database = new SqliteTestDatabase();
        using var cancellation = new CancellationTokenSource();
        var chat = new StubChat { Handler = (_, _, _) => { cancellation.Cancel(); return Task.FromResult("Reply"); } };
        var store = database.Store(chat);
        var id = (await store.CreateAsync(default)).Id;
        if (!afterReply) cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SendAsync(id, "Cancelled", cancellation.Token));
        Assert.Empty((await store.GetAsync(id, default))!.Messages);
        await using var db = database.CreateDbContext();
        Assert.Equal(0, (await db.Conversations.SingleAsync()).Version);
    }

    [Fact]
    public async Task ProviderTimeout_IsTranslatedWithoutSavingHistory()
    {
        using var database = new SqliteTestDatabase();
        var store = database.Store(new StubChat { Failure = new OperationCanceledException("provider timeout") });
        var id = (await store.CreateAsync(default)).Id;
        await Assert.ThrowsAsync<ChatProviderTimeoutException>(() => store.SendAsync(id, "Hello", default));
        Assert.Empty((await store.GetAsync(id, default))!.Messages);
    }

    [Fact]
    public async Task DatabaseFailure_RollsBackBothMessagesAndMetadata()
    {
        using var database = new SqliteTestDatabase();
        var store = database.Store();
        var id = (await store.CreateAsync(default)).Id;
        await using (var db = database.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER reject_assistant BEFORE INSERT ON Messages
                WHEN NEW.Role = 'assistant' BEGIN SELECT RAISE(ABORT, 'test failure'); END;
                """);
        }
        await Assert.ThrowsAsync<DbUpdateException>(() => store.SendAsync(id, "Hello", default));
        await using (var db = database.CreateDbContext())
        {
            Assert.Empty(await db.Messages.ToListAsync());
            Assert.Equal(0, (await db.Conversations.SingleAsync()).Version);
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_assistant;");
        }
        Assert.NotNull(await store.SendAsync(id, "Retry", default));
    }

    [Fact]
    public async Task ConcurrentTurns_AreSerializedAcrossStoresWithinTheProcess()
    {
        using var database = new SqliteTestDatabase();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstStore = database.Store(new StubChat { Handler = async (prompt, _, token) =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(token);
            return prompt;
        }});
        var secondChat = new StubChat();
        var secondStore = database.Store(secondChat);
        var id = (await firstStore.CreateAsync(default)).Id;
        var first = firstStore.SendAsync(id, "First", default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = secondStore.SendAsync(id, "Second", default);
        try
        {
            Assert.False(second.IsCompleted);
            var otherId = (await secondStore.CreateAsync(default)).Id;
            await secondStore.SendAsync(otherId, "Independent", default).WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { release.TrySetResult(); }
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { "First", "First" }, secondChat.Histories.Last().Select(m => m.Content));
        Assert.Equal(4, (await secondStore.GetAsync(id, default))!.Messages.Count);
    }

    [Fact]
    public async Task SeparateProcessLocks_RejectStaleTurnWithoutPartialWrites()
    {
        using var database = new SqliteTestDatabase();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = database.Store(new StubChat { Handler = async (_, _, token) =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(token);
            return "Stale answer";
        }}, new ConversationLocks());
        var fast = database.Store(locks: new ConversationLocks());
        var id = (await slow.CreateAsync(default)).Id;
        var staleTurn = slow.SendAsync(id, "Stale question", default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try { await fast.SendAsync(id, "Winning question", default); }
        finally { release.TrySetResult(); }
        await Assert.ThrowsAsync<ConversationConflictException>(() => staleTurn);
        Assert.Equal(new[] { "Winning question", "Reply: Winning question" },
            (await fast.GetAsync(id, default))!.Messages.Select(m => m.Content));
    }

    [Fact]
    public async Task Migrations_AreAppliedAndMatchTheCurrentModel()
    {
        using var database = new SqliteTestDatabase();
        await using var db = database.CreateDbContext();
        Assert.Equal(2, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
