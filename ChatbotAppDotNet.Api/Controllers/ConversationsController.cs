using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace ChatbotAppDotNet.Api.Controllers;

[ApiController]
[Route("api/conversations")]
public sealed class ConversationsController(IConversationService conversations) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<Conversation>(StatusCodes.Status201Created)]
    public async Task<ActionResult<Conversation>> Create(CancellationToken cancellationToken)
    {
        var conversation = await conversations.CreateAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = conversation.Id }, ToContract(conversation));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<Conversation>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Conversation>> Get(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetAsync(id, cancellationToken);
        return conversation is null ? NotFound() : Ok(ToContract(conversation));
    }

    [HttpPost("{id:guid}/messages")]
    [RequestSizeLimit(29_000_000)]
    [ProducesResponseType<SendMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<SendMessageResponse>> Send(
        Guid id, SendMessageRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await conversations.SendAsync(id, request.Message?.Trim() ?? string.Empty, cancellationToken,
                request.Images?.Select(image => new ChatImage(image.MediaType, image.Base64Data)).ToArray());
            return response is null ? NotFound() : Ok(new SendMessageResponse(response));
        }
        catch (ConversationConflictException)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict,
                title: "The conversation changed.", detail: "Reload the conversation before sending another message.");
        }
        catch (ChatProviderTimeoutException)
        {
            return Problem(statusCode: StatusCodes.Status504GatewayTimeout,
                title: "The language model request timed out.");
        }
        catch (ChatProviderException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway,
                title: "The language model request failed.",
                detail: "Check the server's provider configuration and connectivity.");
        }
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        await conversations.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
    private static Conversation ToContract(ConversationSnapshot conversation) =>
        new(conversation.Id, conversation.Messages.Select(message =>
            new ConversationMessage(message.Role, message.Content,
                message.Images?.Select(image => new ImageAttachment(image.MediaType, image.Base64Data)).ToArray())).ToArray());
}
