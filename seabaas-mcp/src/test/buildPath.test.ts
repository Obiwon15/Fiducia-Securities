/**
 * Path construction tests.
 *
 * buildPath turns a Swagger template into a concrete request path. Getting this
 * wrong sends a request to the wrong URL, so the unresolved-placeholder case
 * matters as much as the happy path.
 */

import assert from "node:assert/strict";
import { describe, it } from "node:test";

import { buildPath } from "../openapi.js";

describe("buildPath", () => {
  it("substitutes the version token", () => {
    const r = buildPath("/v{version}/Booking/stats", "1.0", {});
    assert.equal(r.path, "/v1.0/Booking/stats");
    assert.equal(r.error, undefined);
  });

  it("substitutes a path parameter", () => {
    const r = buildPath("/v{version}/Booking/edit/{id}", "1.0", { id: "abc-123" });
    assert.equal(r.path, "/v1.0/Booking/edit/abc-123");
    assert.equal(r.error, undefined);
  });

  it("handles a path with no version token", () => {
    const r = buildPath("/info", "1.0", {});
    assert.equal(r.path, "/info");
    assert.equal(r.error, undefined);
  });

  it("substitutes several parameters at once", () => {
    const r = buildPath("/v{version}/a/{x}/b/{y}", "2.0", { x: "1", y: "2" });
    assert.equal(r.path, "/v2.0/a/1/b/2");
  });

  it("accepts numeric parameter values", () => {
    const r = buildPath("/v{version}/page/{n}", "1.0", { n: 42 });
    assert.equal(r.path, "/v1.0/page/42");
  });

  it("reports an unresolved placeholder rather than sending a broken path", () => {
    const r = buildPath("/v{version}/Booking/edit/{id}", "1.0", {});
    assert.match(r.error ?? "", /Unresolved path parameter/);
    assert.match(r.error ?? "", /\{id\}/);
  });

  it("reports every unresolved placeholder", () => {
    const r = buildPath("/v{version}/a/{x}/b/{y}", "1.0", { x: "1" });
    assert.match(r.error ?? "", /\{y\}/);
  });

  it("percent-encodes values so a parameter cannot inject path segments", () => {
    const r = buildPath("/v{version}/Booking/edit/{id}", "1.0", { id: "a/../../etc" });
    assert.ok(!r.path.includes("../"), `path traversal leaked through: ${r.path}`);
    assert.match(r.path, /%2F/);
  });

  it("matches a typed placeholder such as {id:guid}", () => {
    const r = buildPath("/v{version}/x/{id:guid}", "1.0", { id: "abc" });
    assert.equal(r.path, "/v1.0/x/abc");
  });
});
