/**
 * Loads and indexes the API's Swagger document.
 *
 * Discovery is driven off the live document rather than a hand-maintained list
 * so the tools stay correct as endpoints are added or renamed.
 */

import type { Config } from "./config.js";

export interface EndpointParam {
  name: string;
  in: string;
  required: boolean;
  type: string;
  description?: string;
}

export interface Endpoint {
  /** Swagger path template, e.g. "/v{version}/Booking/add" */
  path: string;
  method: string;
  controller: string;
  summary?: string;
  params: EndpointParam[];
  /** Resolved request body schema, if any. */
  requestBody?: unknown;
  requiresVersion: boolean;
}

export interface ApiIndex {
  endpoints: Endpoint[];
  /** Raw component schemas, used to resolve $ref on demand. */
  schemas: Record<string, any>;
}

const METHODS = ["get", "post", "put", "patch", "delete"] as const;

/** Swagger emits the base route token as {version}; callers must fill it in. */
const VERSION_TOKEN = /\{version\}/i;

function controllerOf(path: string): string {
  // "/v{version}/Booking/add" -> "Booking"
  const segments = path.split("/").filter(Boolean);
  const idx = segments.findIndex((s) => VERSION_TOKEN.test(s));
  const candidate = idx >= 0 ? segments[idx + 1] : segments[0];
  return candidate ?? "(root)";
}

function schemaTypeName(schema: any): string {
  if (!schema) return "unknown";
  if (schema.$ref) return String(schema.$ref).split("/").pop() ?? "object";
  if (schema.type === "array") return `${schemaTypeName(schema.items)}[]`;
  return schema.type ?? "object";
}

export async function loadApiIndex(cfg: Config): Promise<ApiIndex> {
  const url = `${cfg.baseUrl}/swagger/v1/swagger.json`;

  let res: Response;
  try {
    res = await fetch(url, { signal: AbortSignal.timeout(cfg.timeoutMs) });
  } catch (err) {
    throw new Error(
      `Could not reach the Swagger document at ${url}. Is the API running? ` +
        `(${err instanceof Error ? err.message : String(err)})`,
    );
  }

  if (!res.ok) {
    throw new Error(`Swagger document request failed: ${res.status} ${res.statusText}`);
  }

  const doc: any = await res.json();
  const schemas: Record<string, any> = doc.components?.schemas ?? {};
  const endpoints: Endpoint[] = [];

  for (const [path, item] of Object.entries<any>(doc.paths ?? {})) {
    for (const method of METHODS) {
      const op = item?.[method];
      if (!op) continue;

      const params: EndpointParam[] = (op.parameters ?? []).map((p: any) => ({
        name: p.name,
        in: p.in,
        required: Boolean(p.required),
        type: schemaTypeName(p.schema),
        description: p.description,
      }));

      const bodySchema =
        op.requestBody?.content?.["application/json"]?.schema ??
        op.requestBody?.content?.["text/json"]?.schema;

      endpoints.push({
        path,
        method: method.toUpperCase(),
        controller: controllerOf(path),
        summary: op.summary ?? op.operationId,
        params,
        requestBody: bodySchema,
        requiresVersion: VERSION_TOKEN.test(path),
      });
    }
  }

  endpoints.sort((a, b) => a.path.localeCompare(b.path) || a.method.localeCompare(b.method));
  return { endpoints, schemas };
}

/**
 * Expands $ref one level at a time, to a bounded depth.
 *
 * These DTOs are deeply nested and mutually recursive; fully inlining them
 * produces schemas far too large to hand back to an agent.
 */
export function resolveSchema(
  schema: any,
  schemas: Record<string, any>,
  depth = 0,
  seen: Set<string> = new Set(),
): any {
  if (!schema || depth > 3) return schema;

  if (schema.$ref) {
    const name = String(schema.$ref).split("/").pop()!;
    if (seen.has(name)) return { $ref: name, note: "recursive reference, not expanded" };
    const target = schemas[name];
    if (!target) return { $ref: name, note: "schema not found in document" };
    return resolveSchema(target, schemas, depth + 1, new Set([...seen, name]));
  }

  if (schema.type === "array") {
    return { type: "array", items: resolveSchema(schema.items, schemas, depth + 1, seen) };
  }

  if (schema.properties) {
    const props: Record<string, any> = {};
    for (const [key, value] of Object.entries<any>(schema.properties)) {
      props[key] = resolveSchema(value, schemas, depth + 1, seen);
    }
    return { ...schema, properties: props };
  }

  return schema;
}

/** Substitutes {version} and any {placeholder} path parameters. */
export function buildPath(
  template: string,
  version: string,
  pathParams: Record<string, string | number>,
): { path: string; error?: string } {
  let out = template.replace(VERSION_TOKEN, version);

  for (const [key, value] of Object.entries(pathParams)) {
    out = out.replace(new RegExp(`\\{${key}[^}]*\\}`, "g"), encodeURIComponent(String(value)));
  }

  const unresolved = out.match(/\{([^}]+)\}/g);
  if (unresolved) {
    return {
      path: out,
      error: `Unresolved path parameter(s): ${unresolved.join(", ")}. Pass them in path_params.`,
    };
  }
  return { path: out };
}
