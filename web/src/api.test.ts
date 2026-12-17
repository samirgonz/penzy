import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError, createApi, WAKE_RETRIES } from "./api";

function respond(status: number, body?: unknown) {
  return new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: body === undefined ? {} : { "Content-Type": "application/json" },
  });
}

function setup(...responses: Response[]) {
  const fetchMock = vi.fn<typeof fetch>();
  for (const r of responses) fetchMock.mockResolvedValueOnce(r);
  vi.stubGlobal("fetch", fetchMock);
  const waking: boolean[] = [];
  const sleep = vi.fn(async () => {});
  const api = createApi({ baseUrl: "https://api.test", getToken: async () => "tok", onWaking: (w) => waking.push(w), sleep });
  return { api, fetchMock, waking, sleep };
}

afterEach(() => vi.unstubAllGlobals());

describe("api client", () => {
  it("sends the token and JSON body", async () => {
    const { api, fetchMock } = setup(respond(200, { awarded: true }));
    await api.cleanDay(true);
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("https://api.test/today/clean-day");
    expect(init?.method).toBe("POST");
    expect((init?.headers as Record<string, string>).Authorization).toBe("Bearer tok");
    expect(init?.body).toBe('{"clean":true}');
  });

  it("turns the Error schema into ApiError", async () => {
    const { api } = setup(respond(409, { code: "still_waiting", message: "The 24-hour wait isn't over yet." }));
    const error = await api.decideUrge("u1", "skip").catch((e) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect([error.status, error.code, error.message]).toEqual([409, "still_waiting", "The 24-hour wait isn't over yet."]);
  });

  it("retries while the database wakes up, and says so", async () => {
    const { api, waking, sleep } = setup(respond(503, { code: "database_waking_up" }), respond(503), respond(200, { id: "me" }));
    await expect(api.me()).resolves.toEqual({ id: "me" });
    expect(sleep).toHaveBeenCalledTimes(2);
    expect(waking).toEqual([true, false]);
  });

  it("gives up after the last retry", async () => {
    const { api, waking } = setup(...Array.from({ length: WAKE_RETRIES + 1 }, () => respond(503, { code: "database_waking_up", message: "Starting." })));
    await expect(api.me()).rejects.toMatchObject({ status: 503, code: "database_waking_up" });
    expect(waking).toEqual([true, false]);
  });

  it("handles 204 and network errors", async () => {
    const { api, fetchMock } = setup(respond(204));
    await expect(api.removePerson("a/b")).resolves.toBeUndefined();
    expect(fetchMock.mock.calls[0][0]).toBe("https://api.test/circle/people/a%2Fb");

    fetchMock.mockRejectedValueOnce(new TypeError("offline"));
    await expect(api.today()).rejects.toMatchObject({ status: 0, code: "network" });
  });
});
