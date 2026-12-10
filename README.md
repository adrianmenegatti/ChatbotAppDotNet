# ChatbotAppDotNet

A .NET 10 conversational chatbot with a controller-based REST API and a CLI client.
The API owns LLM access and SQLite conversation history. The CLI only calls HTTP
endpoints; it has no provider dependencies or credentials.

## Project boundaries

- **Application** defines `IConversationService`, conversation snapshots, and application
  exceptions. Its conversation API has no EF Core or HTTP DTO dependencies.
- **Infrastructure** implements `SqliteConversationService`, EF persistence/migrations,
  conversation locking, and provider adapters. Provider-specific failures are translated
  into application exceptions here.
- **API** controllers depend on `IConversationService`, map application results to
  transport DTOs, and choose HTTP status codes. Startup calls Infrastructure registration
  and initialization helpers; it contains no DbContext or EF operations.
- **Contracts** defines the HTTP request/response DTOs shared with the CLI.

Controller tests use a fake application service and require no database. Persistence
and concurrency tests exercise the Infrastructure implementation with real SQLite.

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

## React web client

`ChatbotAppDotNet.Web` is a React + TypeScript + Vite client in the same repository.
It uses the same REST endpoints as the CLI, without referencing .NET projects or
containing provider credentials. It has its own npm build and is not included in
`dotnet build`.

With Node.js 22.12+ (Node 24 recommended) installed, start the API as above, then
run in a separate terminal:

```sh
cd ChatbotAppDotNet.Web
npm ci
npm run dev
```

Open `http://localhost:5173`. Vite forwards `/api` requests to
`http://localhost:5050`. To use another API address, copy `.env.example` to
`.env.local`, set `CHAT_API_TARGET`, and restart Vite. This setting configures the
server-side development proxy; never put API keys in frontend environment variables.

The UI supports one active conversation, follow-up messages, Markdown responses,
copying responses, and a new-conversation action. Enter sends; Shift+Enter inserts
a newline. Sending is disabled while a request is pending. A failed send preserves
the draft and refreshes server history before another send is allowed.

Only the conversation ID is stored in `sessionStorage`. Refreshing the page reloads
its transcript from the API; closing the tab ends that browser session. An unknown
or deleted conversation offers a fresh start. Starting a new conversation does not
delete the old conversation from SQLite. There is no conversation list yet.

```sh
npm test            # component and HTTP client tests, no running API required
npm run build       # TypeScript checking and production assets in dist/
npm run preview     # preview built assets locally on port 4173, with the API proxy
```

For deployment, serve the contents of `dist/` and route `/api` to the .NET API on
the same origin. Vite's development proxy is not included in production assets.
A separate-origin deployment would require an explicit CORS policy on the API.
The current API's local-development authentication limitations still apply.

Frontend structure:

- `src/api`: transport types and HTTP requests.
- `src/hooks`: conversation lifecycle, refresh recovery, and pending/error state.
- `src/components`: message rendering, composer, and shared icons.
- `src/App.tsx`: page layout and conversation controls.
- `src/styles.css`: responsive layout and visual styling.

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
Conflicting concurrent updates return 409 (reload the conversation before retrying).
Provider failures return 502, and provider timeouts return 504, with Problem Details
responses that omit provider exception details. Client disconnect cancellation is
passed to the LLM. Failed or cancelled turns are not saved.

Example requests are in `ChatbotAppDotNet.Api/ChatbotAppDotNet.Api.http`.
A future web UI can create an ID, send messages to it, and reload the transcript
with GET. The contracts project contains transport DTOs only, with no LLM types.
For a browser UI on another origin, configure an explicit CORS policy or use a
same-origin reverse proxy when adding that client.

## SQLite storage and migrations

Conversations and messages are stored with EF Core in
`ChatbotAppDotNet.Api/App_Data/chatbot.db`. The API creates the directory and applies
committed migrations on startup by default. Relative database paths are resolved
against the API content root, so running from the repository root or API directory
uses the same file. Database files and SQLite journals are ignored by Git.

Configure `ConnectionStrings:ChatDatabase` or the `ConnectionStrings__ChatDatabase`
environment variable to use another database file. For deployment, use an absolute
path on persistent storage. The database contains conversation text, not API keys.

`Conversations` stores the ID, UTC creation/update times, and a concurrency version.
`Messages` stores role, content, timestamp, and a unique sequence within the
conversation. The server loads history for every request; `ChatService` itself is
stateless. Both sides of a completed turn and the conversation metadata are saved
in one transaction. Failures or cancellation before saving leave history unchanged.
Deletion cascades to the conversation's messages. System instructions are supplied
by the application rather than persisted as user-visible messages.

The initial migration and EF model snapshot are under
`ChatbotAppDotNet.Infrastructure/Persistence/Migrations`. Tests apply those actual
migrations to temporary SQLite files, including reopening files to check persistence.
No EF InMemory provider or `EnsureCreated` is used.

For explicit migration management, use a .NET 10 `dotnet-ef` tool (matching the EF
Core package version, currently 10.0.4, is recommended). From the repository root:

```sh
# Install once if the tool is not already available:
dotnet tool install --global dotnet-ef --version 10.0.4

# Apply committed migrations without starting the API or configuring LLM credentials:
dotnet ef database update --project ChatbotAppDotNet.Infrastructure

# After changing the EF model, generate and review a new migration:
dotnet ef migrations add DescribeSchemaChange --project ChatbotAppDotNet.Infrastructure --output-dir Persistence/Migrations
```

The design-time factory defaults to the same API `App_Data/chatbot.db` path and
honors `ConnectionStrings__ChatDatabase`. If you change the connection string only
in API JSON settings, pass that target explicitly to `database update` using
`--connection "Data Source=/absolute/path/chatbot.db"`. Back up existing databases
before schema changes. To manage migrations separately during deployment, set
`Database__ApplyMigrationsOnStartup=false` and apply them before starting the API.

## Current scope

Conversations now survive API restarts. Requests within one conversation are
serialized within the server process, with idle locks removed afterwards. A
concurrency version also rejects stale writes from another process instead of
silently appending an answer generated against outdated history. No database
transaction is held while waiting for an LLM response.

The intended deployment remains a single API instance with SQLite on local disk.
There is no automatic expiry, history trimming, streaming, or model selection yet.
Long histories consume more tokens and can reach the model's context limit. The
CLI starts a new conversation each run; API clients can resume an existing ID.
Old conversations from the previous in-memory implementation cannot be recovered
after that server stops.

This is a local-development API with no authentication or conversation ownership
checks. Before deploying a shared service, add authentication/authorization,
storage retention, request limits, and HTTPS. A conversation ID is not a substitute
for access control.

## Build and tests

```sh
dotnet build ChatbotAppDotNet.sln
dotnet test ChatbotAppDotNet.sln
```

Tests use fake chat clients, HTTP handlers, and temporary SQLite databases, so no provider API key or live
LLM calls are needed. They cover history, cancellation, failures, configuration,
conversation isolation and ordering, controller results, request validation, and
the CLI's HTTP client. Persistence tests cover restart recovery, atomic rollback,
cascade deletion, cancellation, and concurrent updates.

### Image attachments

Use **Add images** in the React composer to select up to four PNG, JPEG or WebP images
(maximum 5 MiB each). Previews can be removed before sending. Text is optional when
images are attached. A failed send preserves both text and images for retry.

The API accepts an optional `images` array alongside `message`:

```json
{
  "message": "What is in this picture?",
  "images": [{ "mediaType": "image/png", "base64Data": "<raw base64, without a data URL prefix>" }]
}
```

The API validates the count, decoded size, base64 encoding, MIME type and file signature;
it limits the HTTP request body to 29,000,000 bytes. Configure any production reverse
proxy to allow that body size too. Existing text-only API and CLI requests still work.
The configured model/deployment must support image input. The provider receives
multimodal image content, not base64 embedded in the text prompt.

`AddMessageImages` adds a nullable `ImagesJson` column to SQLite messages. The existing
startup migration behavior applies it automatically (or run the existing EF database
update command if automatic migration is disabled). Attachments are returned with
conversation history and sent again to the model on follow-up turns. They are stored
as base64 JSON for this small local app; long image-heavy conversations increase database,
network and model context usage. Deleting a conversation also deletes its attachments.
Only the conversation ID goes in browser session storage; unsent attachments stay in memory.

### Streamed responses

The React client uses `POST /api/conversations/{id}/messages/stream` with the same
JSON body (including optional images) as the ordinary message endpoint. The CLI
continues using the existing non-streaming endpoint.

The streaming endpoint returns `text/event-stream`:

```text
event: delta
data: {"text":"Hello"}

event: done
data: {"reply":"Hello"}

```

Each `delta` is incremental text. `done` contains the complete reply and is emitted
only after the user message, attachments and assistant reply have been saved together.
Do not treat a closed connection as success without `done`. Errors before the first
event use ordinary HTTP status codes. Known errors after streaming starts use an
`error` event with a `status` field (409, 502 or 504). Unexpected failures can close
the connection without a completion event.

The UI renders partial Markdown while generation is in progress. Failed/interrupted
streams discard the provisional response, retain the draft and images, and reload
history before retrying. It never automatically resends a message. The conversation
lock covers generation and persistence; provider failure or cancellation saves no
partial turn. A disconnect after commit can still leave a completed turn in history,
which is why the client reconciles before retrying. Browser requests retain the existing
120-second limit. Navigating away cancels the request.

When deploying behind a reverse proxy, disable response buffering for this endpoint
and allow sufficient streaming timeouts. The API flushes each event and sets
`Cache-Control: no-cache, no-transform` and `X-Accel-Buffering: no`.

### Model selection

The React header offers a **Model** selector for the next message. The API discovers
available IDs from the configured provider's `/models` endpoint (relative to
`Llm:Endpoint`), using `Llm:ApiKey` on the server. `GET /api/models` returns only
`{ "defaultModel": "...", "models": ["..."] }`; credentials never reach the browser.
The provider list is cached for one minute. Failed/empty discovery results show a
retry action rather than an invented list.

`Llm:Model` remains the default. If it is absent from the provider list, the selector
starts with the first available ID. Both message endpoints accept an optional `model`
field, and explicitly selected IDs are checked against the provider list. Omitting
`model` preserves the existing CLI behavior and uses `Llm:Model` without discovery.

The tab remembers its choice in session storage. Switching models keeps the existing
conversation history and images; the choice is disabled while a reply is streaming.
The choice applies per request and does not change server configuration. The provider
list does not reliably advertise chat/image capabilities: choose a model that supports
the inputs you send. Provider rejection leaves your draft available for retry.

### Image generation

Choose **Create image**, select an image model, and describe a new image. The API
uses the SDK `ImageClient`, created by `LlmClientFactory` with the same provider
endpoint and credentials as the chat client, to call `/images/generations`.
The SDK-specific `IImageClientFactory` stays in Infrastructure; Application still
depends only on `IImageGenerationService`. The pinned SDK marks the explicit PNG
output-format option experimental, so that single option has a local diagnostic suppression.
The provider's discovered `gpt-image-*` models appear in this mode; `/api/models`
now includes an `imageModels` array. This adapter currently supports the GPT Image
PNG generation contract. Other image model families/custom aliases need an adapter
or capability mapping before they can be used here.

`POST /api/conversations/{id}/images` accepts:

```json
{ "prompt": "An orange sailboat on a blue lake", "model": "gpt-image-2" }
```

It returns an assistant `ConversationMessage` with base64 PNG data in `images`.
The prompt and completed image are saved atomically with the conversation using the
existing `ImagesJson` column; no migration is needed. A model must both support this
adapter and appear in the live provider list. Images are 1024 × 1024; one is generated
per request. The provider timeout is four minutes and the browser allows five minutes.
Failed/cancelled generation saves no partial turn and preserves the draft. There is
no automatic generation retry, including after a lost response: history is reconciled
first to avoid silently generating and charging for another image.

The UI displays generation progress, then an image and a PNG download link. Generated
images survive refresh and are available as image context when you switch back to Chat
and ask follow-up questions. Image generation uses the current prompt only; image editing
and conversational image revisions are not implemented. Remove pending attachments or
switch to Chat before submitting a generation request. Image responses are bounded to
20 MiB decoded PNG data and stored inline in SQLite for this small local application.

Provider request format: [OpenAI image generation API](https://developers.openai.com/api/reference/resources/images/methods/generate).

### Token metrics

Completed chat and image-generation responses include provider-reported input,
output, and total tokens. The React UI shows usage below each assistant response and
a running conversation total above the composer. The CLI prints per-call usage and
its conversation total after each reply.

`usage` is included in ordinary send responses and streaming `done` events:

```json
{
  "reply": "Hello",
  "usage": { "inputTokens": 100, "outputTokens": 20, "totalTokens": 120 }
}
```

Generated-image messages and messages returned with history have the same optional
`usage` property. `GET /api/conversations/{id}` also returns conversation `usage`
with summed `inputTokens`, `outputTokens`, `totalTokens`, and `callsWithMissingUsage`.
The totals are derived from saved assistant messages rather than an incrementing
counter, so restoring history or retrying a failed request cannot count a saved
response twice. Image-generation usage includes image tokens reported by the provider.
Cached/reasoning tokens are already part of the provider's input/output counts and
are not added again. Input counts include history sent again on follow-up calls.

The `AddTokenUsage` migration adds three nullable columns to messages; the existing
startup migration behavior applies it. Old messages remain readable with unknown
usage. Missing provider usage is shown as unavailable, not zero. Partial totals sum
only known counts and identify calls with missing usage. If both input and output
are known but total is omitted, total is their sum. Counts are captured after the
stream fully finishes, including a final usage-only event, and saved atomically with
the reply. Genuine zero counts remain zero.

These are metrics for successfully saved calls, not a billing ledger or token-budget
estimate. Failed/cancelled calls can consume tokens without returning usable usage;
that consumption is not included. No token count is estimated from text length.
