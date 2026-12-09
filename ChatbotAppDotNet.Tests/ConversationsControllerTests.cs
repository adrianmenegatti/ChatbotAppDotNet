using System.ComponentModel.DataAnnotations;
using ChatbotAppDotNet.Api.Controllers;
using ChatbotAppDotNet.Api.Services;
using ChatbotAppDotNet.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace ChatbotAppDotNet.Tests;

public sealed class ConversationsControllerTests
{
    [Fact]
    public async Task CreateReadSendDelete_ReturnExpectedResults()
    {
        var controller = new ConversationsController(new ConversationStore(() => new ConversationStoreTests.StubChat()));
        var created = Assert.IsType<CreatedAtActionResult>(controller.Create().Result);
        var conversation = Assert.IsType<Conversation>(created.Value);
        Assert.Equal(nameof(ConversationsController.Get), created.ActionName);
        Assert.IsType<OkObjectResult>((await controller.Get(conversation.Id, default)).Result);
        var sent = Assert.IsType<OkObjectResult>((await controller.Send(conversation.Id,
            new SendMessageRequest { Message = " Hello " }, default)).Result);
        Assert.Equal("Reply: Hello", Assert.IsType<SendMessageResponse>(sent.Value).Reply);
        Assert.IsType<NoContentResult>(await controller.Delete(conversation.Id, default));
        Assert.IsType<NotFoundResult>((await controller.Get(conversation.Id, default)).Result);
        Assert.IsType<NotFoundResult>((await controller.Send(conversation.Id,
            new SendMessageRequest { Message = "Hello" }, default)).Result);
    }

    [Theory]
    [InlineData(502)]
    [InlineData(504)]
    public async Task ProviderErrors_ReturnSanitizedProblemDetails(int expectedStatus)
    {
        Exception failure = expectedStatus == 502
            ? new HttpRequestException("secret provider details")
            : new OperationCanceledException("secret provider details");
        var store = new ConversationStore(() => new ConversationStoreTests.StubChat { Failure = failure });
        var controller = new ConversationsController(store);
        var response = await controller.Send(store.Create().Id, new SendMessageRequest { Message = "Hello" }, default);
        var result = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(expectedStatus, result.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.DoesNotContain("secret", problem.Detail ?? "");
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
}
