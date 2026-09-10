#!/usr/bin/env bash
#
# One-time setup: point this clone's Git hooks at the version-controlled
# .githooks directory so the shared pre-push hook runs for every developer.
#
# Run once after cloning:   bash scripts/install-hooks.sh
#
set -euo pipefail

ROOT="$(git rev-parse --show-toplevel)"

git -C "$ROOT" config core.hooksPath .githooks
chmod +x "$ROOT/.githooks/"* 2>/dev/null || true
chmod +x "$ROOT/scripts/"*.sh 2>/dev/null || true

echo "✅ Git hooks installed."
echo "   core.hooksPath -> .githooks"
echo "   The pre-push hook now runs scripts/test.sh and blocks pushes on test failure."
echo "   Emergency bypass: git push --no-verify"
