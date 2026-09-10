#!/usr/bin/env bash
#
# Unit-test + coverage runner — the single source of truth used by BOTH the
# GitHub Actions CI workflow (.github/workflows/unit-tests.yml) and the local
# git pre-push hook (.githooks/pre-push).
#
# What it does:
#   1. Restores the solution.
#   2. Builds the solution (fails the run if the build fails).
#   3. Runs every unit-test project with Coverlet "XPlat Code Coverage".
#   4. Prints a line + branch coverage summary.
#   5. Exits non-zero if the build fails or ANY test fails.
#
# Configuration (env vars, all optional):
#   CONFIG   Build/test configuration. Default: Debug (fast, local).
#            CI sets CONFIG=Release (see the workflow) to match the deploy build.
#   RESULTS  Directory for .trx + coverage files. Default: TestResults
#
# Usage:
#   bash scripts/test.sh            # local (Debug)
#   CONFIG=Release bash scripts/test.sh   # CI parity
#
set -uo pipefail

# ── Resolve repo root (this script lives in <root>/scripts) ──────────────────
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

CONFIG="${CONFIG:-Debug}"
RESULTS="${RESULTS:-TestResults}"
SLN="RetailCore-Securities-Management.Api.sln"

# The InterestBearingTrades.Tests project is NOT in the .sln, so run each test
# project explicitly to cover the whole suite (not just the solution's project).
TEST_PROJECTS=(
  "RetailCore-Securities-Management.Tests/RetailCore-Securities-Management.Tests.csproj"
  "InterestBearingTrades.Tests/InterestBearingTrades.Tests.csproj"
)

# This repo's projects target net8.0. On a machine that only has a newer .NET SDK
# (e.g. .NET 10) installed, the net8.0 test host needs roll-forward to run. It is
# a harmless no-op when the .NET 8 runtime is present (as it is in CI).
export DOTNET_ROLL_FORWARD="${DOTNET_ROLL_FORWARD:-LatestMajor}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1

echo "──────────────────────────────────────────────────────────────"
echo " Unit tests + coverage   (config: $CONFIG)"
echo "──────────────────────────────────────────────────────────────"

# ── 1. Restore ───────────────────────────────────────────────────────────────
echo "==> Restoring $SLN"
dotnet restore "$SLN" || { echo "❌ restore failed"; exit 1; }

# ── 2. Build gate ────────────────────────────────────────────────────────────
echo "==> Building $SLN ($CONFIG)"
dotnet build "$SLN" -c "$CONFIG" --no-restore || { echo "❌ BUILD FAILED"; exit 1; }

# ── 3. Test each project with coverage ───────────────────────────────────────
rm -rf "$RESULTS"; mkdir -p "$RESULTS"
fail=0
for proj in "${TEST_PROJECTS[@]}"; do
  if [ ! -f "$proj" ]; then
    echo "⚠️  skipping missing project: $proj"
    continue
  fi
  name="$(basename "$(dirname "$proj")")"
  echo "==> Testing $name"
  dotnet test "$proj" -c "$CONFIG" \
    --collect:"XPlat Code Coverage" \
    --results-directory "$RESULTS/$name" \
    --logger "trx;LogFileName=$name.trx" \
    || fail=1
done

# ── 4. Coverage summary (dependency-free; reads Cobertura root attributes) ────
print_summary() {
  echo ""
  echo "Coverage (Cobertura, per test project):"
  local pdir cov lc lv bc bv label
  local tlc=0 tlv=0 tbc=0 tbv=0
  # One coverage file per test-project directory. Coverlet also copies the report
  # into the .trx attachment folder, so pick a single canonical file per project.
  for pdir in "$RESULTS"/*/; do
    [ -d "$pdir" ] || continue
    cov="$(find "$pdir" -name 'coverage.cobertura.xml' 2>/dev/null | sort | head -1)"
    [ -z "$cov" ] && continue
    lc=$(grep -m1 -oE 'lines-covered="[0-9]+"' "$cov" | grep -oE '[0-9]+'); lc=${lc:-0}
    lv=$(grep -m1 -oE 'lines-valid="[0-9]+"' "$cov" | grep -oE '[0-9]+'); lv=${lv:-0}
    bc=$(grep -m1 -oE 'branches-covered="[0-9]+"' "$cov" | grep -oE '[0-9]+'); bc=${bc:-0}
    bv=$(grep -m1 -oE 'branches-valid="[0-9]+"' "$cov" | grep -oE '[0-9]+'); bv=${bv:-0}
    tlc=$((tlc+lc)); tlv=$((tlv+lv)); tbc=$((tbc+bc)); tbv=$((tbv+bv))
    label="$(basename "$pdir")"
    awk -v n="$label" -v lc="$lc" -v lv="$lv" -v bc="$bc" -v bv="$bv" \
      'BEGIN{lp=(lv?lc/lv*100:0); bp=(bv?bc/bv*100:0);
             printf "  %-40s line %5.1f%% (%d/%d)  branch %5.1f%% (%d/%d)\n", n, lp, lc, lv, bp, bc, bv}'
  done

  awk -v lc="$tlc" -v lv="$tlv" -v bc="$tbc" -v bv="$tbv" \
    'BEGIN{lp=(lv?lc/lv*100:0); bp=(bv?bc/bv*100:0);
           printf "  %-40s line %5.1f%% (%d/%d)  branch %5.1f%% (%d/%d)\n", "TOTAL (all instrumented code)", lp, lc, lv, bp, bc, bv}'

  # When running in GitHub Actions, also append the summary to the job summary.
  if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
    {
      echo "### Unit tests & coverage ($CONFIG)"
      awk -v lc="$tlc" -v lv="$tlv" -v bc="$tbc" -v bv="$tbv" \
        'BEGIN{lp=(lv?lc/lv*100:0); bp=(bv?bc/bv*100:0);
               printf "- **Line coverage:** %.1f%% (%d/%d)\n- **Branch coverage:** %.1f%% (%d/%d)\n", lp, lc, lv, bp, bc, bv}'
      echo "- Cobertura XML uploaded as the **coverage** artifact."
      echo ""
      echo "_Baseline is intentionally concentrated on accounting-critical write paths and calculation-heavy services; no global threshold is enforced yet._"
    } >> "$GITHUB_STEP_SUMMARY"
  fi
}
print_summary

echo "──────────────────────────────────────────────────────────────"
if [ "$fail" -ne 0 ]; then
  echo "❌ TESTS FAILED"
  exit 1
fi
echo "✅ ALL TESTS PASSED"
exit 0
