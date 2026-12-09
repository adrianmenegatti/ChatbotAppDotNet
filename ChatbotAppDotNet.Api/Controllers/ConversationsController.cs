using System.ClientModel;
using ChatbotAppDotNet.Api.Services;
using ChatbotAppDotNet.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace ChatbotAppDotNet.Api.Controllers;

[ApiController]
[Route("api/conversations")]
public sealed class ConversationsController(ConversationStore conversations) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<Conversation>(StatusCodes.Status201Created)]
    public ActionResult<Conversation> Create()
    {
        var conversation = conversations.Create();
        return CreatedAtAction(nameof(Get), new { id = conversation.Id }, conversation);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<Conversation>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Conversation>> Get(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetAsync(id, cancellationToken);
        return conversation is null ? NotFound() : Ok(conversation);
    }

    [HttpPost("{id:guid}/messages")]
    [ProducesResponseType<SendMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<SendMessageResponse>> Send(
        Guid id, SendMessageRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await conversations.SendAsync(id, request.Message.Trim(), cancellationToken);
            return response is null ? NotFound() : Ok(response);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Problem(statusCode: StatusCodes.Status504GatewayTimeout,
                title: "The language model request timed out.");
        }
        catch (Exception exception) when (exception is ClientResultException or HttpRequestException or AggregateException)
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
}
