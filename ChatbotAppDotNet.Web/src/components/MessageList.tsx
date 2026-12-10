import { useEffect, useRef, useState } from "react";
import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";
import type { ConversationMessage } from "../api/types";
import { Icon } from "./Icon";

function Message({
  message,
  streaming = false,
}: {
  message: ConversationMessage;
  streaming?: boolean;
}) {
  const [copied, setCopied] = useState(false);
  const [copyError, setCopyError] = useState(false);
  async function copy() {
    try {
      await navigator.clipboard.writeText(message.content);
      setCopied(true);
      setCopyError(false);
    } catch {
      setCopyError(true);
    }
  }
  const assistant = message.role === "assistant";
  return (
    <article
      className={`message ${message.role}`}
      aria-label={assistant ? "Assistant message" : "Your message"}
    >
      <div className={`avatar ${assistant ? "assistant-avatar" : ""}`}>
        {assistant ? <Icon name="spark" size={17} /> : "Y"}
      </div>
      <div className="message-body">
        <div className="message-author">
          {assistant ? "Chatbot" : "You"}
          {assistant && <span className="author-tag">ASSISTANT</span>}
        </div>
        {assistant ? (
          <div className="markdown">
            <Markdown
              remarkPlugins={[remarkGfm]}
              components={{
                a: (props) => (
                  <a {...props} target="_blank" rel="noopener noreferrer" />
                ),
              }}
            >
              {message.content}
            </Markdown>
          </div>
        ) : (
          <p className="user-text">{message.content}</p>
        )}
        {!!message.images?.length && (
          <div className="image-previews">
            {message.images.map((image, index) => (
              <img
                key={index}
                src={`data:${image.mediaType};base64,${image.base64Data}`}
                alt={`Attached image ${index + 1}`}
              />
            ))}
          </div>
        )}
        {assistant && !streaming && (
          <button
            className="copy-button"
            onClick={copy}
            aria-label="Copy assistant response"
          >
            <Icon name="copy" size={14} />
            {copyError
              ? "Copy unavailable"
              : copied
                ? "Copied"
                : "Copy response"}
          </button>
        )}
      </div>
    </article>
  );
}

export function MessageList({
  messages,
  pending,
  partialReply,
}: {
  messages: ConversationMessage[];
  pending: ConversationMessage | null;
  partialReply: string;
}) {
  const end = useRef<HTMLDivElement>(null);
  useEffect(() => {
    end.current?.scrollIntoView?.({ behavior: "smooth", block: "end" });
  }, [messages, pending, partialReply]);
  return (
    <section
      className="messages"
      aria-label="Conversation messages"
      aria-live="polite"
      aria-relevant="additions"
    >
      {messages.map((message, index) => (
        <Message key={index} message={message} />
      ))}
      {pending && (
        <>
          <Message message={pending} />
          {partialReply && (
            <Message
              message={{ role: "assistant", content: partialReply }}
              streaming
            />
          )}
          <div className="thinking" role="status">
            <span className="avatar assistant-avatar">
              <Icon name="spark" size={17} />
            </span>
            <span>
              {partialReply ? "Responding" : "Thinking"}
              <span className="thinking-dots">…</span>
            </span>
          </div>
        </>
      )}
      <div ref={end} />
    </section>
  );
}
