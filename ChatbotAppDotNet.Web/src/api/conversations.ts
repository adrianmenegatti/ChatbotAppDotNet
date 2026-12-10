import {
  IMAGE_TYPES,
  type ImageAttachment,
  type Conversation,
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
  400: "This message could not be accepted. Check its text and image attachments and try again.",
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
): Promise<unknown> {
  try {
    const response = await fetch(`/api/conversations${path}`, {
      method,
      signal: AbortSignal.any([
        ...(signal ? [signal] : []),
        AbortSignal.timeout(120_000),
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

export const conversationsApi = {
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
  ): Promise<string> {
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
    return data.reply;
  },
};
