import { afterEach, expect, it, vi } from "vitest";
import { conversationsApi } from "./conversations";
afterEach(() => vi.unstubAllGlobals());
function response(text: string, byteByByte = false) {
  const bytes = new TextEncoder().encode(text);
  const body = new ReadableStream<Uint8Array>({
    start(controller) {
      if (byteByByte)
        for (const byte of bytes) controller.enqueue(new Uint8Array([byte]));
      else controller.enqueue(bytes);
      controller.close();
    },
  });
  const fetch = vi
    .fn()
    .mockResolvedValue(
      new Response(body, { headers: { "Content-Type": "text/event-stream" } }),
    );
  vi.stubGlobal("fetch", fetch);
  return fetch;
}
it("parses split UTF-8, split SSE frames, CRLF and multiple events, and sends images", async () => {
  const fetch = response(
    ': heartbeat\r\n\r\nevent: delta\r\ndata: {"text":"Hé"}\r\n\r\nevent: delta\ndata: {"text":"llo\\n"}\n\nevent: done\ndata: {"reply":"Héllo\\n"}\n\n',
    true,
  );
  const delta = vi.fn();
  const images = [{ mediaType: "image/png", base64Data: "test" }];
  expect(
    await conversationsApi.stream("id", "Hello", undefined, images, delta),
  ).toBe("Héllo\n");
  expect(delta.mock.calls).toEqual([["Hé"], ["llo\n"]]);
  expect(fetch).toHaveBeenCalledWith(
    "/api/conversations/id/messages/stream",
    expect.objectContaining({
      body: JSON.stringify({ message: "Hello", images }),
    }),
  );
});
it("does not treat EOF as successful completion", async () => {
  response('event: delta\ndata: {"text":"Partial"}\n\n');
  await expect(
    conversationsApi.stream("id", "Hi", undefined, [], vi.fn()),
  ).rejects.toMatchObject({ status: 0 });
});
it("reports mid-stream server errors without accepting partial replies", async () => {
  response(
    'event: delta\ndata: {"text":"Partial"}\n\nevent: error\ndata: {"status":502}\n\n',
  );
  await expect(
    conversationsApi.stream("id", "Hi", undefined, [], vi.fn()),
  ).rejects.toMatchObject({ status: 502 });
});
it("rejects malformed event data", async () => {
  response("event: delta\ndata: invalid\n\n");
  await expect(
    conversationsApi.stream("id", "Hi", undefined, [], vi.fn()),
  ).rejects.toMatchObject({ status: 0 });
});
it("preserves HTTP failures before streaming starts", async () => {
  vi.stubGlobal(
    "fetch",
    vi.fn().mockResolvedValue(new Response("", { status: 404 })),
  );
  await expect(
    conversationsApi.stream("id", "Hi", undefined, [], vi.fn()),
  ).rejects.toMatchObject({ status: 404 });
});
it("honors cancellation without reporting a completed reply", async () => {
  response('event: done\ndata: {"reply":"Done"}\n\n');
  const controller = new AbortController();
  controller.abort();
  await expect(
    conversationsApi.stream("id", "Hi", controller.signal, [], vi.fn()),
  ).rejects.toMatchObject({ name: "AbortError" });
});
