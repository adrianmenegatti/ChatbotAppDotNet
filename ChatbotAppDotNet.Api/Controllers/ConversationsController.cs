using ChatbotAppDotNet.Application.Exceptions;
using ChatbotAppDotNet.Application.Models;
using ChatbotAppDotNet.Application.Services;
using ChatbotAppDotNet.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http.Features;
using System.Text.Json;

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
                request.Images?.Select(image => new ChatImage(image.MediaType, image.Base64Data)).ToArray(), model: request.Model);
            return response is null ? NotFound() : Ok(new SendMessageResponse(response.Content, ToUsage(response.Usage)));
        }
        catch (InvalidModelException)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Select a model available on this server.");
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

    [HttpPost("{id:guid}/messages/stream")]
    [RequestSizeLimit(29_000_000)]
    [Produces("text/event-stream")]
    public async Task<IActionResult> Stream(
        Guid id, SendMessageRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var reply = await conversations.SendAsync(id, request.Message?.Trim() ?? string.Empty,
                cancellationToken, request.Images?.Select(image => new ChatImage(image.MediaType, image.Base64Data)).ToArray(),
                (text, token) => WriteEventAsync("delta", new { text }, token), request.Model);
            if (reply is null) return NotFound();
            // Completion is acknowledged only after the whole turn has committed to storage.
            await WriteEventAsync("done", new SendMessageResponse(reply.Content, ToUsage(reply.Usage)), cancellationToken);
            return new EmptyResult();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception exception) when (exception is InvalidModelException or ConversationConflictException or ChatProviderTimeoutException or ChatProviderException)
        {
            var status = exception switch
            {
                InvalidModelException => StatusCodes.Status400BadRequest,
                ConversationConflictException => StatusCodes.Status409Conflict,
                ChatProviderTimeoutException => StatusCodes.Status504GatewayTimeout,
                _ => StatusCodes.Status502BadGateway
            };
            if (!Response.HasStarted) return Problem(statusCode: status, title: "The response could not be completed.");
            await WriteEventAsync("error", new { status }, cancellationToken);
            return new EmptyResult();
        }
    }

    private async Task WriteEventAsync(string name, object data, CancellationToken cancellationToken)
    {
        if (!Response.HasStarted)
        {
            Response.ContentType = "text/event-stream";
            Response.Headers.CacheControl = "no-cache, no-transform";
            Response.Headers["X-Accel-Buffering"] = "no";
            HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        }
        await Response.WriteAsync($"event: {name}\ndata: {JsonSerializer.Serialize(data, JsonSerializerOptions.Web)}\n\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }

    [HttpPost("{id:guid}/images")]
    [RequestSizeLimit(100_000)]
    [ProducesResponseType<ConversationMessage>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ConversationMessage>> GenerateImage(Guid id, GenerateImageRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var message = await conversations.GenerateImageAsync(id, request.Prompt.Trim(), request.Model, cancellationToken);
            return message is null ? NotFound() : Ok(new ConversationMessage(message.Role, message.Content,
                message.Images?.Select(image => new ImageAttachment(image.MediaType, image.Base64Data)).ToArray(), ToUsage(message.Usage)));
        }
        catch (InvalidModelException)
        {
            return Problem(statusCode: 400, title: "Select an available image generation model.");
        }
        catch (ConversationConflictException)
        {
            return Problem(statusCode: 409, title: "The conversation changed. Reload before trying again.");
        }
        catch (ChatProviderTimeoutException)
        {
            return Problem(statusCode: 504, title: "Image generation timed out.");
        }
        catch (ChatProviderException)
        {
            return Problem(statusCode: 502, title: "The provider could not generate an image.");
        }
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        await conversations.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound();
    private static ChatbotAppDotNet.Contracts.TokenUsage? ToUsage(ChatbotAppDotNet.Application.Models.TokenUsage? usage) =>
        usage is null ? null : new(usage.InputTokens, usage.OutputTokens, usage.TotalTokens);

    private static Conversation ToContract(ConversationSnapshot conversation) =>
        new(conversation.Id, conversation.Messages.Select(message =>
            new ConversationMessage(message.Role, message.Content,
                message.Images?.Select(image => new ImageAttachment(image.MediaType, image.Base64Data)).ToArray(), ToUsage(message.Usage))).ToArray());
}
