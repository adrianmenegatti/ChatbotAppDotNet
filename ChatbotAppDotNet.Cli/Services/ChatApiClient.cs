using System.Net.Http.Json;
using ChatbotAppDotNet.Contracts;

namespace ChatbotAppDotNet.Cli.Services;

public sealed class ChatApiClient(HttpClient httpClient)
{
    public async Task<Conversation> CreateConversationAsync(CancellationToken cancellationToken)
    {
        using var response = await httpClient.PostAsync("api/conversations", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Conversation>(cancellationToken)
            ?? throw new HttpRequestException("The API returned an empty conversation.");
    }

    public async Task<SendMessageResponse> SendAsync(Guid id, string message, CancellationToken cancellationToken)
    {
        using var response = await httpClient.PostAsJsonAsync($"api/conversations/{id}/messages",
            new SendMessageRequest { Message = message }, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<SendMessageResponse>(cancellationToken)
            ?? throw new HttpRequestException("The API returned an empty response.");
        return result;
    }
}
