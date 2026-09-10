/**
 * Token acquisition and refresh.
 *
 * A remote environment runs a RELEASE build, so AuthMiddleware validates the
 * bearer token against the real auth service rather than accepting the DEBUG
 * demo token. Tokens expire, and a stale one turns every call into a 401 that
 * an agent cannot diagnose. This module logs in on demand and re-logs in once
 * when a request comes back unauthorised.
 *
 * The login contract matches the service's own LoginService:
 *   POST {authUrl}/api/v1/auth/login/  {email, password} -> {access, refresh}
 */

export interface AuthConfig {
  /** Base URL of the auth service, e.g. https://retailcore-auth-api.dev.bepeerless.co */
  authUrl: string;
  email: string;
  password: string;
}

export interface TokenProvider {
  /** Current bearer token, logging in if none is held. */
  get(): Promise<string>;
  /** Discard the held token so the next get() re-authenticates. */
  invalidate(): void;
  /** True when tokens are fetched rather than supplied statically. */
  readonly dynamic: boolean;
}

/** A fixed token from the environment; never refreshed. */
export function staticToken(token: string): TokenProvider {
  return {
    get: async () => token,
    invalidate: () => {},
    dynamic: false,
  };
}

/**
 * Logs in against the auth service and caches the access token.
 *
 * Concurrent callers share one in-flight login rather than each issuing their
 * own, so a burst of parallel tool calls cannot stampede the auth service.
 */
export function loginToken(cfg: AuthConfig, timeoutMs: number): TokenProvider {
  let cached: string | null = null;
  let inFlight: Promise<string> | null = null;

  async function login(): Promise<string> {
    const url = `${cfg.authUrl.replace(/\/+$/, "")}/api/v1/auth/login/`;

    let res: Response;
    try {
      res = await fetch(url, {
        method: "POST",
        headers: { "Content-Type": "application/json", Accept: "application/json" },
        body: JSON.stringify({ email: cfg.email, password: cfg.password }),
        redirect: "manual",
        signal: AbortSignal.timeout(timeoutMs),
      });
    } catch (err) {
      throw new Error(
        `Could not reach the auth service at ${url}. ` +
          `(${err instanceof Error ? err.message : String(err)})`,
      );
    }

    if (res.status === 401 || res.status === 400) {
      // Never echo the password, and do not include the response body: it may
      // repeat submitted credentials back.
      throw new Error(
        `Auth service rejected the credentials for ${cfg.email} (HTTP ${res.status}). ` +
          `Check SEABAAS_AUTH_EMAIL and SEABAAS_AUTH_PASSWORD.`,
      );
    }

    if (!res.ok) {
      throw new Error(`Auth service returned HTTP ${res.status} ${res.statusText} for ${url}.`);
    }

    let body: unknown;
    try {
      body = await res.json();
    } catch {
      throw new Error(`Auth service returned a non-JSON response from ${url}.`);
    }

    const access = (body as { access?: unknown })?.access;
    if (typeof access !== "string" || !access) {
      throw new Error(
        `Auth service response from ${url} contained no "access" token. ` +
          `Expected {access, refresh}.`,
      );
    }

    return access;
  }

  return {
    dynamic: true,

    async get(): Promise<string> {
      if (cached) return cached;
      if (inFlight) return inFlight;

      inFlight = login()
        .then((token) => {
          cached = token;
          return token;
        })
        .finally(() => {
          inFlight = null;
        });

      return inFlight;
    },

    invalidate(): void {
      cached = null;
    },
  };
}
