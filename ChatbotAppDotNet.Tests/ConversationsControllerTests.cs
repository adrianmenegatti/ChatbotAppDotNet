using System.ComponentModel.DataAnnotations;
using ChatbotAppDotNet.Api.Controllers;
using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace ChatbotAppDotNet.Tests;

// Controller tests use only the application boundary: no EF, database, or provider.
public sealed class ConversationsControllerTests
{
    [Fact]
    public async Task CreateAndGet_MapApplicationResultsToHttpContracts()
    {
        var service = new FakeConversations();
        var controller = new ConversationsController(service);
        var created = Assert.IsType<CreatedAtActionResult>((await controller.Create(default)).Result);
        var conversation = Assert.IsType<Conversation>(created.Value);
        Assert.Equal(service.Id, conversation.Id);
        Assert.Equal(nameof(ConversationsController.Get), created.ActionName);
        Assert.Equal(service.Id, created.RouteValues!["id"]);
        var read = Assert.IsType<OkObjectResult>((await controller.Get(service.Id, default)).Result);
        Assert.Equal("Hello", Assert.Single(Assert.IsType<Conversation>(read.Value).Messages).Content);
    }

    [Fact]
    public async Task Send_TrimsInputAndForwardsIdAndCancellation()
    {
        var service = new FakeConversations();
        var controller = new ConversationsController(service);
        using var cancellation = new CancellationTokenSource();
        var result = Assert.IsType<OkObjectResult>((await controller.Send(service.Id,
            new SendMessageRequest { Message = " Hello " }, cancellation.Token)).Result);
        Assert.Equal("Reply", Assert.IsType<SendMessageResponse>(result.Value).Reply);
        Assert.Equal((service.Id, "Hello", cancellation.Token), service.LastSend);
    }

    [Fact]
    public async Task MissingConversation_ReturnsNotFound()
    {
        var controller = new ConversationsController(new FakeConversations { Missing = true });
        var id = Guid.NewGuid();
        Assert.IsType<NotFoundResult>((await controller.Get(id, default)).Result);
        Assert.IsType<NotFoundResult>((await controller.Send(id, new SendMessageRequest { Message = "Hello" }, default)).Result);
        Assert.IsType<NotFoundResult>(await controller.Delete(id, default));
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        var service = new FakeConversations();
        Assert.IsType<NoContentResult>(await new ConversationsController(service).Delete(service.Id, default));
    }

    [Theory]
    [InlineData(409)]
    [InlineData(502)]
    [InlineData(504)]
    public async Task ApplicationFailures_ReturnSanitizedProblemDetails(int expectedStatus)
    {
        var inner = new Exception("secret implementation details");
        Exception failure = expectedStatus switch
        {
            409 => new ConversationConflictException(inner),
            502 => new ChatProviderException(inner),
            _ => new ChatProviderTimeoutException(inner)
        };
        var service = new FakeConversations { Failure = failure };
        var response = await new ConversationsController(service).Send(service.Id,
            new SendMessageRequest { Message = "Hello" }, default);
        var result = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(expectedStatus, result.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.DoesNotContain("secret", problem.Detail ?? "");
    }

    [Fact]
    public async Task ClientCancellation_IsNotConvertedToProviderError()
    {
        var service = new FakeConversations { Failure = new OperationCanceledException() };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ConversationsController(service).Send(service.Id, new SendMessageRequest { Message = "Hello" }, default));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(null)]
    public void MessageContract_RejectsEmptyMessages(string? message)
    {
        var request = new SendMessageRequest { Message = message! };
        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
    }

    [Fact]
    public void MessageContract_RejectsOversizedMessages()
    {
        var request = new SendMessageRequest { Message = new string('x', 16001) };
        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
    }

    private sealed class FakeConversations : IConversationService
    {
        public Guid Id { get; } = Guid.NewGuid();
        public bool Missing { get; init; }
        public Exception? Failure { get; init; }
        public (Guid Id, string Message, CancellationToken Token) LastSend { get; private set; }
        public Task<ConversationSnapshot> CreateAsync(CancellationToken token) => Task.FromResult(new ConversationSnapshot(Id, []));
        public Task<ConversationSnapshot?> GetAsync(Guid id, CancellationToken token) =>
            Task.FromResult<ConversationSnapshot?>(Missing ? null : new(Id, [new("user", "Hello")]));
        public Task<string?> SendAsync(Guid id, string message, CancellationToken token, IReadOnlyList<ChatImage>? images = null)
        {
            LastSend = (id, message, token);
            return Failure is null ? Task.FromResult<string?>(Missing ? null : "Reply") : Task.FromException<string?>(Failure);
        }
        public Task<bool> DeleteAsync(Guid id, CancellationToken token) => Task.FromResult(!Missing);
    }
}
