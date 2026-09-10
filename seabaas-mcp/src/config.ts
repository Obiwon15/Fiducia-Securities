/**
 * Configuration is read from the environment only.
 *
 * Credentials are deliberately never accepted as tool arguments: that would put
 * the token into the calling agent's context (and its transcript). The agent
 * names an endpoint; this process decides what to send.
 */

export interface Config {
  baseUrl: string;
  /** Static token; empty when credentials are supplied instead. */
  token: string;
  /** Login credentials; null when a static token is used. */
  auth: AuthSettings | null;
  /** Hosts this server is permitted to talk to. */
  allowedHosts: string[];
  /** Endpoints matching these patterns are refused. */
  deniedPathPatterns: RegExp[];
  /** Destructive endpoints (DELETE verb, or delete-shaped paths) are refused. */
  denyDestructive: boolean;
  timeoutMs: number;
  maxResponseChars: number;
  /** Database reset settings; null when reset_fixture is not enabled. */
  fixture: FixtureConfig | null;
}

export interface AuthSettings {
  authUrl: string;
  email: string;
  password: string;
}

export interface FixtureConfig {
  /** Database that reset_fixture is permitted to drop and recreate. */
  database: string;
  host: string;
  port: string;
  user: string;
  password: string;
  /** Absolute path to the baseline bootstrap SQL. */
  schemaScript: string;
}

/**
 * Endpoints refused by default. These write GL entries, freeze accounting
 * state, or run irreversible batch processing, so an agent exploring the API
 * should not be able to reach them by accident.
 *
 * Set SEABAAS_ALLOW_EOD=true to lift this.
 */
const EOD_DENY_PATTERNS: RegExp[] = [
  /\/eod\//i,
  /settlement/i,
  /snapshot-and-freeze/i,
  /oci-recycling/i,
  /maturity-processing/i,
  /mark-to-market-revaluation/i,
  /coupon-payment/i,
  /coupon-accrual/i,
];

/**
 * Delete-shaped paths on verbs other than DELETE.
 *
 * Matching on the verb alone is not enough: this API has a PUT whose route is
 * "delete/{id}" and which really does delete. Conversely, a path check alone is
 * not enough either, because SubPortfolio's delete route is bare "{id}" with no
 * keyword in it — which is why the DELETE verb itself is treated as
 * destructive.
 *
 * Set SEABAAS_ALLOW_DESTRUCTIVE=true to lift this.
 */
const DESTRUCTIVE_PATH_PATTERNS: RegExp[] = [
  /\/delete(all|-request)?(\/|$)/i,
  /\/(remove|purge|clear|wipe|truncate)(\/|$)/i,
];

function parseHostList(raw: string | undefined, fallback: string[]): string[] {
  if (!raw?.trim()) return fallback;
  return raw
    .split(",")
    .map((h) => h.trim().toLowerCase())
    .filter(Boolean);
}

/**
 * A database this tool may destroy must *look* disposable. Requiring an
 * explicit marker in the name means a mistyped or inherited environment
 * variable cannot point the drop at a real database.
 */
const DISPOSABLE_NAME = /(test|tmp|temp|scratch|fixture|_ci|ci_|dev_local)/i;

function loadFixtureConfig(): FixtureConfig | null {
  if (process.env.SEABAAS_ALLOW_DB_RESET !== "true") return null;

  const database = process.env.SEABAAS_FIXTURE_DB?.trim();
  if (!database) {
    throw new Error(
      "SEABAAS_ALLOW_DB_RESET=true requires SEABAAS_FIXTURE_DB to name the database to reset.",
    );
  }

  if (!DISPOSABLE_NAME.test(database)) {
    throw new Error(
      `Refusing to enable reset_fixture for database "${database}": the name must contain ` +
        `one of test/tmp/temp/scratch/fixture/_ci/ci_/dev_local, so a disposable database ` +
        `cannot be confused with a real one.`,
    );
  }

  const schemaScript = process.env.SEABAAS_SCHEMA_SCRIPT?.trim();
  if (!schemaScript) {
    throw new Error(
      "SEABAAS_ALLOW_DB_RESET=true requires SEABAAS_SCHEMA_SCRIPT to point at " +
        "Scripts/000_baseline_schema.sql.",
    );
  }

  return {
    database,
    host: process.env.SEABAAS_DB_HOST ?? "localhost",
    port: process.env.SEABAAS_DB_PORT ?? "5432",
    user: process.env.SEABAAS_DB_USER ?? "",
    password: process.env.SEABAAS_DB_PASSWORD ?? "",
    schemaScript,
  };
}

/**
 * Login credentials, when the server should fetch its own token.
 *
 * A remote environment runs a RELEASE build and validates tokens against the
 * real auth service, so a static token expires and every later call 401s.
 */
function loadAuthSettings(): AuthSettings | null {
  const authUrl = process.env.SEABAAS_AUTH_URL?.trim();
  const email = process.env.SEABAAS_AUTH_EMAIL?.trim();
  const password = process.env.SEABAAS_AUTH_PASSWORD;

  if (!authUrl && !email && !password) return null;

  const missing = [
    !authUrl && "SEABAAS_AUTH_URL",
    !email && "SEABAAS_AUTH_EMAIL",
    !password && "SEABAAS_AUTH_PASSWORD",
  ].filter(Boolean);

  if (missing.length) {
    throw new Error(
      `Incomplete auth configuration: ${missing.join(", ")} not set. ` +
        `Set all three to have the server log in, or none to use SEABAAS_TOKEN.`,
    );
  }

  try {
    new URL(authUrl!);
  } catch {
    throw new Error(`SEABAAS_AUTH_URL is not a valid URL: ${authUrl}`);
  }

  return { authUrl: authUrl!, email: email!, password: password! };
}

export function loadConfig(): Config {
  const baseUrl = (process.env.SEABAAS_BASE_URL ?? "http://localhost:5247").replace(/\/+$/, "");

  let parsed: URL;
  try {
    parsed = new URL(baseUrl);
  } catch {
    throw new Error(`SEABAAS_BASE_URL is not a valid URL: ${baseUrl}`);
  }

  // Default allowlist is localhost only. Staging hosts must be opted into
  // explicitly so that a stray base URL cannot silently point at production.
  const allowedHosts = parseHostList(process.env.SEABAAS_ALLOWED_HOSTS, [
    "localhost",
    "127.0.0.1",
    "[::1]",
  ]);

  if (!allowedHosts.includes(parsed.hostname.toLowerCase())) {
    throw new Error(
      `Refusing to start: host "${parsed.hostname}" is not in the allowlist ` +
        `(${allowedHosts.join(", ")}). Set SEABAAS_ALLOWED_HOSTS to permit it.`,
    );
  }

  const allowEod = process.env.SEABAAS_ALLOW_EOD === "true";
  const auth = loadAuthSettings();
  const staticTok = process.env.SEABAAS_TOKEN;

  // Both would be ambiguous about which wins; make the caller choose.
  if (auth && staticTok) {
    throw new Error(
      "Both SEABAAS_TOKEN and SEABAAS_AUTH_* are set. Use SEABAAS_TOKEN for a fixed " +
        "token, or the SEABAAS_AUTH_* trio to have the server log in — not both.",
    );
  }

  return {
    baseUrl,
    token: auth ? "" : (staticTok ?? "dev-token"),
    auth,
    allowedHosts,
    deniedPathPatterns: allowEod ? [] : EOD_DENY_PATTERNS,
    timeoutMs: Number(process.env.SEABAAS_TIMEOUT_MS ?? 30_000),
    maxResponseChars: Number(process.env.SEABAAS_MAX_RESPONSE_CHARS ?? 20_000),
    denyDestructive: process.env.SEABAAS_ALLOW_DESTRUCTIVE !== "true",
    fixture: loadFixtureConfig(),
  };
}

/**
 * Returns a refusal reason, or null when the request is permitted.
 *
 * `method` matters: the DELETE verb is refused regardless of path, because not
 * every delete route names itself.
 */
export function checkRequestAllowed(
  cfg: Config,
  method: string,
  path: string,
): string | null {
  for (const pattern of cfg.deniedPathPatterns) {
    if (pattern.test(path)) {
      return (
        `Refused: "${path}" looks like an EOD / settlement operation, which writes ` +
        `GL entries and freezes accounting state. Set SEABAAS_ALLOW_EOD=true on the ` +
        `MCP server to permit these, and only against a disposable database.`
      );
    }
  }

  if (cfg.denyDestructive) {
    const verb = method.toUpperCase();
    const destructive =
      verb === "DELETE" || DESTRUCTIVE_PATH_PATTERNS.some((p) => p.test(path));

    if (destructive) {
      return (
        `Refused: ${verb} "${path}" is a destructive operation and would remove ` +
        `records permanently. Set SEABAAS_ALLOW_DESTRUCTIVE=true on the MCP server ` +
        `to permit these, and only against a disposable database.`
      );
    }
  }

  return null;
}
