import {
  IMAGE_TYPES,
  type ImageAttachment,
  type Conversation,
  type ConversationMessage,
  type TokenUsage,
  type SendMessageResponse,
} from "./types";

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
  ) {
    super(message);
    this.name = "ApiError";
  }
}

const errors: Record<number, string> = {
  400: "This message could not be accepted. Check the selected model, text and image attachments and try again.",
  413: "These attachments are too large. Remove an image and try again.",
  404: "This conversation is no longer available. Start a new one to continue.",
  409: "The conversation changed while you were sending. Review the refreshed history before trying again.",
  502: "The assistant could not respond. Please try again in a moment.",
  504: "The assistant took too long to respond. Check the conversation before sending again.",
};

async function request(
  path: string,
  method: string,
  signal?: AbortSignal,
  body?: unknown,
  timeout = 120_000,
): Promise<unknown> {
  try {
    const response = await fetch(`/api/conversations${path}`, {
      method,
      signal: AbortSignal.any([
        ...(signal ? [signal] : []),
        AbortSignal.timeout(timeout),
      ]),
      headers:
        body === undefined ? undefined : { "Content-Type": "application/json" },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    if (!response.ok)
      throw new ApiError(
        response.status,
        errors[response.status] || "Something went wrong. Please try again.",
      );
    return await response.json();
  } catch (error) {
    if (signal?.aborted) throw error;
    if (error instanceof ApiError) throw error;
    if (error instanceof DOMException && error.name === "TimeoutError")
      throw new ApiError(
        0,
        "The request took too long. Check the conversation before sending again.",
      );
    throw new ApiError(
      0,
      "We could not reach the conversation service. Check your connection and try again.",
    );
  }
}

function validUsage(value: unknown): value is TokenUsage | null | undefined {
  if (value == null) return true;
  if (typeof value !== "object") return false;
  const usage = value as TokenUsage;
  return [usage.inputTokens, usage.outputTokens, usage.totalTokens].every(
    (count) =>
      count === null ||
      (typeof count === "number" && Number.isSafeInteger(count) && count >= 0),
  );
}
function completedReply(value: unknown): SendMessageResponse {
  const data = value as SendMessageResponse | null;
  if (!data || typeof data.reply !== "string" || !validUsage(data.usage))
    throw new ApiError(
      0,
      "The conversation service returned an unexpected response.",
    );
  return { reply: data.reply, usage: data.usage ?? null };
}

function conversation(value: unknown): Conversation {
  const candidate = value as Conversation | null;
  if (
    !candidate ||
    typeof candidate.id !== "string" ||
    !Array.isArray(candidate.messages) ||
    !candidate.messages.every(
      (message) =>
        message &&
        ["user", "assistant"].includes(message.role) &&
        typeof message.content === "string" &&
        validUsage(message.usage) &&
        (message.images == null ||
          (Array.isArray(message.images) &&
            message.images.every(
              (image) =>
                image &&
                IMAGE_TYPES.includes(image.mediaType) &&
                typeof image.base64Data === "string",
            ))),
    )
  )
    throw new ApiError(
      0,
      "The conversation service returned an unexpected response.",
    );
  return candidate;
}

// POST + fetch allows the same JSON/image request as ordinary sends. EventSource only supports GET.
async function streamReply(
  id: string,
  message: string,
  signal: AbortSignal | undefined,
  images: ImageAttachment[] | undefined,
  onDelta: (text: string) => void,
  model?: string,
): Promise<SendMessageResponse> {
  const streamSignal = AbortSignal.any([
    ...(signal ? [signal] : []),
    AbortSignal.timeout(120_000),
  ]);
  try {
    const response = await fetch(
      `/api/conversations/${encodeURIComponent(id)}/messages/stream`,
      {
        method: "POST",
        signal: streamSignal,
        headers: {
          "Content-Type": "application/json",
          Accept: "text/event-stream",
        },
        body: JSON.stringify({
          message,
          ...(model ? { model } : {}),
          ...(images?.length ? { images } : {}),
        }),
      },
    );
    if (!response.ok)
      throw new ApiError(
        response.status,
        errors[response.status] || "The response could not be completed.",
      );
    if (
      !response.headers.get("Content-Type")?.includes("text/event-stream") ||
      !response.body
    )
      throw new ApiError(
        0,
        "The conversation service returned an unexpected response.",
      );
    const reader = response.body.getReader();
    const decoder = new TextDecoder();
    let buffer = "";
    try {
      while (true) {
        const { value, done } = await reader.read();
        streamSignal.throwIfAborted();
        buffer += decoder.decode(value, { stream: !done });
        let boundary: RegExpExecArray | null;
        while ((boundary = /\r?\n\r?\n/.exec(buffer))) {
          const frame = buffer.slice(0, boundary.index);
          buffer = buffer.slice(boundary.index + boundary[0].length);
          let event = "message";
          const data: string[] = [];
          for (const line of frame.split(/\r?\n/)) {
            if (line.startsWith("event:")) event = line.slice(6).trim();
            if (line.startsWith("data:"))
              data.push(line.slice(5).replace(/^ /, ""));
          }
          if (data.length === 0) continue; // Includes SSE comments/heartbeats.
          const payload = JSON.parse(data.join("\n"));
          if (event === "delta" && typeof payload?.text === "string")
            onDelta(payload.text);
          else if (event === "done" && typeof payload?.reply === "string")
            return completedReply(payload);
          else if (event === "error" && typeof payload?.status === "number")
            throw new ApiError(
              payload.status,
              errors[payload.status] || "The response could not be completed.",
            );
          else
            throw new ApiError(
              0,
              "The conversation service returned an unexpected stream event.",
            );
        }
        if (done)
          throw new ApiError(
            0,
            "The response was interrupted before completion.",
          );
      }
    } finally {
      await reader.cancel().catch(() => {});
      reader.releaseLock();
    }
  } catch (error) {
    if (signal?.aborted || error instanceof ApiError) throw error;
    if (streamSignal.aborted) throw new ApiError(504, errors[504]);
    throw new ApiError(
      0,
      "The response was interrupted. Check your connection and try again.",
    );
  }
}

export const conversationsApi = {
  stream: streamReply,
  async generateImage(
    id: string,
    prompt: string,
    model: string,
    signal?: AbortSignal,
  ): Promise<ConversationMessage> {
    const result = await request(
      `/${encodeURIComponent(id)}/images`,
      "POST",
      signal,
      { prompt, model },
      300_000,
    );
    const validated = conversation({ id, messages: [result] }).messages[0];
    if (validated.role !== "assistant" || !validated.images?.length)
      throw new ApiError(
        0,
        "The service returned an unexpected image response.",
      );
    return validated;
  },
  async models(signal?: AbortSignal): Promise<{
    defaultModel: string;
    models: string[];
    imageModels?: string[];
  }> {
    try {
      const response = await fetch("/api/models", {
        signal: AbortSignal.any([
          ...(signal ? [signal] : []),
          AbortSignal.timeout(15_000),
        ]),
      });
      if (!response.ok) throw new Error();
      const data = await response.json();
      if (
        typeof data?.defaultModel !== "string" ||
        !Array.isArray(data.models) ||
        !data.models.every(
          (model: unknown) => typeof model === "string" && model.length > 0,
        ) ||
        !data.models.includes(data.defaultModel)
      )
        throw new Error();
      if (
        data.imageModels !== undefined &&
        (!Array.isArray(data.imageModels) ||
          !data.imageModels.every(
            (model: unknown) =>
              typeof model === "string" && data.models.includes(model),
          ))
      )
        throw new Error();
      return data;
    } catch (error) {
      if (signal?.aborted) throw error;
      throw new ApiError(0, "Could not load available models. Please retry.");
    }
  },
  async create(signal?: AbortSignal): Promise<Conversation> {
    return conversation(await request("", "POST", signal));
  },
  async get(id: string, signal?: AbortSignal): Promise<Conversation> {
    return conversation(
      await request(`/${encodeURIComponent(id)}`, "GET", signal),
    );
  },
  async send(
    id: string,
    message: string,
    signal?: AbortSignal,
    images?: ImageAttachment[],
  ): Promise<SendMessageResponse> {
    const data = (await request(
      `/${encodeURIComponent(id)}/messages`,
      "POST",
      signal,
      { message, ...(images?.length ? { images } : {}) },
    )) as SendMessageResponse | null;
    if (!data || typeof data.reply !== "string")
      throw new ApiError(
        0,
        "The conversation service returned an unexpected response.",
      );
    return completedReply(data);
  },
};
