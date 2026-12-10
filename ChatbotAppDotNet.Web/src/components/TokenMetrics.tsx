import type { ConversationMessage, TokenUsage } from "../api/types";
const count = (value: number | null | undefined) =>
  value == null ? "unavailable" : value.toLocaleString();

export function CallTokens({ usage }: { usage?: TokenUsage | null }) {
  return (
    <p className="token-metrics" aria-label="Response token usage">
      {usage
        ? `Tokens: ${count(usage.totalTokens)} total · ${count(usage.inputTokens)} input · ${count(usage.outputTokens)} output`
        : "Token usage unavailable"}
    </p>
  );
}

export function ConversationTokens({
  messages,
}: {
  messages: ConversationMessage[];
}) {
  const calls = messages.filter((message) => message.role === "assistant");
  const sum = (field: keyof TokenUsage) =>
    calls.reduce((total, message) => total + (message.usage?.[field] ?? 0), 0);
  const known = (field: keyof TokenUsage) =>
    !calls.length || calls.some((message) => message.usage?.[field] != null);
  const missing = calls.filter(
    (message) =>
      !message.usage ||
      Object.values(message.usage).some((value) => value == null),
  ).length;
  return (
    <div
      className="conversation-tokens"
      aria-label="Conversation token usage"
      title="Sum of provider-reported usage for saved calls, including history sent again on follow-ups. Failed or cancelled calls may incur usage that is not reported here."
    >
      <strong>
        Conversation tokens:{" "}
        {known("totalTokens") ? count(sum("totalTokens")) : "unavailable"}
      </strong>
      <span>
        {known("inputTokens") ? count(sum("inputTokens")) : "unavailable"} input
        · {known("outputTokens") ? count(sum("outputTokens")) : "unavailable"}{" "}
        output
      </span>
      {missing > 0 && (
        <span>
          Partial total · usage missing for {missing}{" "}
          {missing === 1 ? "call" : "calls"}
        </span>
      )}
    </div>
  );
}
