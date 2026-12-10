using System.ComponentModel.DataAnnotations;
using ChatbotAppDotNet.Contracts;
using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ChatbotAppDotNet.Tests;

public sealed class ImageAttachmentTests
{
    internal const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a0yMAAAAASUVORK5CYII=";
    private static bool Valid(SendMessageRequest request) =>
        Validator.TryValidateObject(request, new ValidationContext(request), [], true);

    [Fact]
    public void Contract_AcceptsImageOnlyAndLegacyTextRequests()
    {
        Assert.True(Valid(new() { Images = [new("image/png", Png)] }));
        Assert.True(Valid(new() { Message = "Hello" }));
        Assert.True(Valid(new() { Message = null, Images = [new("image/png", Png)] }));
    }

    [Theory]
    [InlineData("image/png", "not base64!")]
    [InlineData("image/png", "")]
    [InlineData("image/svg+xml", Png)]
    [InlineData("image/jpeg", Png)]
    [InlineData("image/png", "aGVsbG8=")]
    public void Contract_RejectsInvalidImages(string mediaType, string data) =>
        Assert.False(Valid(new() { Message = "Hello", Images = [new(mediaType, data)] }));

    [Fact]
    public void Contract_RejectsTooManyOversizedAndNullImages()
    {
        Assert.False(Valid(new() { Images = Enumerable.Repeat(new ImageAttachment("image/png", Png), 5).ToList() }));
        Assert.False(Valid(new() { Images = [null!] }));
        Assert.False(Valid(new() { Images = [new("image/png", new string('A', SendMessageRequest.MaxBase64Length + 1))] }));
        var bytes = new byte[SendMessageRequest.MaxImageBytes + 1];
        Convert.FromBase64String(Png).CopyTo(bytes, 0);
        Assert.False(Valid(new() { Images = [new("image/png", Convert.ToBase64String(bytes))] }));
    }

    [Fact]
    public async Task Images_SurviveReopenAndAreIncludedInFollowUpHistory()
    {
        using var database = new SqliteTestDatabase();
        var chat = new StubChat();
        var store = database.Store(chat);
        var id = (await store.CreateAsync(default)).Id;
        ChatImage[] images = [new("image/png", Png)];
        await store.SendAsync(id, "", default, images);
        Assert.Equal(images, Assert.Single(chat.ImageRequests));
        using var reopened = new SqliteTestDatabase(database.Filename);
        var next = new StubChat();
        var restored = reopened.Store(next);
        Assert.Equal(images, (await restored.GetAsync(id, default))!.Messages[0].Images);
        await restored.SendAsync(id, "Describe that image again", default);
        Assert.Equal(images, Assert.Single(next.Histories)[0].Images);
        Assert.True(await restored.DeleteAsync(id, default));
        await using var db = reopened.CreateDbContext();
        Assert.Empty(await db.Messages.ToListAsync());
    }

    [Fact]
    public async Task FailedImageTurn_DoesNotPersistAttachments()
    {
        using var database = new SqliteTestDatabase();
        var store = database.Store(new StubChat { Failure = new HttpRequestException() });
        var id = (await store.CreateAsync(default)).Id;
        await Assert.ThrowsAsync<ChatbotAppDotNet.Application.Exceptions.ChatProviderException>(() =>
            store.SendAsync(id, "", default, [new("image/png", Png)]));
        Assert.Empty((await store.GetAsync(id, default))!.Messages);
    }

    [Fact]
    public async Task Migration_PreservesExistingTextMessages()
    {
        using var database = new SqliteTestDatabase();
        await using var db = database.CreateDbContext();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261210082041_InitialConversationStorage");
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Conversations (Id, CreatedAtUtc, UpdatedAtUtc, Version) VALUES ({id}, {DateTime.UtcNow}, {DateTime.UtcNow}, 0)");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Messages (Id, ConversationId, Sequence, Role, Content, CreatedAtUtc) VALUES ({Guid.NewGuid()}, {id}, 0, 'user', 'Existing text', {DateTime.UtcNow})");
        await migrator.MigrateAsync();
        var message = Assert.Single((await database.Store().GetAsync(id, default))!.Messages);
        Assert.Equal("Existing text", message.Content);
        Assert.Null(message.Images);
    }
}
