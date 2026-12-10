using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Application.Models;

namespace ChatbotAppDotNet.Tests;

public sealed class StreamingConversationTests
{
    [Fact]
    public async Task DeltasArriveBeforeCommit_AndOnlyCompleteTurnIsSaved()
    {
        using var database = new SqliteTestDatabase();
        var chat = new StubChat { StreamHandler = async (delta, token) => {
            await delta("Pur", token); await delta("ple", token); return "Purple";
        }};
        var store = database.Store(chat);
        var id = (await store.CreateAsync(default)).Id;
        var chunks = new List<string>();
        var reply = await store.SendAsync(id, "Image color?", default, [new("image/png", ImageAttachmentTests.Png)],
            async (text, token) => { chunks.Add(text); Assert.Empty((await store.GetAsync(id, token))!.Messages); });
        Assert.Equal(new[] { "Pur", "ple" }, chunks);
        Assert.Equal("Purple", reply!.Content);
        using var reopened = new SqliteTestDatabase(database.Filename);
        var history = (await reopened.Store().GetAsync(id, default))!.Messages;
        Assert.Equal(2, history.Count);
        Assert.Equal("Purple", history[1].Content);
        Assert.Single(history[0].Images!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailureOrCancellation_DiscardsPartialTurnAndReleasesLock(bool cancel)
    {
        using var database = new SqliteTestDatabase();
        using var cts = new CancellationTokenSource();
        var chat = new StubChat { StreamHandler = async (delta, token) => {
            await delta("Partial", token);
            if (cancel) { cts.Cancel(); token.ThrowIfCancellationRequested(); }
            throw new HttpRequestException("provider failed");
        }};
        var store = database.Store(chat);
        var id = (await store.CreateAsync(default)).Id;
        var task = store.SendAsync(id, "Hello", cts.Token, null, (_, _) => Task.CompletedTask);
        if (cancel) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        else await Assert.ThrowsAsync<ChatProviderException>(() => task);
        Assert.Empty((await store.GetAsync(id, default))!.Messages);
        await store.SendAsync(id, "Retry", default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, (await store.GetAsync(id, default))!.Messages.Count);
    }

    [Fact]
    public async Task MissingConversation_DoesNotEmitDeltas()
    {
        using var database = new SqliteTestDatabase();
        Assert.Null(await database.Store().SendAsync(Guid.NewGuid(), "Hello", default, null,
            (_, _) => throw new Exception("Must not emit")));
    }
}
