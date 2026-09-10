#!/usr/bin/env node
/**
 * MCP server exposing the Securities Management API for agent-driven testing.
 *
 * Three tools rather than one-per-endpoint: the API has ~172 endpoints, and
 * registering them individually would consume a large share of the calling
 * agent's context before it did any work. Discovery is progressive instead —
 * list_endpoints narrows, describe_endpoint fetches one schema, call_endpoint
 * executes.
 */

import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

import { loadConfig, type Config } from "./config.js";
import { callApi } from "./client.js";
import { buildPath, loadApiIndex, resolveSchema, type ApiIndex } from "./openapi.js";
import { resetFixture } from "./fixture.js";
import { loginToken, staticToken, type TokenProvider } from "./auth.js";

let cfg: Config;
let tokens: TokenProvider;
let indexPromise: Promise<ApiIndex> | null = null;

/** The Swagger doc is fetched once and reused; refresh=true re-reads it. */
function getIndex(refresh = false): Promise<ApiIndex> {
  if (refresh || !indexPromise) indexPromise = loadApiIndex(cfg);
  return indexPromise;
}

function text(value: string) {
  return { content: [{ type: "text" as const, text: value }] };
}

function errorText(value: string) {
  return { content: [{ type: "text" as const, text: value }], isError: true };
}

const server = new McpServer({ name: "seabaas-mcp", version: "0.1.0" });

// ── list_endpoints ───────────────────────────────────────────────────────────
server.registerTool(
  "list_endpoints",
  {
    title: "List API endpoints",
    description:
      "Search the Securities Management API's endpoints. Returns method, path and summary " +
      "only — call describe_endpoint for request schemas. Filter by `search` (matches path " +
      "or summary) or `controller` (e.g. Booking, Calculate, Eod) to keep results small. " +
      "Start here when you do not already know the exact path.",
    inputSchema: {
      search: z.string().optional().describe("Substring matched against path and summary"),
      controller: z.string().optional().describe("Restrict to one controller, e.g. 'Calculate'"),
      method: z.string().optional().describe("Restrict to one HTTP verb, e.g. 'POST'"),
      limit: z.number().int().min(1).max(200).default(50),
      refresh: z.boolean().default(false).describe("Re-read the Swagger document"),
    },
  },
  async ({ search, controller, method, limit, refresh }) => {
    const idx = await getIndex(refresh);

    let matches = idx.endpoints;
    if (controller) {
      const needle = controller.toLowerCase();
      matches = matches.filter((e) => e.controller.toLowerCase() === needle);
    }
    if (method) {
      const needle = method.toUpperCase();
      matches = matches.filter((e) => e.method === needle);
    }
    if (search) {
      const needle = search.toLowerCase();
      matches = matches.filter(
        (e) =>
          e.path.toLowerCase().includes(needle) ||
          (e.summary?.toLowerCase().includes(needle) ?? false),
      );
    }

    const total = matches.length;
    const shown = matches.slice(0, limit);

    if (total === 0) {
      const controllers = [...new Set(idx.endpoints.map((e) => e.controller))].sort();
      return text(
        `No endpoints matched.\n\nAvailable controllers:\n${controllers.join(", ")}`,
      );
    }

    const lines = shown.map((e) => {
      const summary = e.summary ? `  — ${e.summary}` : "";
      return `${e.method.padEnd(6)} ${e.path}${summary}`;
    });

    const footer =
      total > shown.length
        ? `\n\n(${shown.length} of ${total} shown — narrow with search/controller, or raise limit.)`
        : `\n\n(${total} endpoint${total === 1 ? "" : "s"}.)`;

    return text(lines.join("\n") + footer);
  },
);

// ── describe_endpoint ────────────────────────────────────────────────────────
server.registerTool(
  "describe_endpoint",
  {
    title: "Describe one endpoint",
    description:
      "Return the parameters and JSON request-body schema for a single endpoint, so you can " +
      "construct a valid call_endpoint request. Use the exact path returned by list_endpoints " +
      "(including the {version} placeholder if present).",
    inputSchema: {
      path: z.string().describe("Exact path template, e.g. '/v{version}/Calculate/all-bond-calc'"),
      method: z.string().describe("HTTP verb, e.g. 'POST'"),
    },
  },
  async ({ path, method }) => {
    const idx = await getIndex();
    const wanted = method.toUpperCase();

    const endpoint =
      idx.endpoints.find((e) => e.path === path && e.method === wanted) ??
      idx.endpoints.find(
        (e) => e.path.toLowerCase() === path.toLowerCase() && e.method === wanted,
      );

    if (!endpoint) {
      const near = idx.endpoints
        .filter((e) => e.path.toLowerCase().includes(path.toLowerCase().slice(0, 20)))
        .slice(0, 5)
        .map((e) => `${e.method} ${e.path}`);
      return errorText(
        `No such endpoint: ${wanted} ${path}` +
          (near.length ? `\n\nDid you mean:\n${near.join("\n")}` : ""),
      );
    }

    const parts: string[] = [
      `${endpoint.method} ${endpoint.path}`,
      endpoint.summary ? `Summary: ${endpoint.summary}` : "",
      `Controller: ${endpoint.controller}`,
      "",
    ];

    if (endpoint.requiresVersion) {
      parts.push(`Path contains {version} — pass version (default "1.0") to call_endpoint.`, "");
    }

    if (endpoint.params.length) {
      parts.push("Parameters:");
      for (const p of endpoint.params) {
        const req = p.required ? "required" : "optional";
        const desc = p.description ? ` — ${p.description}` : "";
        parts.push(`  ${p.name} (${p.in}, ${p.type}, ${req})${desc}`);
      }
      parts.push("");
    } else {
      parts.push("Parameters: none", "");
    }

    if (endpoint.requestBody) {
      const resolved = resolveSchema(endpoint.requestBody, idx.schemas);
      parts.push("Request body (application/json):", JSON.stringify(resolved, null, 2));
    } else {
      parts.push("Request body: none");
    }

    return text(parts.filter((p) => p !== "").join("\n"));
  },
);

// ── call_endpoint ────────────────────────────────────────────────────────────
server.registerTool(
  "call_endpoint",
  {
    title: "Call an API endpoint",
    description:
      "Execute a request against the Securities Management API and return status, timing and " +
      "response body. Authentication is handled by the server — do not pass tokens. " +
      "EOD/settlement endpoints are refused unless the server was started with " +
      "SEABAAS_ALLOW_EOD=true, because they write GL entries and freeze accounting state. " +
      "Destructive requests (any DELETE, or delete-shaped paths) are refused unless " +
      "SEABAAS_ALLOW_DESTRUCTIVE=true.",
    inputSchema: {
      path: z
        .string()
        .describe("Path template from list_endpoints, e.g. '/v{version}/Booking/add'"),
      method: z.string().describe("HTTP verb, e.g. 'POST'"),
      version: z.string().default("1.0").describe("Substituted for {version} in the path"),
      path_params: z
        .record(z.union([z.string(), z.number()]))
        .optional()
        .describe("Values for {placeholder} segments, e.g. { id: '...' }"),
      query: z
        .record(z.union([z.string(), z.number(), z.boolean()]))
        .optional()
        .describe("Query string parameters"),
      body: z.unknown().optional().describe("JSON request body"),
    },
  },
  async ({ path, method, version, path_params, query, body }) => {
    const built = buildPath(path, version, path_params ?? {});
    if (built.error) return errorText(built.error);

    try {
      const result = await callApi(cfg, tokens, {
        method,
        path: built.path,
        query,
        body,
      });

      const rendered =
        typeof result.body === "string" ? result.body : JSON.stringify(result.body, null, 2);

      const header =
        `${method.toUpperCase()} ${built.path} → ${result.status} ${result.statusText} ` +
        `(${result.durationMs}ms)`;

      const notes = [
        result.reauthenticated ? "[token had expired; re-authenticated and retried]" : "",
        result.truncated
          ? "[response truncated — raise SEABAAS_MAX_RESPONSE_CHARS or narrow the query]"
          : "",
      ].filter(Boolean);
      const note = notes.length ? `\n\n${notes.join("\n")}` : "";

      return text(`${header}\n\n${rendered || "(empty body)"}${note}`);
    } catch (err) {
      return errorText(err instanceof Error ? err.message : String(err));
    }
  },
);

// ── reset_fixture ────────────────────────────────────────────────────────────
// Registered only when explicitly enabled: it destroys data.
function registerResetFixture() {
  if (!cfg.fixture) return;
  {
  server.registerTool(
    "reset_fixture",
    {
      title: "Reset the test database",
      description:
        `Drop and recreate the "${cfg.fixture.database}" test database, then apply the baseline ` +
        "schema, giving a clean empty database for a repeatable test run. Requires the API to be " +
        "stopped (it holds open connections). All data in that database is destroyed — this is " +
        "not reversible. Only ever call this when the user has asked for a reset.",
      inputSchema: {
        confirm: z
          .literal(true)
          .describe("Must be true. Acknowledges that all data in the test database is destroyed."),
      },
    },
    async ({ confirm }) => {
      if (confirm !== true) return errorText("reset_fixture requires confirm: true.");

      try {
        const r = await resetFixture(cfg.fixture!);
        // The Swagger doc is unaffected by a data reset, but re-read it so a
        // schema-affecting change cannot leave a stale index behind.
        indexPromise = null;

        return text(
          [
            `Reset "${r.database}" in ${r.elapsedMs}ms.`,
            r.droppedExisting ? "  dropped existing database" : "  database did not exist; created",
            `  tables:              ${r.tableCount}`,
            `  migrations recorded: ${r.migrationsRecorded}`,
            "",
            "Start the API against this database before calling other tools.",
          ].join("\n"),
        );
      } catch (err) {
        return errorText(err instanceof Error ? err.message : String(err));
      }
    },
  );
}
}

async function main() {
  try {
    cfg = loadConfig();
  } catch (err) {
    console.error(`[seabaas-mcp] ${err instanceof Error ? err.message : String(err)}`);
    process.exit(1);
  }

  registerResetFixture();

  tokens = cfg.auth
    ? loginToken(cfg.auth, cfg.timeoutMs)
    : staticToken(cfg.token);

  const transport = new StdioServerTransport();
  await server.connect(transport);

  // stderr only: stdout carries the MCP protocol.
  console.error(
    `[seabaas-mcp] ready — base URL ${cfg.baseUrl}` +
      (cfg.auth ? ` (auth: logging in as ${cfg.auth.email})` : " (auth: static token)"),
  );
  if (cfg.deniedPathPatterns.length === 0) {
    console.error("[seabaas-mcp] WARNING: EOD endpoints are ENABLED (SEABAAS_ALLOW_EOD=true).");
  }
  if (!cfg.denyDestructive) {
    console.error(
      "[seabaas-mcp] WARNING: destructive endpoints are ENABLED (SEABAAS_ALLOW_DESTRUCTIVE=true).",
    );
  }
  if (cfg.fixture) {
    console.error(
      `[seabaas-mcp] WARNING: reset_fixture is ENABLED and will DROP database "${cfg.fixture.database}".`,
    );
  }
}

main().catch((err) => {
  console.error(`[seabaas-mcp] fatal: ${err instanceof Error ? err.stack : String(err)}`);
  process.exit(1);
});
