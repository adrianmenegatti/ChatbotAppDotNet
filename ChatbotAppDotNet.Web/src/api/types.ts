// JSON contracts mirror ChatbotAppDotNet.Contracts, not the Application or EF models.
export interface ConversationMessage {
  role: "user" | "assistant";
  content: string;
}
export interface Conversation {
  id: string;
  messages: ConversationMessage[];
}
export interface SendMessageResponse {
  reply: string;
}
export const MAX_MESSAGE_LENGTH = 16_000;
