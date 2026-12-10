import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError, conversationsApi } from "./conversations";
const id = "97e7e31e-87b4-40e8-92a1-44db43f5c074";
afterEach(() => vi.unstubAllGlobals());

describe("HTTP conversation client", () => {
  it("uses the existing JSON contract and same-origin endpoints", async () => {
    const fetch = vi
      .fn()
      .mockResolvedValueOnce(
        new Response(JSON.stringify({ id, messages: [] }), { status: 201 }),
      )
      .mockResolvedValueOnce(new Response(JSON.stringify({ reply: "Answer" })));
    vi.stubGlobal("fetch", fetch);
    expect((await conversationsApi.create()).id).toBe(id);
    expect(await conversationsApi.send(id, "Question")).toEqual({
      reply: "Answer",
      usage: null,
    });
    expect(fetch).toHaveBeenNthCalledWith(
      1,
      "/api/conversations",
      expect.objectContaining({ method: "POST" }),
    );
    expect(fetch).toHaveBeenNthCalledWith(
      2,
      `/api/conversations/${id}/messages`,
      expect.objectContaining({
        method: "POST",
        body: JSON.stringify({ message: "Question" }),
      }),
    );
  });

  it.each([400, 404, 409, 502, 504])(
    "preserves HTTP %i without exposing server error text",
    async (status) => {
      vi.stubGlobal(
        "fetch",
        vi
          .fn()
          .mockResolvedValue(new Response("secret internal error", { status })),
      );
      try {
        await conversationsApi.get(id);
        expect.fail("Expected error");
      } catch (error) {
        expect(error).toBeInstanceOf(ApiError);
        expect((error as ApiError).status).toBe(status);
        expect((error as ApiError).message).not.toContain("secret");
      }
    },
  );

  it("reports unreachable API as a recoverable connection error", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockRejectedValue(new TypeError("Failed to fetch")),
    );
    await expect(conversationsApi.get(id)).rejects.toMatchObject({ status: 0 });
  });

  it("rejects malformed successful responses", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(
        new Response(
          JSON.stringify({
            id,
            messages: [{ role: "system", content: "Unexpected" }],
          }),
        ),
      ),
    );
    await expect(conversationsApi.get(id)).rejects.toThrow(
      "unexpected response",
    );
  });
});
