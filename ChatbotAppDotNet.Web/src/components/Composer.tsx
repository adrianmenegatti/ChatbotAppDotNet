import { useEffect, useRef } from "react";
import { MAX_MESSAGE_LENGTH } from "../api/types";

export function Composer({
  draft,
  onChange,
  onSend,
  disabled,
  sending,
}: {
  draft: string;
  onChange: (value: string) => void;
  onSend: () => void;
  disabled: boolean;
  sending: boolean;
}) {
  const textarea = useRef<HTMLTextAreaElement>(null);
  const tooLong = draft.trim().length > MAX_MESSAGE_LENGTH;
  useEffect(() => {
    if (!textarea.current) return;
    textarea.current.style.height = "auto";
    textarea.current.style.height = `${Math.min(textarea.current.scrollHeight, 180)}px`;
  }, [draft]);
  useEffect(() => {
    if (!disabled) textarea.current?.focus();
  }, [disabled]);
  return (
    <div className="composer-section">
      <form
        className={`composer ${tooLong ? "invalid" : ""}`}
        onSubmit={(event) => {
          event.preventDefault();
          onSend();
        }}
      >
        <label className="sr-only" htmlFor="message">
          Your message
        </label>
        <textarea
          id="message"
          ref={textarea}
          rows={2}
          placeholder="Ask a question. Explore an idea."
          value={draft}
          onChange={(event) => onChange(event.target.value)}
          disabled={disabled}
          aria-describedby={tooLong ? "length-error" : "composer-help"}
          aria-invalid={tooLong}
          onKeyDown={(event) => {
            if (
              event.key === "Enter" &&
              !event.shiftKey &&
              !event.nativeEvent.isComposing
            ) {
              event.preventDefault();
              onSend();
            }
          }}
        />
        <div className="composer-toolbar">
          <span id="composer-help">
            Enter to send <span className="separator">·</span> Shift + Enter for
            a new line
          </span>
          <button
            type="submit"
            className="send-button"
            disabled={disabled || !draft.trim() || tooLong}
          >
            {sending ? "Sending…" : "Send message"}
          </button>
        </div>
      </form>
      {tooLong && (
        <p id="length-error" role="alert" className="length-error">
          Keep your message under {MAX_MESSAGE_LENGTH.toLocaleString()}{" "}
          characters.
        </p>
      )}
      <p className="composer-footnote">
        A helpful starting point. Always double-check important details.
      </p>
    </div>
  );
}
