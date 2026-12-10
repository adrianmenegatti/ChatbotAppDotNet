// JSON contracts mirror ChatbotAppDotNet.Contracts, not the Application or EF models.
export interface ConversationMessage {
  role: "user" | "assistant";
  content: string;
  images?: ImageAttachment[] | null;
  usage?: TokenUsage | null;
}
export interface Conversation {
  id: string;
  messages: ConversationMessage[];
}
export interface SendMessageResponse {
  reply: string;
  usage?: TokenUsage | null;
}
export const MAX_MESSAGE_LENGTH = 16_000;

export interface ImageAttachment {
  mediaType: string;
  base64Data: string;
}
export const MAX_IMAGES = 4;
export const MAX_IMAGE_BYTES = 5 * 1024 * 1024;
export const IMAGE_TYPES = ["image/png", "image/jpeg", "image/webp"];

export interface TokenUsage {
  inputTokens: number | null;
  outputTokens: number | null;
  totalTokens: number | null;
}
