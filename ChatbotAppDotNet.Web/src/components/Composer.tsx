import { useEffect, useRef, useState } from "react";
import {
  MAX_MESSAGE_LENGTH,
  MAX_IMAGES,
  MAX_IMAGE_BYTES,
  IMAGE_TYPES,
  type ImageAttachment,
} from "../api/types";

export function Composer({
  imageMode = false,
  images,
  onImagesChange,
  draft,
  onChange,
  onSend,
  disabled,
  sending,
}: {
  imageMode?: boolean;
  images: ImageAttachment[];
  onImagesChange: (images: ImageAttachment[]) => void;
  draft: string;
  onChange: (value: string) => void;
  onSend: () => void;
  disabled: boolean;
  sending: boolean;
}) {
  const [reading, setReading] = useState(false);
  const [imageError, setImageError] = useState<string | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  async function attach(files: File[]) {
    setImageError(null);
    if (files.length + images.length > MAX_IMAGES) {
      setImageError("Attach at most four images.");
      return;
    }
    if (
      files.some(
        (file) =>
          !IMAGE_TYPES.includes(file.type) ||
          file.size === 0 ||
          file.size > MAX_IMAGE_BYTES,
      )
    ) {
      setImageError("Choose PNG, JPEG or WebP images, up to 5 MB each.");
      return;
    }
    setReading(true);
    try {
      const added = await Promise.all(
        files.map(
          (file) =>
            new Promise<ImageAttachment>((resolve, reject) => {
              const reader = new FileReader();
              reader.onerror = () =>
                reject(new Error("Could not read the image."));
              reader.onabort = () =>
                reject(new Error("Image reading was cancelled."));
              reader.onload = () =>
                resolve({
                  mediaType: file.type,
                  base64Data: String(reader.result).split(",")[1],
                });
              reader.readAsDataURL(file);
            }),
        ),
      );
      onImagesChange([...images, ...added]);
    } catch {
      setImageError("Could not read the images. Please select them again.");
    } finally {
      setReading(false);
    }
  }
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
          if (!reading) onSend();
        }}
      >
        {!!images.length && (
          <div className="image-previews">
            {images.map((image, index) => (
              <div className="image-preview" key={index}>
                <img
                  src={`data:${image.mediaType};base64,${image.base64Data}`}
                  alt={`Selected image ${index + 1}`}
                />
                <button
                  type="button"
                  disabled={disabled || reading}
                  aria-label={`Remove image ${index + 1}`}
                  onClick={() => {
                    onImagesChange(images.filter((_, i) => i !== index));
                    setImageError(null);
                  }}
                >
                  ×
                </button>
              </div>
            ))}
          </div>
        )}
        {!imageMode && (
          <div className="attachment-controls">
            <input
              ref={fileInput}
              className="sr-only"
              type="file"
              multiple
              accept={IMAGE_TYPES.join(",")}
              aria-label="Attach images"
              disabled={disabled || reading || images.length >= MAX_IMAGES}
              onChange={(event) => {
                const files = Array.from(event.target.files ?? []);
                event.target.value = "";
                void attach(files);
              }}
            />
            <button
              type="button"
              className="text-button"
              disabled={disabled || reading || images.length >= MAX_IMAGES}
              onClick={() => fileInput.current?.click()}
            >
              {reading ? "Reading images…" : "+ Add images"}
            </button>
            <span>PNG, JPEG, WebP · Up to 4 × 5 MB</span>
          </div>
        )}
        {imageMode && (
          <p className="generation-help">
            Describe a new image. One 1024 × 1024 PNG will be generated; this
            can take a few minutes.
          </p>
        )}
        {imageMode && images.length > 0 && (
          <p role="alert" className="length-error">
            Remove attachments or switch to Chat. Image editing is not supported
            yet.
          </p>
        )}
        {imageError && (
          <p role="alert" className="length-error">
            {imageError}
          </p>
        )}
        <label className="sr-only" htmlFor="message">
          Your message
        </label>
        <textarea
          id="message"
          ref={textarea}
          rows={2}
          placeholder={
            imageMode
              ? "Describe the image you want to create…"
              : "Ask a question. Explore an idea."
          }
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
              if (!reading) onSend();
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
            disabled={
              disabled ||
              reading ||
              (imageMode && (!draft.trim() || images.length > 0)) ||
              (!draft.trim() && !images.length) ||
              tooLong
            }
          >
            {imageMode
              ? sending
                ? "Generating…"
                : "Generate image"
              : sending
                ? "Sending…"
                : "Send message"}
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
