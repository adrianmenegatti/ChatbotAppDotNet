import { useEffect, useRef, useState } from "react";
import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";
import type { ConversationMessage } from "../api/types";
import { CallTokens } from "./TokenMetrics";
import { Icon } from "./Icon";

function GeneratedImage({
  image,
  index,
}: {
  image: NonNullable<ConversationMessage["images"]>[number];
  index: number;
}) {
  const [downloadUrl, setDownloadUrl] = useState("");
  const dataUrl = `data:${image.mediaType};base64,${image.base64Data}`;
  useEffect(() => {
    if (!URL.createObjectURL) return;
    const bytes = Uint8Array.from(atob(image.base64Data), (char) =>
      char.charCodeAt(0),
    );
    const url = URL.createObjectURL(
      new Blob([bytes], { type: image.mediaType }),
    );
    setDownloadUrl(url);
    return () => URL.revokeObjectURL(url);
  }, [image.base64Data, image.mediaType]);
  return (
    <div className="generated-image">
      <img src={dataUrl} alt={`Generated image ${index + 1}`} />
      <a
        className="text-button"
        href={downloadUrl || dataUrl}
        download={`generated-image-${index + 1}.png`}
      >
        Download image
      </a>
    </div>
  );
}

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
            {message.images.map((image, index) =>
              assistant ? (
                <GeneratedImage key={index} image={image} index={index} />
              ) : (
                <img
                  key={index}
                  src={`data:${image.mediaType};base64,${image.base64Data}`}
                  alt={`Attached image ${index + 1}`}
                />
              ),
            )}
          </div>
        )}
        {assistant && !streaming && <CallTokens usage={message.usage} />}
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
  generatingImage = false,
}: {
  messages: ConversationMessage[];
  pending: ConversationMessage | null;
  partialReply: string;
  generatingImage?: boolean;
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
              {generatingImage
                ? "Generating your image"
                : partialReply
                  ? "Responding"
                  : "Thinking"}
              <span className="thinking-dots">…</span>
            </span>
          </div>
        </>
      )}
      <div ref={end} />
    </section>
  );
}
