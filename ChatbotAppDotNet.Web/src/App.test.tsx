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
    conversationsApi: { create: vi.fn(), get: vi.fn(), send: vi.fn() },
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
  api.create.mockResolvedValue({ id, messages: [] });
  api.send.mockResolvedValue("Hello back");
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
    expect(api.send).not.toHaveBeenCalled();
  });

  it("creates one conversation and uses the same ID for follow-up messages", async () => {
    const user = userEvent.setup();
    render(<App />);
    await ready();
    await user.type(screen.getByRole("textbox"), "Hello{Enter}");
    await screen.findByText("Hello back");
    expect(sessionStorage.getItem(SESSION_KEY)).toBe(id);
    expect(screen.getByRole("textbox")).toHaveValue("");
    api.send.mockResolvedValueOnce("Follow-up reply");
    await user.type(screen.getByRole("textbox"), "Follow-up{Enter}");
    await screen.findByText("Follow-up reply");
    expect(api.create).toHaveBeenCalledTimes(1);
    expect(api.send).toHaveBeenNthCalledWith(
      1,
      id,
      "Hello",
      expect.any(AbortSignal),
    );
    expect(api.send).toHaveBeenNthCalledWith(
      2,
      id,
      "Follow-up",
      expect.any(AbortSignal),
    );
  });

  it("prevents duplicate submissions while waiting for a response", async () => {
    let complete!: (reply: string) => void;
    api.send.mockImplementationOnce(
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
    expect(api.send).toHaveBeenCalledTimes(1);
    expect(screen.getByRole("textbox")).toBeDisabled();
    expect(
      screen.getByRole("button", { name: "New conversation" }),
    ).toBeDisabled();
    await act(async () => complete("Done"));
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
    api.send.mockRejectedValueOnce(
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
    api.send.mockRejectedValueOnce(new ApiError(0, "Connection lost"));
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
    expect(api.send).toHaveBeenCalledTimes(1);
    expect(screen.getByRole("textbox")).toHaveValue("Hello");
  });

  it("blocks resend when reconciliation fails and keeps the draft", async () => {
    api.send.mockRejectedValueOnce(new ApiError(0, "Connection lost"));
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
    expect(api.send).not.toHaveBeenCalled();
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
    expect(api.send).not.toHaveBeenCalled();
  });
});
