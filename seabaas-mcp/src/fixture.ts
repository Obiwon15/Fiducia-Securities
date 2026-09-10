/**
 * Database reset for repeatable agent test runs.
 *
 * Drops and recreates the fixture database, then applies the baseline schema
 * script. This exists because the migration chain cannot build a database from
 * scratch — see Infrastructure/Scripts/README.md.
 *
 * Every safety check lives here rather than in the tool handler, so there is
 * one place to audit.
 */

import { execFile } from "node:child_process";
import { access, readFile } from "node:fs/promises";
import { promisify } from "node:util";

import type { FixtureConfig } from "./config.js";

const run = promisify(execFile);

/** Postgres identifiers are quoted, never interpolated raw. */
function quoteIdent(name: string): string {
  if (!/^[A-Za-z0-9_]+$/.test(name)) {
    throw new Error(
      `Refusing to act on database name "${name}": only letters, digits and underscore are allowed.`,
    );
  }
  return `"${name}"`;
}

function pgEnv(cfg: FixtureConfig): NodeJS.ProcessEnv {
  return {
    ...process.env,
    PGHOST: cfg.host,
    PGPORT: cfg.port,
    ...(cfg.user ? { PGUSER: cfg.user } : {}),
    ...(cfg.password ? { PGPASSWORD: cfg.password } : {}),
    // Homebrew Postgres commonly rejects the default GSSAPI negotiation.
    PGGSSENCMODE: "disable",
  };
}

async function psql(cfg: FixtureConfig, db: string, args: string[]): Promise<string> {
  const { stdout } = await run(
    "psql",
    ["-d", db, "-v", "ON_ERROR_STOP=1", "-qtA", ...args],
    { env: pgEnv(cfg), maxBuffer: 32 * 1024 * 1024 },
  );
  return stdout;
}

export interface ResetReport {
  database: string;
  tableCount: number;
  migrationsRecorded: number;
  droppedExisting: boolean;
  elapsedMs: number;
}

export async function resetFixture(cfg: FixtureConfig): Promise<ResetReport> {
  const started = Date.now();
  const ident = quoteIdent(cfg.database);

  // The schema script must exist and be the real baseline, not an arbitrary
  // file: this process runs it with psql, so it is executed as SQL.
  try {
    await access(cfg.schemaScript);
  } catch {
    throw new Error(`Schema script not found: ${cfg.schemaScript}`);
  }

  const script = await readFile(cfg.schemaScript, "utf8");
  if (!script.includes("__EFMigrationsHistory")) {
    throw new Error(
      `${cfg.schemaScript} does not look like the baseline schema script ` +
        `(no __EFMigrationsHistory section). Refusing to execute it.`,
    );
  }

  // Connect to the maintenance database; a database cannot be dropped while
  // it is the current connection.
  let existed = false;
  try {
    const found = await psql(cfg, "postgres", [
      "-c",
      `SELECT 1 FROM pg_database WHERE datname = '${cfg.database.replace(/'/g, "''")}'`,
    ]);
    existed = found.trim() === "1";
  } catch (err) {
    throw new Error(
      `Could not reach PostgreSQL at ${cfg.host}:${cfg.port}. ` +
        `(${err instanceof Error ? err.message : String(err)})`,
    );
  }

  if (existed) {
    // An open connection makes DROP fail with a confusing error; say so plainly.
    const conns = await psql(cfg, "postgres", [
      "-c",
      `SELECT count(*) FROM pg_stat_activity WHERE datname = '${cfg.database.replace(/'/g, "''")}' AND pid <> pg_backend_pid()`,
    ]);
    if (Number(conns.trim()) > 0) {
      throw new Error(
        `${conns.trim()} open connection(s) to "${cfg.database}". Stop the API ` +
          `(or anything else connected) before resetting, then retry.`,
      );
    }
    await psql(cfg, "postgres", ["-c", `DROP DATABASE ${ident}`]);
  }

  await psql(cfg, "postgres", ["-c", `CREATE DATABASE ${ident}`]);

  try {
    await psql(cfg, cfg.database, ["-f", cfg.schemaScript]);
  } catch (err) {
    const msg = err instanceof Error ? err.message : String(err);
    throw new Error(`Schema script failed against "${cfg.database}": ${msg}`);
  }

  const tableCount = Number(
    (
      await psql(cfg, cfg.database, [
        "-c",
        "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'",
      ])
    ).trim(),
  );

  const migrationsRecorded = Number(
    (await psql(cfg, cfg.database, ["-c", 'SELECT count(*) FROM "__EFMigrationsHistory"'])).trim(),
  );

  return {
    database: cfg.database,
    tableCount,
    migrationsRecorded,
    droppedExisting: existed,
    elapsedMs: Date.now() - started,
  };
}
