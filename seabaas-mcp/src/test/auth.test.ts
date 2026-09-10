/**
 * Token provider tests.
 *
 * These use a stub fetch rather than a live auth service, so they assert on the
 * request the provider makes and on how it handles each failure mode.
 */

import assert from "node:assert/strict";
import { afterEach, describe, it } from "node:test";

import { loginToken, staticToken } from "../auth.js";

const AUTH = {
  authUrl: "https://auth.example.co",
  email: "svc@example.co",
  password: "secret-value",
};

const realFetch = globalThis.fetch;
afterEach(() => {
  globalThis.fetch = realFetch;
});

/** Replaces fetch, recording each call. */
function stubFetch(handler: (url: string, init: RequestInit) => Response) {
  const calls: Array<{ url: string; init: RequestInit }> = [];
  globalThis.fetch = (async (input: any, init: any) => {
    const url = typeof input === "string" ? input : input.toString();
    calls.push({ url, init });
    return handler(url, init);
  }) as typeof fetch;
  return calls;
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json" },
  });
}

describe("staticToken", () => {
  it("returns the token it was given", async () => {
    assert.equal(await staticToken("abc").get(), "abc");
  });

  it("is not dynamic, so callers know not to retry on 401", () => {
    assert.equal(staticToken("abc").dynamic, false);
  });
});

describe("loginToken", () => {
  it("posts email and password to the service's login path", async () => {
    const calls = stubFetch(() => jsonResponse({ access: "tok-1", refresh: "r-1" }));

    const token = await loginToken(AUTH, 5_000).get();

    assert.equal(token, "tok-1");
    assert.equal(calls.length, 1);
    assert.equal(calls[0].url, "https://auth.example.co/api/v1/auth/login/");
    assert.equal(calls[0].init.method, "POST");
    assert.deepEqual(JSON.parse(String(calls[0].init.body)), {
      email: "svc@example.co",
      password: "secret-value",
    });
  });

  it("tolerates a trailing slash on the auth URL", async () => {
    const calls = stubFetch(() => jsonResponse({ access: "t" }));
    await loginToken({ ...AUTH, authUrl: "https://auth.example.co/" }, 5_000).get();
    assert.equal(calls[0].url, "https://auth.example.co/api/v1/auth/login/");
  });

  it("caches the token so repeated calls do not re-login", async () => {
    const calls = stubFetch(() => jsonResponse({ access: "tok-1" }));
    const p = loginToken(AUTH, 5_000);

    await p.get();
    await p.get();
    await p.get();

    assert.equal(calls.length, 1, "expected exactly one login");
  });

  it("shares one in-flight login between concurrent callers", async () => {
    // A burst of parallel tool calls must not stampede the auth service.
    const calls = stubFetch(() => jsonResponse({ access: "tok-1" }));
    const p = loginToken(AUTH, 5_000);

    const results = await Promise.all([p.get(), p.get(), p.get(), p.get()]);

    assert.equal(calls.length, 1, "expected concurrent callers to share one login");
    assert.deepEqual(results, ["tok-1", "tok-1", "tok-1", "tok-1"]);
  });

  it("re-logs in after invalidate, returning the new token", async () => {
    let n = 0;
    const calls = stubFetch(() => jsonResponse({ access: `tok-${++n}` }));
    const p = loginToken(AUTH, 5_000);

    assert.equal(await p.get(), "tok-1");
    p.invalidate();
    assert.equal(await p.get(), "tok-2");
    assert.equal(calls.length, 2);
  });

  it("reports rejected credentials without echoing the password", async () => {
    stubFetch(() => jsonResponse({ detail: "no active account", password: "secret-value" }, 401));

    await assert.rejects(
      () => loginToken(AUTH, 5_000).get(),
      (err: Error) => {
        assert.match(err.message, /rejected the credentials/i);
        assert.match(err.message, /SEABAAS_AUTH_EMAIL/);
        assert.ok(!err.message.includes("secret-value"), "password leaked into the error");
        return true;
      },
    );
  });

  it("surfaces a server error with its status", async () => {
    stubFetch(() => new Response("upstream exploded", { status: 502, statusText: "Bad Gateway" }));
    await assert.rejects(() => loginToken(AUTH, 5_000).get(), /502/);
  });

  it("reports a response with no access token", async () => {
    stubFetch(() => jsonResponse({ refresh: "r-1" }));
    await assert.rejects(() => loginToken(AUTH, 5_000).get(), /no "access" token/);
  });

  it("reports a non-JSON response", async () => {
    stubFetch(() => new Response("<html>login page</html>", {
      status: 200, headers: { "content-type": "text/html" },
    }));
    await assert.rejects(() => loginToken(AUTH, 5_000).get(), /non-JSON/);
  });

  it("reports an unreachable auth service", async () => {
    globalThis.fetch = (async () => {
      throw new TypeError("fetch failed");
    }) as typeof fetch;

    await assert.rejects(() => loginToken(AUTH, 5_000).get(), /Could not reach the auth service/);
  });

  it("does not cache a failed login", async () => {
    let attempt = 0;
    stubFetch(() => (++attempt === 1 ? jsonResponse({}, 500) : jsonResponse({ access: "tok-ok" })));
    const p = loginToken(AUTH, 5_000);

    await assert.rejects(() => p.get());
    assert.equal(await p.get(), "tok-ok", "a failed login must not poison the cache");
  });
});
