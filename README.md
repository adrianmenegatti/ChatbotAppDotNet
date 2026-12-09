# ChatbotAppDotNet

A .NET 10 conversational chatbot with a controller-based REST API and a CLI client.
The API owns LLM access and in-memory conversation history. The CLI only calls HTTP
endpoints; it has no provider dependencies or credentials.

## Local setup

1. Install the .NET 10 SDK.
2. Copy `ChatbotAppDotNet.Api/appsettings.Development.example.json` to
   `ChatbotAppDotNet.Api/appsettings.Development.json` and configure the provider's
   API key, endpoint, and model. This local file is ignored by Git and excluded from
   publish output. Existing local CLI LLM settings were migrated to this file.
3. Start the server in one terminal:

   ```sh
   dotnet run --project ChatbotAppDotNet.Api --launch-profile ChatbotAppDotNet.Api
   ```

4. Start the CLI in another terminal:

   ```sh
   dotnet run --project ChatbotAppDotNet.Cli --launch-profile ChatbotAppDotNet.Cli
   ```

The API listens at `http://localhost:5050`. Set `ChatApi:BaseUrl` in the CLI's
`appsettings.json` (or `ChatApi__BaseUrl` in the environment) to change its address.
For the API, environment variables `Llm__ApiKey`, `Llm__Endpoint`, and `Llm__Model`
override JSON configuration. Never commit real credentials to shared settings.
The API validates its provider configuration at startup.

The CLI creates a conversation on the first nonempty message and reuses its ID for
follow-ups. Blank lines are ignored; `exit` (case-insensitive) or EOF exits. Errors
return code 1, and user cancellation returns 130. Exiting the CLI does not delete
the conversation on the API. The CLI HTTP timeout is two minutes.

## REST endpoints

All paths are relative to the API base URL. Requests and responses use JSON.

| Method | Path | Success | Purpose |
| --- | --- | --- | --- |
| POST | `/api/conversations` | 201 + Location header | Create an empty conversation |
| GET | `/api/conversations/{id}` | 200 | Get its user/assistant transcript |
| POST | `/api/conversations/{id}/messages` | 200 | Send a message using existing history |
| DELETE | `/api/conversations/{id}` | 204 | Delete the conversation and history |

Create returns `{"id":"<guid>","messages":[]}`. GET returns the same shape with
messages such as `{"role":"user","content":"Hello"}` and
`{"role":"assistant","content":"Hi!"}`. Internal system instructions are not
included in the public transcript.

Send a message with `{"message":"Hello"}`; the response is `{"reply":"Hi!"}`.
The server trims messages, rejects blank messages, and limits them to 16,000
characters. Invalid bodies produce HTTP 400; unknown/deleted IDs produce 404.
Provider failures return 502, and provider timeouts return 504, with Problem Details
responses that omit provider exception details. Client disconnect cancellation is
passed to the LLM. Failed or cancelled turns are not saved.

Example requests are in `ChatbotAppDotNet.Api/ChatbotAppDotNet.Api.http`.
A future web UI can create an ID, send messages to it, and reload the transcript
with GET. The contracts project contains transport DTOs only, with no LLM types.
For a browser UI on another origin, configure an explicit CORS policy or use a
same-origin reverse proxy when adding that client.

## Current scope

Conversations are isolated and kept in memory on a single API instance. Requests
within one conversation are serialized to preserve ordering; separate conversations
can proceed independently. API restarts clear all history. There is no automatic
expiry, database persistence, history trimming, streaming, or model selection yet.
Long histories consume more tokens and can reach the model's context limit.

This is a local-development API with no authentication or conversation ownership
checks. Before deploying a shared service, add authentication/authorization,
storage retention, request limits, and HTTPS. A conversation ID is not a substitute
for access control.

## Build and tests

```sh
dotnet build ChatbotAppDotNet.sln
dotnet test ChatbotAppDotNet.sln
```

Unit tests use fake chat clients and HTTP handlers, so no provider API key or live
LLM calls are needed. They cover history, cancellation, failures, configuration,
conversation isolation and ordering, controller results, request validation, and
the CLI's HTTP client.
