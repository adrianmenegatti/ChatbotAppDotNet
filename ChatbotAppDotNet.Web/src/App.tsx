import { useConversation } from "./hooks/useConversation";
import { ConversationTokens } from "./components/TokenMetrics";
import { Composer } from "./components/Composer";
import { MessageList } from "./components/MessageList";
import { Icon } from "./components/Icon";

const suggestions = [
  {
    icon: "book",
    title: "Make it clearer",
    text: "Understand something new",
    prompt:
      "Explain a complex topic in simple terms. How does machine learning work?",
  },
  {
    icon: "bulb",
    title: "Explore an idea",
    text: "Find a fresh perspective",
    prompt:
      "Help me brainstorm a small creative project I can finish this weekend.",
  },
  {
    icon: "layers",
    title: "Work through a problem",
    text: "Take it one step at a time",
    prompt:
      "Help me break a challenging task into manageable steps. Ask me what I am working on.",
  },
] as const;

const imageSuggestions = [
  {
    icon: "book",
    title: "Imagine a landscape",
    text: "Set the scene",
    prompt:
      "A quiet mountain lake at sunrise, soft pastel colors, watercolor illustration.",
  },
  {
    icon: "bulb",
    title: "Design an icon",
    text: "Keep it simple",
    prompt:
      "A minimal purple rocket icon on a pale lavender background, clean geometric shapes, no text.",
  },
  {
    icon: "layers",
    title: "Illustrate an idea",
    text: "Make it visual",
    prompt:
      "A playful illustration of a tiny robot tending a rooftop garden, warm colors, no text.",
  },
] as const;

export default function App() {
  const chat = useConversation();
  const sending = chat.phase === "sending";
  const ready = chat.phase === "ready";
  const userMessageCount = chat.messages.filter(
    (message) => message.role === "user",
  ).length;
  const title =
    chat.messages.find((message) => message.role === "user")?.content ||
    "A fresh start";
  const hasMessages = chat.messages.length > 0 || chat.pending !== null;
  return (
    <div className="app-shell">
      <aside className="sidebar">
        <a className="brand" href="/" aria-label="Chatbot home">
          <span className="brand-mark">
            <Icon name="spark" size={23} />
          </span>
          <span>
            chatbot<span className="brand-period">.</span>
          </span>
        </a>
        <button
          className="new-button"
          onClick={chat.newConversation}
          disabled={sending}
        >
          <Icon name="plus" size={18} />
          New conversation
        </button>
        <div className="sidebar-conversations">
          <p className="section-label">YOUR SPACE</p>
          <div className="conversation-card" aria-current="page">
            <Icon name="chat" size={18} />
            <div>
              <strong>{title}</strong>
              <span>
                {chat.messages.length
                  ? `${userMessageCount} ${userMessageCount === 1 ? "message" : "messages"} from you`
                  : "Current conversation"}
              </span>
            </div>
          </div>
        </div>
        <div className="sidebar-note">
          <span className="note-icon">
            <Icon name="chat" size={20} />
          </span>
          <h2>Keep the thought going.</h2>
          <p>
            This tab remembers your conversation, so you can pick up where you
            left off.
          </p>
        </div>
        <footer className="sidebar-footer">
          <div className="small-avatar">Y</div>
          <div>
            <strong>Your workspace</strong>
            <span>A little room to think</span>
          </div>
        </footer>
      </aside>
      <main className="main-panel">
        <header className="topbar">
          <div>
            <span className="breadcrumb">Workspace</span>
            <span className="breadcrumb-divider">/</span>
            <span>Conversation</span>
          </div>
          <label className="model-selector">
            <span>Model</span>
            <select
              aria-label="Model"
              value={chat.model}
              disabled={!ready || !chat.models.length}
              onChange={(event) => chat.selectModel(event.target.value)}
            >
              {!chat.models.length && <option value="">Loading models…</option>}
              {chat.models.map((model) => (
                <option key={model} value={model}>
                  {model}
                </option>
              ))}
            </select>
          </label>
        </header>
        <div
          className={`conversation-area ${hasMessages ? "has-messages" : ""}`}
        >
          {!hasMessages && (
            <section className="welcome" aria-labelledby="welcome-title">
              <div className="welcome-mark">
                <Icon name="spark" size={38} />
              </div>
              <p className="eyebrow">A SPACE FOR YOUR NEXT THOUGHT</p>
              <h1 id="welcome-title">
                {chat.imageMode
                  ? "What would you like to create?"
                  : "What’s on your mind?"}
              </h1>
              <p className="welcome-description">
                Find a little clarity, follow your curiosity,
                <br className="desktop-break" /> or turn a rough idea into a
                next step.
              </p>
              <div className="suggestions">
                {(chat.imageMode ? imageSuggestions : suggestions).map(
                  (suggestion) => (
                    <button
                      key={suggestion.title}
                      className="suggestion"
                      disabled={!ready}
                      onClick={() => chat.setDraft(suggestion.prompt)}
                    >
                      <Icon name={suggestion.icon} size={22} />
                      <strong>{suggestion.title}</strong>
                      <span>{suggestion.text}</span>
                    </button>
                  ),
                )}
              </div>
            </section>
          )}
          {hasMessages && (
            <MessageList
              messages={chat.messages}
              pending={chat.pending}
              partialReply={chat.partialReply}
              generatingImage={chat.imageMode}
            />
          )}
          <div className="bottom-area">
            <ConversationTokens messages={chat.messages} />
            {chat.phase === "loading" && (
              <p className="loading-notice" role="status">
                Restoring your conversation…
              </p>
            )}
            {chat.error && (
              <div className="error-notice" role="alert">
                <div>
                  <strong>
                    {chat.phase === "missing"
                      ? "A fresh start?"
                      : "Let’s try that again"}
                  </strong>
                  <p>{chat.error}</p>
                </div>
                {chat.phase === "load-error" && (
                  <button className="text-button" onClick={chat.retryLoad}>
                    Reload conversation
                  </button>
                )}
                {chat.phase === "missing" && (
                  <button
                    className="text-button"
                    onClick={chat.newConversation}
                  >
                    Start a new conversation
                  </button>
                )}
              </div>
            )}
            <div className="mode-switch" aria-label="Response mode">
              <button
                type="button"
                aria-pressed={!chat.imageMode}
                disabled={!ready}
                onClick={() => chat.switchMode(false)}
              >
                Chat
              </button>
              <button
                type="button"
                aria-pressed={chat.imageMode}
                disabled={!ready || !chat.canGenerateImages}
                onClick={() => chat.switchMode(true)}
              >
                Create image
              </button>
              {!chat.canGenerateImages && ready && (
                <span>No image generation models available</span>
              )}
            </div>
            <Composer
              imageMode={chat.imageMode}
              images={chat.images}
              onImagesChange={chat.setImages}
              draft={chat.draft}
              onChange={chat.setDraft}
              onSend={() => {
                void chat.send();
              }}
              disabled={!ready}
              sending={sending}
            />
          </div>
        </div>
      </main>
    </div>
  );
}
