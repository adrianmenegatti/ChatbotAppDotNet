using System.Text.Json;
using ChatbotAppDotNet.Cli.Services;
using Microsoft.Extensions.Hosting;

using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancelHandler = (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancelHandler;

try
{
    var builder = Host.CreateApplicationBuilder(args);
    var baseUrl = builder.Configuration["ChatApi:BaseUrl"];
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var address)
        || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
    {
        Console.Error.WriteLine("Configuration error: ChatApi:BaseUrl must be an absolute HTTP or HTTPS URL.");
        return 1;
    }
    using var httpClient = new HttpClient
    {
        BaseAddress = new Uri(address.AbsoluteUri.TrimEnd('/') + "/"),
        Timeout = TimeSpan.FromMinutes(2)
    };
    var api = new ChatApiClient(httpClient);
    Guid? conversationId = null;
    long totalTokens = 0;
    var missingUsage = false;
    Console.WriteLine("Welcome to Chatbot!");
    Console.WriteLine("Enter a message or type 'exit' to end the conversation.");
    while (true)
    {
        Console.Write("You: ");
        var prompt = Console.ReadLine()?.Trim();
        cancellation.Token.ThrowIfCancellationRequested();
        if (prompt is null || string.Equals(prompt, "exit", StringComparison.OrdinalIgnoreCase))
            return 0;
        if (string.IsNullOrWhiteSpace(prompt)) continue;
        if (prompt.Length > 16000)
        {
            Console.Error.WriteLine("Messages must be at most 16000 characters.");
            continue;
        }

        if (conversationId is null)
        {
            var conversation = await api.CreateConversationAsync(cancellation.Token);
            conversationId = conversation.Id;
        }
        var reply = await api.SendAsync(conversationId.Value, prompt, cancellation.Token);
        Console.WriteLine($"Assistant: {reply.Reply}");
        var usage = reply.Usage;
        totalTokens += usage?.TotalTokens ?? 0;
        missingUsage |= usage?.TotalTokens is null;
        Console.WriteLine($"Tokens: input {usage?.InputTokens?.ToString() ?? "unavailable"}, output {usage?.OutputTokens?.ToString() ?? "unavailable"}, total {usage?.TotalTokens?.ToString() ?? "unavailable"}");
        Console.WriteLine($"Conversation tokens: {totalTokens}{(missingUsage ? " (partial; some usage unavailable)" : "")}");
        Console.WriteLine();
    }
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine(cancellation.IsCancellationRequested ? "Request cancelled." : "The API request timed out.");
    return cancellation.IsCancellationRequested ? 130 : 1;
}
catch (HttpRequestException exception)
{
    Console.Error.WriteLine(exception.StatusCode is { } status
        ? $"The API request failed (HTTP {(int)status}). Check the API server."
        : "Could not reach the API. Start the server and check ChatApi:BaseUrl.");
    return 1;
}
catch (JsonException)
{
    Console.Error.WriteLine("The API returned an invalid response.");
    return 1;
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
}
