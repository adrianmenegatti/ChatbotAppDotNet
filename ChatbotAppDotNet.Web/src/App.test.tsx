import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import App from "./App";
import { ApiError, conversationsApi } from "./api/conversations";
import { SESSION_KEY } from "./hooks/useConversation";

vi.mock("./api/conversations", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./api/conversations")>();
  return {
    ...actual,
    conversationsApi: {
      create: vi.fn(),
      get: vi.fn(),
      send: vi.fn(),
      stream: vi.fn(),
      models: vi.fn(),
      generateImage: vi.fn(),
    },
  };
});
const api = vi.mocked(conversationsApi);
const id = "97e7e31e-87b4-40e8-92a1-44db43f5c074";
async function ready() {
  await waitFor(() =>
    expect(screen.getByRole("textbox", { name: "Your message" })).toBeEnabled(),
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  sessionStorage.clear();
  api.models.mockResolvedValue({
    defaultModel: "model-a",
    models: ["model-a", "model-b"],
  });
  api.create.mockResolvedValue({ id, messages: [] });
  api.stream.mockResolvedValue({ reply: "Hello back" });
  api.get.mockResolvedValue({ id, messages: [] });
});

describe("conversation UI", () => {
  it("starts empty without making a network request and suggestions fill the composer", async () => {
    const user = userEvent.setup();
    render(<App />);
    await ready();
    expect(
      screen.getByRole("heading", { name: "What’s on your mind?" }),
    ).toBeInTheDocument();
    expect(api.create).not.toHaveBeenCalled();
    expect(api.get).not.toHaveBeenCalled();
    await user.click(screen.getByRole("button", { name: /Make it clearer/ }));
    expect(
      (screen.getByRole("textbox") as HTMLTextAreaElement).value,
    ).toContain("machine learning");
    expect(api.stream).not.toHaveBeenCalled();
  });

  it("creates one conversation and uses the same ID for follow-up messages", async () => {
    const user = userEvent.setup();
    render(<App />);
    await ready();
    await user.type(screen.getByRole("textbox"), "Hello{Enter}");
    await screen.findByText("Hello back");
    expect(sessionStorage.getItem(SESSION_KEY)).toBe(id);
    expect(screen.getByRole("textbox")).toHaveValue("");
    api.stream.mockResolvedValueOnce({ reply: "Follow-up reply" });
    await user.type(screen.getByRole("textbox"), "Follow-up{Enter}");
    await screen.findByText("Follow-up reply");
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.stream).toHaveBeenNthCalledWith(
      1,
      id,
      "Hello",
      expect.any(AbortSignal),
      [],
      expect.any(Function),
      "model-a",
    );
    expect(api.stream).toHaveBeenNthCalledWith(
      2,
      id,
      "Follow-up",
      expect.any(AbortSignal),
      [],
      expect.any(Function),
      "model-a",
    );
  });

  it("prevents duplicate submissions while waiting for a response", async () => {
    let complete!: (reply: { reply: string }) => void;
    api.stream.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          complete = resolve;
        }),
    );
    const user = userEvent.setup();
    render(<App />);
    await ready();
    await user.type(screen.getByRole("textbox"), "Hello");
    await user.dblClick(screen.getByRole("button", { name: "Send message" }));
    expect(api.stream).toHaveBeenCalledTimes(1);
    expect(screen.getByRole("textbox")).toBeDisabled();
    expect(
      screen.getByRole("button", { name: "New conversation" }),
    ).toBeDisabled();
    await act(async () => complete({ reply: "Done" }));
    await screen.findByText("Done");
  });

  it("restores persisted history using only the session conversation ID", async () => {
    sessionStorage.setItem(SESSION_KEY, id);
    api.get.mockResolvedValueOnce({
      id,
      messages: [
        { role: "user", content: "Earlier question" },
        { role: "assistant", content: "Earlier answer" },
      ],
    });
    render(<App />);
    await screen.findByText("Earlier answer");
    expect(api.get).toHaveBeenCalledWith(id, expect.any(AbortSignal));
    expect(api.create).not.toHaveBeenCalled();
  });

  it("offers a new conversation if the saved ID no longer exists", async () => {
    sessionStorage.setItem(SESSION_KEY, id);
    api.get.mockRejectedValueOnce(
      new ApiError(404, "This conversation is no longer available."),
    );
    const user = userEvent.setup();
    render(<App />);
    await screen.findByRole("alert");
    expect(screen.getByRole("textbox")).toBeDisabled();
    await user.click(
      screen.getByRole("button", { name: "Start a new conversation" }),
    );
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
    await ready();
    expect(api.create).not.toHaveBeenCalled();
  });

  it("allows retrying a failed history load without losing the ID", async () => {
    sessionStorage.setItem(SESSION_KEY, id);
    api.get.mockRejectedValueOnce(new ApiError(0, "Service unavailable"));
    const user = userEvent.setup();
    render(<App />);
    await user.click(
      await screen.findByRole("button", { name: "Reload conversation" }),
    );
    await ready();
    expect(api.get).toHaveBeenCalledTimes(2);
    expect(sessionStorage.getItem(SESSION_KEY)).toBe(id);
  });

  it("preserves the draft after failure and reconciles history before retrying", async () => {
    api.stream.mockRejectedValueOnce(
      new ApiError(502, "The assistant could not respond."),
    );
    const user = userEvent.setup();
    render(<App />);
    await ready();
    await user.type(screen.getByRole("textbox"), "Keep this draft{Enter}");
    await ready();
    expect(screen.getByRole("textbox")).toHaveValue("Keep this draft");
    expect(screen.getByRole("alert")).toHaveTextContent(
      "The assistant could not respond.",
    );
    expect(api.get).toHaveBeenCalledTimes(1);
    await user.click(screen.getByRole("button", { name: "Send message" }));
    await screen.findByText("Hello back");
    expect(api.create).toHaveBeenCalledTimes(1);
  });

  it("shows a committed reply after a lost response without automatically resending", async () => {
    api.stream.mockRejectedValueOnce(new ApiError(0, "Connection lost"));
    api.get.mockResolvedValueOnce({
      id,
      messages: [
        { role: "user", content: "Hello" },
        { role: "assistant", content: "Saved answer" },
      ],
    });
    const user = userEvent.setup();
    render(<App />);
    await ready();
    await user.type(screen.getByRole("textbox"), "Hello{Enter}");
    await screen.findByText("Saved answer");
    expect(api.stream).toHaveBeenCalledTimes(1);
    expect(screen.getByRole("textbox")).toHaveValue("Hello");
  });

  it("blocks resend when reconciliation fails and keeps the draft", async () => {
    api.stream.mockRejectedValueOnce(new ApiError(0, "Connection lost"));
    api.get.mockRejectedValueOnce(new ApiError(0, "Connection lost"));
    const user = userEvent.setup();
    render(<App />);
    await ready();
    await user.type(screen.getByRole("textbox"), "My draft{Enter}");
    await screen.findByRole("button", { name: "Reload conversation" });
    expect(screen.getByRole("textbox")).toHaveValue("My draft");
    expect(screen.getByRole("textbox")).toBeDisabled();
  });

  it("starts a new conversation without deleting the old server conversation", async () => {
    const user = userEvent.setup();
    render(<App />);
    await ready();
    await user.type(screen.getByRole("textbox"), "Hello{Enter}");
    await screen.findByText("Hello back");
    await user.click(screen.getByRole("button", { name: "New conversation" }));
    expect(sessionStorage.getItem(SESSION_KEY)).toBeNull();
    expect(screen.queryByText("Hello back")).not.toBeInTheDocument();
    expect(api.create).toHaveBeenCalledTimes(1);
  });

  it("rejects messages above the API limit without sending them", async () => {
    const user = userEvent.setup();
    render(<App />);
    await ready();
    fireEvent.change(screen.getByRole("textbox"), {
      target: { value: "x".repeat(16001) },
    });
    expect(screen.getByRole("alert")).toHaveTextContent("16,000");
    expect(screen.getByRole("button", { name: "Send message" })).toBeDisabled();
    await user.keyboard("{Enter}");
    expect(api.stream).not.toHaveBeenCalled();
  });

  it("renders assistant Markdown without executing embedded HTML", async () => {
    sessionStorage.setItem(SESSION_KEY, id);
    api.get.mockResolvedValueOnce({
      id,
      messages: [
        {
          role: "assistant",
          content: "**Helpful**\n\n<script>alert(1)</script>",
        },
      ],
    });
    const { container } = render(<App />);
    await screen.findByText("Helpful");
    expect(container.querySelector("strong")).not.toBeNull();
    expect(container.querySelector("script")).toBeNull();
  });

  it("uses Shift+Enter for a newline and rejects whitespace messages", async () => {
    const user = userEvent.setup();
    render(<App />);
    await ready();
    await user.type(screen.getByRole("textbox"), "  {Enter}");
    expect(api.create).not.toHaveBeenCalled();
    await user.clear(screen.getByRole("textbox"));
    await user.type(
      screen.getByRole("textbox"),
      "First{Shift>}{Enter}{/Shift}Second",
    );
    expect(screen.getByRole("textbox")).toHaveValue("First\nSecond");
    expect(api.stream).not.toHaveBeenCalled();
  });
});

const png = new File(
  [new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10])],
  "image.png",
  { type: "image/png" },
);
it("encodes an image, sends without text, and keeps it in the transcript", async () => {
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.upload(screen.getByLabelText("Attach images"), png);
  expect(await screen.findByAltText("Selected image 1")).toHaveAttribute(
    "src",
    "data:image/png;base64,iVBORw0KGgo=",
  );
  await user.click(screen.getByRole("button", { name: "Send message" }));
  await screen.findByText("Hello back");
  expect(api.stream).toHaveBeenCalledWith(
    id,
    "",
    expect.any(AbortSignal),
    [{ mediaType: "image/png", base64Data: "iVBORw0KGgo=" }],
    expect.any(Function),
    "model-a",
  );
  expect(screen.queryByAltText("Selected image 1")).not.toBeInTheDocument();
  expect(screen.getByAltText("Attached image 1")).toBeInTheDocument();
});
it("preserves image attachments after failure and allows removing them", async () => {
  api.stream.mockRejectedValueOnce(new ApiError(502, "Try again"));
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.upload(screen.getByLabelText("Attach images"), png);
  await screen.findByAltText("Selected image 1");
  await user.click(screen.getByRole("button", { name: "Send message" }));
  await screen.findByRole("alert");
  await ready();
  expect(screen.getByAltText("Selected image 1")).toBeInTheDocument();
  await user.click(screen.getByRole("button", { name: "Remove image 1" }));
  expect(screen.queryByAltText("Selected image 1")).not.toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Send message" })).toBeDisabled();
});
it("rejects unsupported, oversized, and excessive uploads", async () => {
  const user = userEvent.setup({ applyAccept: false });
  render(<App />);
  await ready();
  const input = screen.getByLabelText("Attach images");
  await user.upload(
    input,
    new File(["<svg/>"], "image.svg", { type: "image/svg+xml" }),
  );
  expect(screen.getByRole("alert")).toHaveTextContent("PNG, JPEG or WebP");
  await user.upload(
    input,
    new File([new Uint8Array(5 * 1024 * 1024 + 1)], "big.png", {
      type: "image/png",
    }),
  );
  expect(screen.getByRole("alert")).toHaveTextContent("5 MB");
  await user.upload(input, [png, png, png, png, png]);
  expect(screen.getByRole("alert")).toHaveTextContent("at most four");
  expect(api.stream).not.toHaveBeenCalled();
});
it("restores attached images from the API", async () => {
  sessionStorage.setItem(SESSION_KEY, id);
  api.get.mockResolvedValueOnce({
    id,
    messages: [
      {
        role: "user",
        content: "Look",
        images: [{ mediaType: "image/png", base64Data: "iVBORw0KGgo=" }],
      },
    ],
  });
  render(<App />);
  expect(await screen.findByAltText("Attached image 1")).toHaveAttribute(
    "src",
    "data:image/png;base64,iVBORw0KGgo=",
  );
});

it("renders streamed text before completion and commits the reply only once", async () => {
  let finish!: (reply: { reply: string }) => void;
  api.stream.mockImplementationOnce(
    async (_id, _message, _signal, _images, onDelta) => {
      onDelta("Partial answer");
      return new Promise((resolve) => {
        finish = resolve;
      });
    },
  );
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.type(screen.getByRole("textbox"), "Hello{Enter}");
  await screen.findByText("Partial answer");
  expect(screen.getByRole("textbox")).toHaveValue("Hello");
  expect(screen.getByRole("textbox")).toBeDisabled();
  expect(
    screen.queryByRole("button", { name: "Copy assistant response" }),
  ).not.toBeInTheDocument();
  await act(async () => finish({ reply: "Partial answer completed" }));
  await screen.findByText("Partial answer completed");
  expect(
    screen.getAllByRole("article", { name: "Assistant message" }),
  ).toHaveLength(1);
  expect(screen.getByRole("textbox")).toHaveValue("");
});
it("discards interrupted partial text and retains the draft for retry", async () => {
  api.stream.mockImplementationOnce(
    async (_id, _message, _signal, _images, onDelta) => {
      onDelta("Unsaved partial");
      throw new ApiError(0, "Stream interrupted");
    },
  );
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.type(screen.getByRole("textbox"), "Keep me{Enter}");
  await screen.findByRole("alert");
  await ready();
  expect(screen.queryByText("Unsaved partial")).not.toBeInTheDocument();
  expect(screen.getByRole("textbox")).toHaveValue("Keep me");
  expect(api.get).toHaveBeenCalledTimes(1);
});

it("selects a model for the next turn and keeps it while starting a new conversation", async () => {
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.selectOptions(
    screen.getByRole("combobox", { name: "Model" }),
    "model-b",
  );
  await user.type(screen.getByRole("textbox"), "Hello{Enter}");
  await screen.findByText("Hello back");
  expect(api.stream).toHaveBeenCalledWith(
    id,
    "Hello",
    expect.any(AbortSignal),
    [],
    expect.any(Function),
    "model-b",
  );
  await user.click(screen.getByRole("button", { name: "New conversation" }));
  expect(screen.getByRole("combobox", { name: "Model" })).toHaveValue(
    "model-b",
  );
  expect(sessionStorage.getItem("chatbot.selected-model")).toBe("model-b");
});
it("falls back to the default when the remembered model is no longer available", async () => {
  sessionStorage.setItem("chatbot.selected-model", "removed-model");
  render(<App />);
  await ready();
  expect(screen.getByRole("combobox", { name: "Model" })).toHaveValue(
    "model-a",
  );
});
it("blocks sends when discovery fails and allows retry", async () => {
  api.models.mockRejectedValueOnce(
    new ApiError(0, "Could not load available models"),
  );
  const user = userEvent.setup();
  render(<App />);
  await screen.findByRole("alert");
  expect(screen.getByRole("textbox")).toBeDisabled();
  await user.click(screen.getByRole("button", { name: "Reload conversation" }));
  await ready();
  expect(screen.getByRole("combobox", { name: "Model" })).toHaveValue(
    "model-a",
  );
});

it("generates an image, renders a download, and returns to chat", async () => {
  api.models.mockResolvedValue({
    defaultModel: "model-a",
    models: ["model-a", "gpt-image-test"],
    imageModels: ["gpt-image-test"],
  });
  let finish!: (value: {
    role: "assistant";
    content: string;
    images: { mediaType: string; base64Data: string }[];
  }) => void;
  api.generateImage.mockImplementation(
    () =>
      new Promise((resolve) => {
        finish = resolve;
      }),
  );
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.click(screen.getByRole("button", { name: "Create image" }));
  expect(screen.getByRole("combobox", { name: "Model" })).toHaveValue(
    "gpt-image-test",
  );
  await user.type(screen.getByRole("textbox"), "An orange boat{Enter}");
  await screen.findByText(/Generating your image/);
  expect(api.generateImage).toHaveBeenCalledWith(
    id,
    "An orange boat",
    "gpt-image-test",
    expect.any(AbortSignal),
  );
  expect(api.stream).not.toHaveBeenCalled();
  await act(async () =>
    finish({
      role: "assistant",
      content: "Generated image.",
      images: [{ mediaType: "image/png", base64Data: "iVBORw0KGgo=" }],
    }),
  );
  await screen.findByAltText("Generated image 1");
  expect(screen.getByRole("link", { name: "Download image" })).toHaveAttribute(
    "download",
    "generated-image-1.png",
  );
  expect(screen.getByRole("textbox")).toHaveValue("");
  await user.click(screen.getByRole("button", { name: "Chat" }));
  expect(screen.getByRole("combobox", { name: "Model" })).toHaveValue(
    "model-a",
  );
});
it("retains the prompt after generation fails and never automatically retries", async () => {
  api.models.mockResolvedValue({
    defaultModel: "model-a",
    models: ["model-a", "gpt-image-test"],
    imageModels: ["gpt-image-test"],
  });
  api.generateImage.mockRejectedValue(new ApiError(502, "Generation failed"));
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.click(screen.getByRole("button", { name: "Create image" }));
  await user.type(screen.getByRole("textbox"), "A boat{Enter}");
  await screen.findByRole("alert");
  await ready();
  expect(screen.getByRole("textbox")).toHaveValue("A boat");
  expect(api.generateImage).toHaveBeenCalledTimes(1);
  expect(api.get).toHaveBeenCalledTimes(1);
});
it("blocks image generation with pending attachments without discarding them", async () => {
  api.models.mockResolvedValue({
    defaultModel: "model-a",
    models: ["model-a", "gpt-image-test"],
    imageModels: ["gpt-image-test"],
  });
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.upload(screen.getByLabelText("Attach images"), png);
  await screen.findByAltText("Selected image 1");
  await user.click(screen.getByRole("button", { name: "Create image" }));
  await user.type(screen.getByRole("textbox"), "A boat{Enter}");
  expect(screen.getByRole("button", { name: "Generate image" })).toBeDisabled();
  expect(screen.getByAltText("Selected image 1")).toBeInTheDocument();
  expect(api.generateImage).not.toHaveBeenCalled();
});
it("disables creation when no image model is available", async () => {
  render(<App />);
  await ready();
  expect(screen.getByRole("button", { name: "Create image" })).toBeDisabled();
});

it("shows per-call usage and cumulative totals after streamed responses", async () => {
  api.stream
    .mockResolvedValueOnce({
      reply: "First reply",
      usage: { inputTokens: 10, outputTokens: 5, totalTokens: 15 },
    })
    .mockResolvedValueOnce({
      reply: "Second reply",
      usage: { inputTokens: 30, outputTokens: 10, totalTokens: 40 },
    });
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.type(screen.getByRole("textbox"), "Hello{Enter}");
  await screen.findByText("Tokens: 15 total · 10 input · 5 output");
  expect(screen.getByLabelText("Conversation token usage")).toHaveTextContent(
    "Conversation tokens: 15",
  );
  await user.type(screen.getByRole("textbox"), "Follow up{Enter}");
  await screen.findByText("Tokens: 40 total · 30 input · 10 output");
  expect(screen.getByLabelText("Conversation token usage")).toHaveTextContent(
    "Conversation tokens: 55",
  );
  expect(screen.getByLabelText("Conversation token usage")).toHaveTextContent(
    "40 input · 15 output",
  );
  await user.click(screen.getByRole("button", { name: "New conversation" }));
  expect(screen.getByLabelText("Conversation token usage")).toHaveTextContent(
    "Conversation tokens: 0",
  );
});
it("restores totals from history and marks missing usage as partial", async () => {
  sessionStorage.setItem(SESSION_KEY, id);
  api.get.mockResolvedValue({
    id,
    messages: [
      { role: "assistant", content: "Old response" },
      {
        role: "assistant",
        content: "Measured response",
        usage: { inputTokens: 20, outputTokens: 10, totalTokens: 30 },
      },
    ],
  });
  render(<App />);
  await ready();
  expect(screen.getByText("Token usage unavailable")).toBeInTheDocument();
  expect(screen.getByLabelText("Conversation token usage")).toHaveTextContent(
    "Conversation tokens: 30",
  );
  expect(screen.getByLabelText("Conversation token usage")).toHaveTextContent(
    "Partial total · usage missing for 1 call",
  );
});
it("keeps image generation usage alongside the generated image", async () => {
  api.models.mockResolvedValue({
    defaultModel: "model-a",
    models: ["model-a", "gpt-image-test"],
    imageModels: ["gpt-image-test"],
  });
  api.generateImage.mockResolvedValue({
    role: "assistant",
    content: "Generated image.",
    images: [{ mediaType: "image/png", base64Data: "iVBORw0KGgo=" }],
    usage: { inputTokens: 10, outputTokens: 200, totalTokens: 210 },
  });
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.click(screen.getByRole("button", { name: "Create image" }));
  await user.type(screen.getByRole("textbox"), "A boat{Enter}");
  await screen.findByAltText("Generated image 1");
  expect(
    screen.getByText("Tokens: 210 total · 10 input · 200 output"),
  ).toBeInTheDocument();
  expect(screen.getByLabelText("Conversation token usage")).toHaveTextContent(
    "Conversation tokens: 210",
  );
});
it("does not increase totals when a stream fails and history has no new turn", async () => {
  sessionStorage.setItem(SESSION_KEY, id);
  api.get.mockResolvedValue({
    id,
    messages: [
      {
        role: "assistant",
        content: "Earlier",
        usage: { inputTokens: 10, outputTokens: 5, totalTokens: 15 },
      },
    ],
  });
  api.stream.mockRejectedValue(new ApiError(502, "Failed"));
  const user = userEvent.setup();
  render(<App />);
  await ready();
  await user.type(screen.getByRole("textbox"), "Retry me{Enter}");
  await screen.findByRole("alert");
  await ready();
  expect(screen.getByLabelText("Conversation token usage")).toHaveTextContent(
    "Conversation tokens: 15",
  );
});
