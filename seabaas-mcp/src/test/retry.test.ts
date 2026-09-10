/**
 * 401 retry tests.
 *
 * The point of the token provider is that an expired token does not surface to
 * the agent as an unexplained 401. These assert the retry actually happens, and
 * that it does not happen when it would be pointless or wrong.
 */

import assert from "node:assert/strict";
import { afterEach, describe, it } from "node:test";

import { callApi } from "../client.js";
import { staticToken, type TokenProvider } from "../auth.js";
import type { Config } from "../config.js";

const cfg: Config = {
  baseUrl: "http://localhost:5247",
  token: "",
  auth: null,
  allowedHosts: ["localhost"],
  deniedPathPatterns: [],
  denyDestructive: false,
  timeoutMs: 5_000,
  maxResponseChars: 20_000,
  fixture: null,
};

const realFetch = globalThis.fetch;
afterEach(() => {
  globalThis.fetch = realFetch;
});

/** A provider whose token changes each time it re-authenticates. */
function rotatingProvider(): TokenProvider & { logins: number } {
  let n = 0;
  let cached: string | null = null;
  const p = {
    logins: 0,
    dynamic: true,
    async get() {
      if (!cached) {
        cached = `tok-${++n}`;
        p.logins++;
      }
      return cached;
    },
    invalidate() {
      cached = null;
    },
  };
  return p;
}

function captureAuthHeaders(responder: (call: number) => Response): string[] {
  const seen: string[] = [];
  let call = 0;
  globalThis.fetch = (async (_input: any, init: any) => {
    seen.push(String(init.headers.Authorization));
    return responder(++call);
  }) as typeof fetch;
  return seen;
}

describe("callApi — token retry", () => {
  it("re-authenticates once and retries when a dynamic token 401s", async () => {
    const seen = captureAuthHeaders((n) =>
      n === 1
        ? new Response("expired", { status: 401 })
        : new Response(JSON.stringify({ ok: true }), {
            status: 200,
            headers: { "content-type": "application/json" },
          }),
    );
    const provider = rotatingProvider();

    const result = await callApi(cfg, provider, { method: "GET", path: "/v1.0/Booking/stats" });

    assert.equal(result.status, 200);
    assert.equal(result.reauthenticated, true);
    assert.equal(provider.logins, 2, "expected a second login");
    assert.deepEqual(seen, ["Bearer tok-1", "Bearer tok-2"], "retry must use the new token");
  });

  it("retries at most once, surfacing a persistent 401", async () => {
    captureAuthHeaders(() => new Response("nope", { status: 401 }));
    const provider = rotatingProvider();

    const result = await callApi(cfg, provider, { method: "GET", path: "/v1.0/Booking/stats" });

    assert.equal(result.status, 401);
    assert.equal(provider.logins, 2, "must not loop re-authenticating");
  });

  it("does not retry a static token, which would fail identically", async () => {
    const seen = captureAuthHeaders(() => new Response("nope", { status: 401 }));

    const result = await callApi(cfg, staticToken("fixed"), {
      method: "GET",
      path: "/v1.0/Booking/stats",
    });

    assert.equal(result.status, 401);
    assert.equal(result.reauthenticated, false);
    assert.equal(seen.length, 1, "a static token must be sent exactly once");
  });

  it("does not retry a 403, which is a permission problem not an expiry", async () => {
    const seen = captureAuthHeaders(() => new Response("forbidden", { status: 403 }));

    const result = await callApi(cfg, rotatingProvider(), {
      method: "GET",
      path: "/v1.0/Booking/stats",
    });

    assert.equal(result.status, 403);
    assert.equal(result.reauthenticated, false);
    assert.equal(seen.length, 1);
  });

  it("does not retry a successful call", async () => {
    const seen = captureAuthHeaders(() => new Response("{}", {
      status: 200, headers: { "content-type": "application/json" },
    }));

    const result = await callApi(cfg, rotatingProvider(), {
      method: "GET",
      path: "/v1.0/Booking/stats",
    });

    assert.equal(result.reauthenticated, false);
    assert.equal(seen.length, 1);
  });

  it("prefixes a bare token with Bearer", async () => {
    const seen = captureAuthHeaders(() => new Response("{}", {
      status: 200, headers: { "content-type": "application/json" },
    }));
    await callApi(cfg, staticToken("raw-token"), { method: "GET", path: "/info" });
    assert.equal(seen[0], "Bearer raw-token");
  });

  it("does not double-prefix a token that already says Bearer", async () => {
    const seen = captureAuthHeaders(() => new Response("{}", {
      status: 200, headers: { "content-type": "application/json" },
    }));
    await callApi(cfg, staticToken("Bearer already"), { method: "GET", path: "/info" });
    assert.equal(seen[0], "Bearer already");
  });
});
