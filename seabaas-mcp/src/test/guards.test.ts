/**
 * Guardrail tests.
 *
 * These cover the refusal logic that stops an agent destroying data in a shared
 * environment. The two SubPortfolio/CustomerPortfolioRequest cases below are
 * regression anchors: each corresponds to a real route in this API that a
 * simpler implementation would have missed.
 */

import assert from "node:assert/strict";
import { describe, it } from "node:test";

import { checkRequestAllowed, loadConfig, type Config } from "../config.js";

/** A config with both guards active, as they are by default. */
function guardedConfig(overrides: Partial<Config> = {}): Config {
  return {
    baseUrl: "http://localhost:5247",
    token: "test-token",
    auth: null,
    allowedHosts: ["localhost"],
    deniedPathPatterns: [/\/eod\//i, /settlement/i, /snapshot-and-freeze/i],
    denyDestructive: true,
    timeoutMs: 30_000,
    maxResponseChars: 20_000,
    fixture: null,
    ...overrides,
  };
}

describe("checkRequestAllowed — destructive requests", () => {
  it("refuses DELETE /Booking/deleteall", () => {
    const reason = checkRequestAllowed(guardedConfig(), "DELETE", "/v1.0/Booking/deleteall");
    assert.match(reason ?? "", /destructive/i);
  });

  it("refuses a DELETE whose path has no delete keyword", () => {
    // SubPortfolioController.cs:85 is [HttpDelete("{id}")] — a path-only
    // pattern would let this through.
    const reason = checkRequestAllowed(guardedConfig(), "DELETE", "/v1.0/SubPortfolio/abc-123");
    assert.match(reason ?? "", /destructive/i);
  });

  it("refuses a PUT that deletes", () => {
    // CustomerPortfolioRequestController.cs:62 is [HttpPut("delete/{id}")] — a
    // verb-only check would let this through.
    const reason = checkRequestAllowed(
      guardedConfig(),
      "PUT",
      "/v1.0/CustomerPortfolioRequest/delete/abc-123",
    );
    assert.match(reason ?? "", /destructive/i);
  });

  it("refuses regardless of verb casing", () => {
    assert.ok(checkRequestAllowed(guardedConfig(), "delete", "/v1.0/SubPortfolio/x"));
  });

  it("names the verb and path in the refusal so the caller can act on it", () => {
    const reason = checkRequestAllowed(guardedConfig(), "DELETE", "/v1.0/Booking/deleteall") ?? "";
    assert.match(reason, /DELETE/);
    assert.match(reason, /deleteall/);
    assert.match(reason, /SEABAAS_ALLOW_DESTRUCTIVE/);
  });

  it("allows reads and list queries", () => {
    const cfg = guardedConfig();
    assert.equal(checkRequestAllowed(cfg, "GET", "/v1.0/Booking/stats"), null);
    assert.equal(checkRequestAllowed(cfg, "POST", "/v1.0/Booking"), null);
    assert.equal(checkRequestAllowed(cfg, "POST", "/v1.0/Calculate/all-bond-calc"), null);
  });

  it("does not refuse paths that merely contain the substring 'delete'", () => {
    // "undeleted" and "delete-history" are not delete operations; the patterns
    // are anchored on path segments to avoid over-blocking reads.
    const cfg = guardedConfig();
    assert.equal(checkRequestAllowed(cfg, "GET", "/v1.0/Booking/undeleted"), null);
  });

  it("permits destructive requests once the guard is lifted", () => {
    const cfg = guardedConfig({ denyDestructive: false });
    assert.equal(checkRequestAllowed(cfg, "DELETE", "/v1.0/Booking/deleteall"), null);
  });
});

describe("checkRequestAllowed — EOD and settlement", () => {
  it("refuses snapshot-and-freeze", () => {
    const reason = checkRequestAllowed(
      guardedConfig(),
      "POST",
      "/v1.0/Eod/securities-snapshot-and-freeze",
    );
    assert.match(reason ?? "", /EOD \/ settlement/i);
  });

  it("refuses settlement endpoints", () => {
    assert.ok(
      checkRequestAllowed(guardedConfig(), "POST", "/v1.0/Eod/securities-settlement-and-eir-recompute"),
    );
  });

  it("reports the EOD reason, not the destructive one, when both could apply", () => {
    // EOD is checked first; the message should explain GL entries.
    const reason = checkRequestAllowed(guardedConfig(), "DELETE", "/v1.0/Eod/something") ?? "";
    assert.match(reason, /GL entries/);
  });

  it("permits EOD once its denylist is empty", () => {
    const cfg = guardedConfig({ deniedPathPatterns: [] });
    assert.equal(
      checkRequestAllowed(cfg, "POST", "/v1.0/Eod/securities-snapshot-and-freeze"),
      null,
    );
  });
});

describe("loadConfig — host allowlist", () => {
  /** loadConfig reads process.env, so each case restores it. */
  function withEnv<T>(vars: Record<string, string | undefined>, fn: () => T): T {
    const saved = { ...process.env };
    try {
      for (const [k, v] of Object.entries(vars)) {
        if (v === undefined) delete process.env[k];
        else process.env[k] = v;
      }
      return fn();
    } finally {
      process.env = saved;
    }
  }

  const CLEAN = {
    SEABAAS_BASE_URL: undefined,
    SEABAAS_ALLOWED_HOSTS: undefined,
    SEABAAS_ALLOW_DB_RESET: undefined,
    SEABAAS_FIXTURE_DB: undefined,
    SEABAAS_SCHEMA_SCRIPT: undefined,
    SEABAAS_ALLOW_DESTRUCTIVE: undefined,
  };

  it("defaults to localhost", () => {
    withEnv(CLEAN, () => {
      const cfg = loadConfig();
      assert.equal(cfg.baseUrl, "http://localhost:5247");
      assert.ok(cfg.allowedHosts.includes("localhost"));
    });
  });

  it("refuses a production host that is not allowlisted", () => {
    withEnv({ ...CLEAN, SEABAAS_BASE_URL: "https://securities.prod.example.co" }, () => {
      assert.throws(() => loadConfig(), /not in the allowlist/i);
    });
  });

  it("accepts a non-local host only when explicitly allowlisted", () => {
    withEnv(
      {
        ...CLEAN,
        SEABAAS_BASE_URL: "https://staging.example.co",
        SEABAAS_ALLOWED_HOSTS: "staging.example.co",
      },
      () => {
        assert.equal(loadConfig().baseUrl, "https://staging.example.co");
      },
    );
  });

  it("guards destructive requests by default and lifts them on request", () => {
    withEnv(CLEAN, () => assert.equal(loadConfig().denyDestructive, true));
    withEnv({ ...CLEAN, SEABAAS_ALLOW_DESTRUCTIVE: "true" }, () =>
      assert.equal(loadConfig().denyDestructive, false),
    );
  });

  it("treats any value other than 'true' as not enabling destructive requests", () => {
    withEnv({ ...CLEAN, SEABAAS_ALLOW_DESTRUCTIVE: "1" }, () =>
      assert.equal(loadConfig().denyDestructive, true),
    );
  });
});

describe("loadConfig — fixture database name guard", () => {
  function withResetEnv<T>(database: string | undefined, fn: () => T): T {
    const saved = { ...process.env };
    try {
      process.env.SEABAAS_ALLOW_DB_RESET = "true";
      process.env.SEABAAS_SCHEMA_SCRIPT = "/tmp/000_baseline_schema.sql";
      delete process.env.SEABAAS_BASE_URL;
      if (database === undefined) delete process.env.SEABAAS_FIXTURE_DB;
      else process.env.SEABAAS_FIXTURE_DB = database;
      return fn();
    } finally {
      process.env = saved;
    }
  }

  it("is disabled unless explicitly opted into", () => {
    const saved = { ...process.env };
    try {
      delete process.env.SEABAAS_ALLOW_DB_RESET;
      delete process.env.SEABAAS_BASE_URL;
      assert.equal(loadConfig().fixture, null);
    } finally {
      process.env = saved;
    }
  });

  it("refuses a production-looking database name", () => {
    withResetEnv("securities_production", () => {
      assert.throws(() => loadConfig(), /must contain/i);
    });
  });

  it("refuses the bare name of a real database", () => {
    withResetEnv("InvestmentSecurityDB", () => {
      assert.throws(() => loadConfig(), /must contain/i);
    });
  });

  it("accepts names marked as disposable", () => {
    for (const name of ["seabaas_test", "tmp_db", "ci_run", "my_scratch", "fixture_db"]) {
      withResetEnv(name, () => {
        assert.equal(loadConfig().fixture?.database, name, `expected ${name} to be accepted`);
      });
    }
  });

  it("requires a database name when reset is enabled", () => {
    withResetEnv(undefined, () => {
      assert.throws(() => loadConfig(), /requires SEABAAS_FIXTURE_DB/i);
    });
  });

  it("requires a schema script when reset is enabled", () => {
    const saved = { ...process.env };
    try {
      process.env.SEABAAS_ALLOW_DB_RESET = "true";
      process.env.SEABAAS_FIXTURE_DB = "seabaas_test";
      delete process.env.SEABAAS_SCHEMA_SCRIPT;
      delete process.env.SEABAAS_BASE_URL;
      assert.throws(() => loadConfig(), /requires SEABAAS_SCHEMA_SCRIPT/i);
    } finally {
      process.env = saved;
    }
  });
});

describe("loadConfig — auth settings", () => {
  function withEnv<T>(vars: Record<string, string | undefined>, fn: () => T): T {
    const saved = { ...process.env };
    try {
      for (const [k, v] of Object.entries(vars)) {
        if (v === undefined) delete process.env[k];
        else process.env[k] = v;
      }
      return fn();
    } finally {
      process.env = saved;
    }
  }

  const BASE = {
    SEABAAS_BASE_URL: undefined,
    SEABAAS_TOKEN: undefined,
    SEABAAS_AUTH_URL: undefined,
    SEABAAS_AUTH_EMAIL: undefined,
    SEABAAS_AUTH_PASSWORD: undefined,
    SEABAAS_ALLOW_DB_RESET: undefined,
  };

  it("defaults to a static token with no auth settings", () => {
    withEnv(BASE, () => {
      const cfg = loadConfig();
      assert.equal(cfg.auth, null);
      assert.equal(cfg.token, "dev-token");
    });
  });

  it("accepts the full credential trio", () => {
    withEnv(
      {
        ...BASE,
        SEABAAS_AUTH_URL: "https://auth.example.co",
        SEABAAS_AUTH_EMAIL: "svc@example.co",
        SEABAAS_AUTH_PASSWORD: "pw",
      },
      () => {
        const cfg = loadConfig();
        assert.equal(cfg.auth?.email, "svc@example.co");
        assert.equal(cfg.token, "", "static token must not be used alongside credentials");
      },
    );
  });

  it("rejects a partial credential set rather than silently ignoring it", () => {
    withEnv(
      { ...BASE, SEABAAS_AUTH_URL: "https://auth.example.co", SEABAAS_AUTH_EMAIL: "svc@example.co" },
      () => assert.throws(() => loadConfig(), /SEABAAS_AUTH_PASSWORD/),
    );
  });

  it("rejects a static token and credentials together as ambiguous", () => {
    withEnv(
      {
        ...BASE,
        SEABAAS_TOKEN: "fixed",
        SEABAAS_AUTH_URL: "https://auth.example.co",
        SEABAAS_AUTH_EMAIL: "svc@example.co",
        SEABAAS_AUTH_PASSWORD: "pw",
      },
      () => assert.throws(() => loadConfig(), /not both/i),
    );
  });

  it("rejects a malformed auth URL", () => {
    withEnv(
      {
        ...BASE,
        SEABAAS_AUTH_URL: "not-a-url",
        SEABAAS_AUTH_EMAIL: "svc@example.co",
        SEABAAS_AUTH_PASSWORD: "pw",
      },
      () => assert.throws(() => loadConfig(), /not a valid URL/),
    );
  });
});
