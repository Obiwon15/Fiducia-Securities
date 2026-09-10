# seabaas-mcp

An MCP server that lets agents drive the Securities Management API for testing.

Three tools instead of one per endpoint. The API exposes ~172 endpoints across
21 controllers; registering them individually would consume a large share of the
calling agent's context before it did any work, and agents choose less reliably
as tool counts grow. Discovery is progressive instead:

| Tool | Purpose |
|---|---|
| `list_endpoints` | Search endpoints by controller, verb, or substring |
| `describe_endpoint` | Get parameters and request-body schema for one endpoint |
| `call_endpoint` | Execute a request and return status, timing, and body |
| `reset_fixture` | Drop and rebuild the test database (opt-in; see below) |

Endpoint data comes from the live Swagger document (`/swagger/v1/swagger.json`),
so the tools stay accurate as the API changes rather than drifting against a
hand-maintained list.

## Setup

```bash
npm install
npm run build
```

Start the API first — the server reads its Swagger document on first use:

```bash
dotnet run --project ../RetailCore-Securities-Management.Api
```

## Pointing at a remote environment

A remote environment runs a RELEASE build, so `AuthMiddleware` validates tokens
against the real auth service rather than accepting the DEBUG demo token. Two
things follow: the host must be allowlisted, and the token must be real.

```json
"seabaas-dev": {
  "command": "node",
  "args": ["./seabaas-mcp/dist/index.js"],
  "env": {
    "SEABAAS_BASE_URL": "https://<securities-api>.dev.bepeerless.co",
    "SEABAAS_ALLOWED_HOSTS": "<securities-api>.dev.bepeerless.co",
    "SEABAAS_AUTH_URL": "https://retailcore-auth-api.dev.bepeerless.co",
    "SEABAAS_AUTH_EMAIL": "${SEABAAS_DEV_EMAIL}",
    "SEABAAS_AUTH_PASSWORD": "${SEABAAS_DEV_PASSWORD}"
  }
}
```

The host must be named twice — once as the base URL, once in the allowlist —
so a stray or copy-pasted URL cannot silently reach another environment.

**Token handling.** With the `SEABAAS_AUTH_*` trio set, the server logs in via
`POST {authUrl}/api/v1/auth/login/` (the same contract the service's own
`LoginService` uses), caches the access token, and re-authenticates once when a
request returns 401 — so an expired token does not surface to the agent as an
unexplained failure. Concurrent calls share a single in-flight login. Set
`SEABAAS_TOKEN` instead for a fixed token; setting both is refused as ambiguous.

Keep credentials in your shell rather than in the file, and prefer a
**read-scoped service account**: against a RELEASE build the `[Permission]`
policies are real, so the API itself becomes the boundary. Put remote
environments in `.claude/mcp.json` (gitignored), not the shared `.mcp.json`.

Never allowlist production. The allowlist catches slips; it is not a security
boundary, since anyone who can edit the config can change it.

## Tests

```bash
npm test
```

Covers the refusal logic that stops an agent destroying data in a shared
environment — the destructive and EOD guards, the host allowlist, the fixture
database name guard — plus path construction. Two cases are regression anchors
for real routes in this API that a simpler guard would miss: `SubPortfolio`'s
`[HttpDelete("{id}")]` (no keyword in the path) and
`CustomerPortfolioRequest`'s `[HttpPut("delete/{id}")]` (deletes on a PUT).

## Agent configuration

Two config files already exist at the repo root:

- **`.mcp.json`** — committed, shared with the team. Enables the three
  read-oriented tools. Paths are relative to the repo root, so it works on any
  checkout with no editing.
- **`.claude/mcp.json`** — local and gitignored (`.gitignore` ignores
  `/.claude`). Adds `reset_fixture`, with machine-specific database settings.

Use the shared file as-is. To enable resets on your own machine, copy
`.claude/mcp.json` and adjust `SEABAAS_FIXTURE_DB`, `SEABAAS_SCHEMA_SCRIPT`, and
`SEABAAS_DB_USER`.

Resets are deliberately absent from the committed config: enabling a
data-destroying tool should be a per-developer decision, not something inherited
by cloning the repo.

## Environment variables

| Variable | Default | Purpose |
|---|---|---|
| `SEABAAS_BASE_URL` | `http://localhost:5247` | API base URL |
| `SEABAAS_TOKEN` | `dev-token` | Fixed bearer token; `Bearer ` prefix added if absent |
| `SEABAAS_AUTH_URL` | — | Auth service base URL; set all three to have the server log in |
| `SEABAAS_AUTH_EMAIL` | — | Service account email |
| `SEABAAS_AUTH_PASSWORD` | — | Service account password |
| `SEABAAS_ALLOWED_HOSTS` | `localhost,127.0.0.1,[::1]` | Hosts this server may contact |
| `SEABAAS_ALLOW_EOD` | unset | Set `true` to permit EOD/settlement endpoints |
| `SEABAAS_ALLOW_DESTRUCTIVE` | unset | Set `true` to permit DELETE and delete-shaped requests |
| `SEABAAS_TIMEOUT_MS` | `30000` | Per-request timeout |
| `SEABAAS_MAX_RESPONSE_CHARS` | `20000` | Response cap before truncation |
| `SEABAAS_ALLOW_DB_RESET` | unset | Set `true` to enable `reset_fixture` |
| `SEABAAS_FIXTURE_DB` | — | Database `reset_fixture` may drop (required with the above) |
| `SEABAAS_SCHEMA_SCRIPT` | — | Path to `Scripts/000_baseline_schema.sql` (required with the above) |
| `SEABAAS_DB_HOST` / `_PORT` / `_USER` / `_PASSWORD` | `localhost` / `5432` / — / — | Postgres connection for the reset |

The token is read from the environment and never accepted as a tool argument,
so it does not pass through agent context or transcripts.

## Guardrails

This service books securities and runs EOD financial processing, so a generic
call tool is a real hazard. Three limits are enforced:

**Host allowlist.** The server refuses to start against a host outside
`SEABAAS_ALLOWED_HOSTS`, and re-checks the resolved host on every request.
Redirects are not followed, so a redirect cannot carry the `Authorization`
header off the allowlisted host.

**EOD endpoints refused by default.** Settlement, coupon accrual/payment, MTM
revaluation, OCI recycling, maturity processing and snapshot-freeze write GL
entries and freeze accounting state. `SEABAAS_ALLOW_EOD=true` lifts this; use it
only against a disposable database.

**Destructive requests refused by default.** Any `DELETE`, plus delete-shaped
paths on other verbs, is refused unless `SEABAAS_ALLOW_DESTRUCTIVE=true`. The
check is on the HTTP method as well as the path, because neither alone is
sufficient here: `SubPortfolio`'s delete route is a bare `{id}` with no keyword
in it, while `CustomerPortfolioRequest` deletes via `PUT delete/{id}`. Without
this, `DELETE /v1.0/Booking/deleteall` is reachable through `call_endpoint`.

**Response cap.** Large list pages are truncated so a single call cannot crowd
out the agent's context.

**`reset_fixture` is opt-in and name-guarded.** The tool is not registered at
all unless `SEABAAS_ALLOW_DB_RESET=true`. When it is, the server refuses to
start unless the target database name contains one of `test`, `tmp`, `temp`,
`scratch`, `fixture`, `_ci`, `ci_`, or `dev_local` — so a mistyped or inherited
variable cannot point the drop at a real database. It also refuses to run a
schema file that is not the baseline script, requires `confirm: true`, and
aborts with a clear message if anything still holds a connection.

## A note on authentication

`AuthMiddleware.cs` bypasses token validation in `DEBUG` builds:

```csharp
#if DEBUG
    tokenResponse = DemoToken();   // is_superuser = true
#else
    tokenResponse = await PostData2(tokenPayload, $"{url}", token);
#endif
```

Against a DEBUG build, any non-empty token is accepted with full superuser
rights and every `[Permission(...)]` policy passes. That makes local testing
easy, with two consequences worth knowing:

- Agents testing against DEBUG **never exercise the permission model**. A missing
  or incorrect `[Permission]` attribute is invisible here and surfaces only in
  production. To catch authorization regressions, run a RELEASE build against a
  real auth service and set `SEABAAS_TOKEN` to a real token.
- A DEBUG build reachable beyond localhost is an unauthenticated superuser API.

## Typical loop

```bash
# 1. clean database (API must be stopped)
#    -> agent calls reset_fixture

# 2. start the API against it
ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=seabaas_test;Username=$USER;Password=;SSL Mode=Disable" \
ALLOWED_DOMAINS="http://localhost" \
dotnet run --project ../RetailCore-Securities-Management.Api

# 3. agent explores and calls endpoints
# 4. stop the API, reset, repeat
```

## Resetting between runs

`reset_fixture` drops and recreates the test database, then applies
`Infrastructure/Scripts/000_baseline_schema.sql`, giving a clean database in
roughly 300ms. Stop the API first — an open connection blocks the drop, and the
tool says so rather than failing obscurely.

```json
"env": {
  "SEABAAS_BASE_URL": "http://localhost:5247",
  "SEABAAS_TOKEN": "dev-token",
  "SEABAAS_ALLOW_DB_RESET": "true",
  "SEABAAS_FIXTURE_DB": "seabaas_test",
  "SEABAAS_SCHEMA_SCRIPT": "/abs/path/to/RetailCore-Securities-Management.Infrastructure/Scripts/000_baseline_schema.sql",
  "SEABAAS_DB_USER": "postgres"
}
```

The reset is needed because the migration chain cannot build this database from
scratch — `InitialMigration.Up()` is empty. See
[`Scripts/README.md`](../RetailCore-Securities-Management.Infrastructure/Scripts/README.md).

## Suggested starting point

The `Calculate` endpoints (`all-bond-calc`, `all-treasury-bill-calc`,
`all-pn-discount-calc`, `all-ntb-discount-calc`) are pure computation with no
persistence — an agent can exercise them freely and assert on results without
dirtying state. They are the highest-value surface to point an agent at first.

## Where to go next

Watch which endpoints agents reach for repeatedly, then promote those into
named, well-described tools (`calc_instrument`, `book_trade`, `reset_fixture`)
so the agent gets a purpose-shaped interface instead of a generic one.
