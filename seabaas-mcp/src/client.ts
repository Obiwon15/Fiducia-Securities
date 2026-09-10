/**
 * Thin HTTP client for the Securities Management API.
 *
 * Injects the bearer token from the environment so it never passes through
 * agent context, and re-checks the host allowlist on every call.
 */

import { checkRequestAllowed, type Config } from "./config.js";
import type { TokenProvider } from "./auth.js";

export interface CallResult {
  status: number;
  statusText: string;
  durationMs: number;
  body: unknown;
  truncated: boolean;
  /** True when a 401 triggered a re-login and the request was retried. */
  reauthenticated: boolean;
}

export async function callApi(
  cfg: Config,
  tokens: TokenProvider,
  opts: {
    method: string;
    path: string;
    query?: Record<string, string | number | boolean>;
    body?: unknown;
  },
): Promise<CallResult> {
  const denial = checkRequestAllowed(cfg, opts.method, opts.path);
  if (denial) throw new Error(denial);

  const url = new URL(cfg.baseUrl + (opts.path.startsWith("/") ? opts.path : `/${opts.path}`));

  // Re-check after URL construction: a path containing "//host" or an absolute
  // URL could otherwise redirect the request off the allowlisted host.
  if (!cfg.allowedHosts.includes(url.hostname.toLowerCase())) {
    throw new Error(
      `Refused: resolved host "${url.hostname}" is not in the allowlist (${cfg.allowedHosts.join(", ")}).`,
    );
  }

  for (const [key, value] of Object.entries(opts.query ?? {})) {
    url.searchParams.set(key, String(value));
  }

  const hasBody = opts.body !== undefined && opts.body !== null;

  async function send(token: string): Promise<Response> {
    const headers: Record<string, string> = {
      Authorization: token.toLowerCase().startsWith("bearer ") ? token : `Bearer ${token}`,
      Accept: "application/json",
    };
    if (hasBody) headers["Content-Type"] = "application/json";

    try {
      return await fetch(url, {
        method: opts.method.toUpperCase(),
        headers,
        body: hasBody ? JSON.stringify(opts.body) : undefined,
        // Do not follow redirects: a redirect could leave the allowlisted host
        // and carry the Authorization header with it.
        redirect: "manual",
        signal: AbortSignal.timeout(cfg.timeoutMs),
      });
    } catch (err) {
      const msg = err instanceof Error ? err.message : String(err);
      throw new Error(`Request to ${opts.method} ${url.pathname} failed: ${msg}`);
    }
  }

  const started = Date.now();
  let res = await send(await tokens.get());

  // A held token expires eventually. Re-authenticate once and retry, so an
  // agent sees the real result rather than an unexplained 401. Only worth
  // doing when tokens are fetched: a static one would fail identically.
  let reauthenticated = false;
  if (res.status === 401 && tokens.dynamic) {
    tokens.invalidate();
    res = await send(await tokens.get());
    reauthenticated = true;
  }

  const durationMs = Date.now() - started;
  const raw = await res.text();

  let body: unknown = raw;
  const contentType = res.headers.get("content-type") ?? "";
  if (contentType.includes("json") && raw) {
    try {
      body = JSON.parse(raw);
    } catch {
      // Leave as text; a parse failure is itself useful signal for a tester.
    }
  }

  // Cap the payload: some list endpoints return very large pages, and an
  // oversized result would crowd out the agent's context.
  let truncated = false;
  const serialized = typeof body === "string" ? body : JSON.stringify(body);
  if (serialized && serialized.length > cfg.maxResponseChars) {
    truncated = true;
    body = serialized.slice(0, cfg.maxResponseChars);
  }

  return {
    status: res.status,
    statusText: res.statusText,
    durationMs,
    body,
    truncated,
    reauthenticated,
  };
}
