using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Contracts;
using AppUsage = ChatbotAppDotNet.Application.Models.TokenUsage;
using ApiUsage = ChatbotAppDotNet.Contracts.TokenUsage;

namespace ChatbotAppDotNet.Tests;

public sealed class TokenUsageTests
{
    [Fact]
    public async Task Usage_PersistsForChatAndImages_AndIsIsolatedPerConversation()
    {
        using var database = new SqliteTestDatabase();
        var chat = new StubChat { Usage = new AppUsage(100, 20, 120) };
        var generator = new StubImageGeneration { Usage = new AppUsage(30, 200, 230) };
        var store = database.Store(chat, imageService: generator);
        var id = (await store.CreateAsync(default)).Id;
        var other = (await store.CreateAsync(default)).Id;
        var reply = await store.SendAsync(id, "Hi", default);
        Assert.Equal(chat.Usage, reply!.Usage);
        await store.GenerateImageAsync(id, "A boat", "gpt-image-test", default);
        using var reopened = new SqliteTestDatabase(database.Filename);
        var saved = (await reopened.Store().GetAsync(id, default))!.Messages;
        Assert.Equal(chat.Usage, saved[1].Usage);
        Assert.Equal(generator.Usage, saved[3].Usage);
        Assert.Null(saved[0].Usage);
        Assert.Empty((await store.GetAsync(other, default))!.Messages);
        var contract = new Conversation(id, saved.Select(m => new ConversationMessage(m.Role, m.Content,
            Usage: m.Usage is null ? null : new ApiUsage(m.Usage.InputTokens, m.Usage.OutputTokens, m.Usage.TotalTokens))).ToArray());
        Assert.Equal(new ConversationTokenUsage(130, 220, 350, 0), contract.Usage);
    }

    [Fact]
    public async Task FailedCall_DoesNotSaveUsageOrChangeTotals()
    {
        using var database = new SqliteTestDatabase();
        var chat = new StubChat { Usage = new AppUsage(10, 5, 15) };
        var store = database.Store(chat);
        var id = (await store.CreateAsync(default)).Id;
        await store.SendAsync(id, "Success", default);
        chat.Failure = new HttpRequestException();
        await Assert.ThrowsAsync<ChatProviderException>(() => store.SendAsync(id, "Failure", default));
        var messages = (await store.GetAsync(id, default))!.Messages;
        Assert.Equal(2, messages.Count);
        Assert.Equal(15, messages[1].Usage!.TotalTokens);
    }

    [Fact]
    public void Summary_CountsMissingAndPartialCallsWithoutInventingZeros()
    {
        ConversationMessage[] messages = [new("user", "Hi"), new("assistant", "Old"),
            new("assistant", "Partial", Usage: new ApiUsage(10, null, null)),
            new("assistant", "Known", Usage: new ApiUsage(0, 5, 5))];
        Assert.Equal(new ConversationTokenUsage(10, 5, 5, 2), ConversationTokenUsage.FromMessages(messages));
        Assert.Equal(new ConversationTokenUsage(0, 0, 0, 0), ConversationTokenUsage.FromMessages([]));
    }

    [Fact]
    public void MissingUsage_IsNotZero_AndTotalsCanBeDerivedOnlyFromBothComponents()
    {
        Assert.Null(AppUsage.FromCounts(null, null, null));
        Assert.Equal(new AppUsage(10, 20, 30), AppUsage.FromCounts(10, 20, null));
        Assert.Equal(new AppUsage(10, null, null), AppUsage.FromCounts(10, null, null));
        Assert.Equal(new AppUsage(0, 0, 0), AppUsage.FromCounts(0, 0, 0));
    }
}
