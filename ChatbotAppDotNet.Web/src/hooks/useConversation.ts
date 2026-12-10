import { useEffect, useRef, useState } from "react";
import { ApiError, conversationsApi } from "../api/conversations";
import {
  MAX_MESSAGE_LENGTH,
  type ConversationMessage,
  type ImageAttachment,
} from "../api/types";

export const MODEL_KEY = "chatbot.selected-model";
export const SESSION_KEY = "chatbot.conversation-id";
type Phase = "loading" | "ready" | "sending" | "missing" | "load-error";
function storedId(): string | null {
  try {
    return sessionStorage.getItem(SESSION_KEY);
  } catch {
    return null;
  }
}
function saveId(id: string | null) {
  try {
    if (id) sessionStorage.setItem(SESSION_KEY, id);
    else sessionStorage.removeItem(SESSION_KEY);
  } catch {
    /* Chat still works when storage is disabled. */
  }
}
function errorMessage(error: unknown) {
  return error instanceof ApiError
    ? error.message
    : "Something went wrong. Please try again.";
}

export function useConversation() {
  const [models, setModels] = useState<string[]>([]);
  const [imageModels, setImageModels] = useState<string[]>([]);
  const chatModel = useRef("");
  const [model, setModel] = useState("");
  const selectedModel = useRef("");
  const [messages, setMessages] = useState<ConversationMessage[]>([]);
  const [draft, setDraft] = useState("");
  const [images, setImages] = useState<ImageAttachment[]>([]);
  const [phase, setPhase] = useState<Phase>("loading");
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState<ConversationMessage | null>(null);
  const [partialReply, setPartialReply] = useState("");
  const id = useRef<string | null>(storedId());
  const active = useRef<AbortController | null>(null);
  const busy = useRef(false);

  async function load(signal: AbortSignal) {
    setPhase("loading");
    setError(null);
    try {
      const available = await conversationsApi.models(signal);
      if (signal.aborted) return;
      let preferred = selectedModel.current;
      try {
        preferred ||= sessionStorage.getItem(MODEL_KEY) ?? "";
      } catch {
        /* Optional preference. */
      }
      const resolved = available.models.includes(preferred)
        ? preferred
        : available.defaultModel;
      setModels(available.models);
      setImageModels(available.imageModels ?? []);
      chatModel.current = available.defaultModel;
      selectModel(resolved);
      if (!id.current) {
        setPhase("ready");
        return;
      }
      const saved = await conversationsApi.get(id.current, signal);
      if (signal.aborted) return;
      setMessages(saved.messages);
      setPhase("ready");
    } catch (failure) {
      if (signal.aborted) return;
      setError(errorMessage(failure));
      setPhase(
        failure instanceof ApiError && failure.status === 404
          ? "missing"
          : "load-error",
      );
    }
  }

  useEffect(() => {
    const controller = new AbortController();
    active.current = controller;
    void load(controller.signal);
    return () => {
      active.current?.abort();
    };
    // Initial restore only; follow-up requests use the ID ref.
  }, []);

  const imageMode = imageModels.includes(model);
  const selectableModels = imageMode
    ? imageModels
    : models.filter((value) => !imageModels.includes(value));

  function switchMode(generate: boolean) {
    if (busy.current || generate === imageMode) return;
    if (generate) {
      chatModel.current = model;
      if (imageModels.length) selectModel(imageModels[0]);
    } else
      selectModel(
        models.find(
          (value) =>
            value === chatModel.current && !imageModels.includes(value),
        ) ??
          models.find((value) => !imageModels.includes(value)) ??
          "",
      );
  }

  function selectModel(value: string) {
    selectedModel.current = value;
    setModel(value);
    try {
      sessionStorage.setItem(MODEL_KEY, value);
    } catch {
      /* Optional preference. */
    }
  }

  function retryLoad() {
    active.current?.abort();
    const controller = new AbortController();
    active.current = controller;
    void load(controller.signal);
  }

  function newConversation() {
    if (busy.current) return;
    active.current?.abort();
    id.current = null;
    saveId(null);
    setMessages([]);
    setError(null);
    setPending(null);
    setPhase(models.length ? "ready" : "load-error");
    if (!models.length)
      setError("Could not load available models. Please retry.");
    // Retain an unsent draft, including a failed send, so starting over never loses it.
  }

  async function send() {
    const prompt = draft.trim();
    if (
      busy.current ||
      phase !== "ready" ||
      !model ||
      (imageMode && (!prompt || images.length > 0)) ||
      (!prompt && images.length === 0) ||
      prompt.length > MAX_MESSAGE_LENGTH
    )
      return;
    busy.current = true;
    const controller = new AbortController();
    active.current = controller;
    setError(null);
    setPhase("sending");
    setPartialReply("");
    setPending({ role: "user", content: prompt, images });
    try {
      if (!id.current) {
        const created = await conversationsApi.create(controller.signal);
        if (controller.signal.aborted) return;
        id.current = created.id;
        saveId(created.id);
      }
      const generated = imageMode
        ? await conversationsApi.generateImage(
            id.current,
            prompt,
            model,
            controller.signal,
          )
        : null;
      const reply = generated
        ? { reply: generated.content, usage: generated.usage }
        : await conversationsApi.stream(
            id.current,
            prompt,
            controller.signal,
            images,
            (text) => {
              if (!controller.signal.aborted)
                setPartialReply((previous) => previous + text);
            },
            model,
          );
      if (controller.signal.aborted) return;
      setMessages((previous) => [
        ...previous,
        { role: "user", content: prompt, images },
        generated ?? {
          role: "assistant",
          content: reply.reply,
          usage: reply.usage,
        },
      ]);
      setDraft("");
      setImages([]);
      setPhase("ready");
    } catch (failure) {
      if (controller.signal.aborted) return;
      setPartialReply("");
      setError(errorMessage(failure));
      if (failure instanceof ApiError && failure.status === 404) {
        setPhase("missing");
      } else if (id.current) {
        // A dropped HTTP response can still have committed on the server. Reconcile
        // before enabling another send, rather than automatically retrying a POST.
        try {
          const saved = await conversationsApi.get(
            id.current,
            controller.signal,
          );
          if (controller.signal.aborted) return;
          setMessages(saved.messages);
          setPhase("ready");
          if (failure instanceof ApiError && [0, 504].includes(failure.status))
            setError(
              `${errorMessage(failure)} History has been refreshed; review it before sending again.`,
            );
        } catch (reloadFailure) {
          if (controller.signal.aborted) return;
          setError(
            "We could not refresh this conversation. Your draft is still here. Reload it before sending again.",
          );
          setPhase(
            reloadFailure instanceof ApiError && reloadFailure.status === 404
              ? "missing"
              : "load-error",
          );
        }
      } else {
        setPhase("ready");
      }
    } finally {
      if (!controller.signal.aborted) {
        setPending(null);
        setPartialReply("");
      }
      busy.current = false;
    }
  }

  return {
    models: selectableModels,
    imageMode,
    canGenerateImages: imageModels.length > 0,
    switchMode,
    model,
    selectModel,
    messages,
    draft,
    setDraft,
    images,
    setImages,
    phase,
    error,
    pending,
    partialReply,
    send,
    newConversation,
    retryLoad,
  };
}
