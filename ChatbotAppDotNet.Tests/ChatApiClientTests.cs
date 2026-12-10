using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ChatbotAppDotNet.Cli.Services;
using ChatbotAppDotNet.Contracts;

namespace ChatbotAppDotNet.Tests;

public sealed class ChatApiClientTests
{
    [Fact]
    public async Task CreatesConversationAndSendsMessageToItsEndpoint()
    {
        var id = Guid.NewGuid();
        var requests = new List<string>();
        using var handler = new StubHandler(async request =>
        {
            requests.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            if (requests.Count == 1)
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new Conversation(id, [])) };
            var body = await request.Content!.ReadFromJsonAsync<SendMessageRequest>();
            Assert.Equal("Hello", body!.Message);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new SendMessageResponse("Hi", new TokenUsage(10, 5, 15))) };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var client = new ChatApiClient(http);
        var conversation = await client.CreateConversationAsync(default);
        var reply = await client.SendAsync(conversation.Id, "Hello", default);
        Assert.Equal("Hi", reply.Reply);
        Assert.Equal(new TokenUsage(10, 5, 15), reply.Usage);
        Assert.Equal(new[] { "POST /api/conversations", $"POST /api/conversations/{id}/messages" }, requests);
    }

    [Fact]
    public async Task ApiFailure_PreservesStatusCode()
    {
        using var handler = new StubHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var exception = await Assert.ThrowsAsync<HttpRequestException>(
            () => new ChatApiClient(http).SendAsync(Guid.NewGuid(), "Hello", default));
        Assert.Equal(HttpStatusCode.BadGateway, exception.StatusCode);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }
}
