# Investment Securities Management API

A C# / .NET 8 API for securities booking, accounting entries, and the end-of-day
(EOD) engine suite (interest/EIR, coupon payment, mark-to-market, OCI recycling,
maturity, snapshot & freeze).

---

## Testing & Automated Regression Safety Net

The repository has an automated unit-test safety net so that a broken build or a
failing test is caught **locally before push** and again in **GitHub Actions**.

There is **one** test runner — [`scripts/test.sh`](scripts/test.sh) — used by
both the pre-push hook and CI, so "green locally" means "green in CI".

### Prerequisites

- **.NET 8 SDK** (`dotnet --version` → `8.x`).
  If you only have a newer SDK installed (e.g. .NET 10), the runner sets
  `DOTNET_ROLL_FORWARD=LatestMajor` for you so the net8.0 tests still run.

### Run the tests locally

```bash
bash scripts/test.sh
```

This restores, builds the solution, runs **all** unit tests across both test
projects, and prints a coverage summary. It exits non-zero if the build or any
test fails.

- Default configuration is **Debug** (fast). To match CI exactly:
  ```bash
  CONFIG=Release bash scripts/test.sh
  ```

You can still run a single project the usual way, e.g.:

```bash
DOTNET_ROLL_FORWARD=LatestMajor dotnet test RetailCore-Securities-Management.Tests --collect:"XPlat Code Coverage"
```

### Coverage

Coverage is collected with **Coverlet** (`--collect:"XPlat Code Coverage"`,
already referenced by the test projects — no extra tooling required). Line **and**
branch coverage are produced.

- **Where:** `TestResults/<TestProject>/<guid>/coverage.cobertura.xml`
  (git-ignored). The script prints a per-project and total line/branch summary.
- **In CI:** the Cobertura XML is uploaded as the **`coverage`** artifact and a
  line/branch summary is written to the workflow run's **Summary** tab.

> Coverage is deliberately concentrated on the accounting-critical write paths
> and calculation-heavy services (customer trades, GL mappings, product/portfolio
> creation, MTM upload, bond math, the EOD engines, and the portfolio-overview
> calculations). The broader codebase (read/query endpoints) has lower coverage.
> **No global coverage threshold is enforced yet** — this is the baseline stage.

### Pre-push hook (local safety mechanism)

A shared Git **pre-push** hook runs the full test suite and **blocks the push if
any test fails**. Install it once per clone:

```bash
bash scripts/install-hooks.sh
```

This sets `core.hooksPath` to the version-controlled
[`.githooks/`](.githooks) directory, so the hook is shared by the whole team.

**Emergency bypass** (discouraged — GitHub CI remains the authoritative gate):

```bash
git push --no-verify     # skip all pre-push hooks
SKIP_TESTS=1 git push    # skip just the test run
```

### What happens when a test fails

- **Locally:** the pre-push hook prints the failing tests and **aborts the push**
  with a non-zero exit code and a clear "PUSH BLOCKED" message.
- **In CI:** the **Unit Tests & Coverage** workflow fails, which marks the commit
  / pull request check as failed.

### How CI runs the tests

Workflow: [`.github/workflows/unit-tests.yml`](.github/workflows/unit-tests.yml)
— **✅ Unit Tests & Coverage**. It runs alongside the existing build/scan/deploy
pipeline (it does not replace it) and on every pull request and push to
`dev`, `develop`, `qa`, and `release`:

1. Checkout the repo.
2. Install the **.NET 8** SDK.
3. `CONFIG=Release bash scripts/test.sh` → restore, build (Release), run all unit
   tests with coverage. **Any test failure fails the workflow.**
4. Upload the Cobertura coverage XML (`coverage` artifact) and `.trx` test
   results (`test-results` artifact).

---