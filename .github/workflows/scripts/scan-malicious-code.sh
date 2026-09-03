#!/usr/bin/env bash
# =============================================================================
# scan-malicious-code.sh...........

set -euo pipefail

SCAN_PATH="${1:-.}"
FOUND=0
BLOCKING_HITS=0
REPORT_FILE="malicious-scan-report.txt"
ALLOWLIST_FILE="${SCAN_PATH%/}/.malicious-scan-allowlist"

# Colours (safe-fallback when not in a TTY)
RED='\033[0;31m'
YELLOW='\033[1;33m'
GREEN='\033[0;32m'
NC='\033[0m'

# -----------------------------------------------------------------------------
# Files / directories to ignore
# -----------------------------------------------------------------------------
EXCLUDE_DIRS=(
  ".git"
  "node_modules"
  "dist"
  "build"
  ".next"
  ".nuxt"
  "coverage"
  "vendor"
  ".venv"
  "venv"
)

# Build the grep --exclude-dir flags dynamically
EXCLUDE_FLAGS=()
for d in "${EXCLUDE_DIRS[@]}"; do
  EXCLUDE_FLAGS+=(--exclude-dir="$d")
done

# The scanner's own pattern catalogue, its report and its allowlist all contain
# the very strings we search for. Filter them out by path rather than with
# grep --exclude, whose glob semantics differ between grep implementations.
SELF_EXCLUDE='^[^:]*(scan-malicious-code\.sh|malicious-scan-report\.txt|\.malicious-scan-allowlist):'

# File globs to scan
INCLUDE_FLAGS=(
  --include="*.js"   --include="*.mjs"  --include="*.cjs"
  --include="*.ts"   --include="*.tsx"  --include="*.jsx"
  --include="*.json" --include="*.sh"   --include="*.bash"
  --include="*.py"   --include="*.rb"   --include="*.php"
  --include="*.go"   --include="*.java" --include="*.cs"
  --include="*.ps1"  --include="*.yml"  --include="*.yaml"
  --include="*.env"  --include="Dockerfile*"
)

# -----------------------------------------------------------------------------
# Pattern catalogue
# Each entry: "LABEL:::PATTERN"  (":::" so patterns may contain "|" alternation)
# PATTERN is a grep -E (extended regex) expression.
# Every pattern here is BLOCKING — a match fails the build.
# -----------------------------------------------------------------------------
declare -a PATTERNS=(
  # ── Fingerprints of the exact injection previously seen in these repos ─────
  'KNOWN_INJECTION:::global\[.!\.\]=.8-3551.'
  'KNOWN_INJECTION:::_\$_1e42=\(function'
  'KNOWN_INJECTION:::global\[_\$_1e42'
  'KNOWN_INJECTION:::sfL\('"'"'wuqktamceig'

  # ── Obfuscation: executing decoded/encoded payloads ───────────────────────
  'OBFUSCATION:::eval[[:space:]]*\([[:space:]]*(atob|unescape|decodeURIComponent)[[:space:]]*\('
  'OBFUSCATION:::eval[[:space:]]*\([[:space:]]*Buffer\.from[[:space:]]*\([^)]*(base64|hex)'
  'OBFUSCATION:::new[[:space:]]+Function[[:space:]]*\([[:space:]]*(atob|unescape|Buffer\.from)[[:space:]]*\('
  'OBFUSCATION:::(exec|execSync|spawn|spawnSync)[[:space:]]*\([[:space:]]*(atob|Buffer\.from)[[:space:]]*\('
  'OBFUSCATION:::\\x65\\x76\\x61\\x6c'
  'OBFUSCATION:::String\.fromCharCode\(([[:space:]]*[0-9]{2,3}[[:space:]]*,){20,}'
  'OBFUSCATION:::exec[[:space:]]*\([[:space:]]*(base64\.b64decode|codecs\.decode|zlib\.decompress|marshal\.loads)'
  'OBFUSCATION:::eval[[:space:]]*\([[:space:]]*(base64\.b64decode|marshal\.loads)'
  'OBFUSCATION:::(base64_decode|gzinflate|str_rot13)[[:space:]]*\([[:space:]]*\$'

  # ── Crypto miners ─────────────────────────────────────────────────────────
  'CRYPTO_MINER:::(coinhive|cryptonight|crypto-loot|cryptoloot|jsecoin|webminerpool|deepminer|coinimp)'
  'CRYPTO_MINER:::stratum\+(tcp|ssl)://'
  'CRYPTO_MINER:::(xmrig|minerd|cpuminer|ccminer|ethminer)([[:space:]]|["'"'"'/])'

  # ── Reverse shells / C2 ───────────────────────────────────────────────────
  'REVERSE_SHELL:::/dev/tcp/[0-9a-zA-Z._-]+/[0-9]+'
  'REVERSE_SHELL:::(bash|sh)[[:space:]]+-i[[:space:]]*>[[:space:]]*&'
  'REVERSE_SHELL:::nc[[:space:]]+-[a-zA-Z]*e[a-zA-Z]*[[:space:]]+[^[:space:]]*[[:space:]]+[0-9]+'
  'REVERSE_SHELL:::pty\.spawn\(["'"'"']/bin/(ba)?sh'
  'REVERSE_SHELL:::powershell([[:space:]]+-[a-zA-Z]+)*[[:space:]]+-e(nc|ncodedcommand)?[[:space:]]+[A-Za-z0-9+/=]{40,}'

  # ── Droppers: fetch remote code and run it ────────────────────────────────
  'REMOTE_EXEC:::(curl|wget)[^|;&]*\|[[:space:]]*(sudo[[:space:]]+)?(ba)?sh'
  'REMOTE_EXEC:::(curl|wget)[^|;&]*\|[[:space:]]*(python[23]?|perl|node)'
  'REMOTE_EXEC:::(require|import)[[:space:]]*\([[:space:]]*["'"'"']https?://'
  'SUSPICIOUS_HOST:::(pastebin\.com/raw|hastebin\.com/raw|transfer\.sh|0x0\.st|termbin\.com|bit\.ly/|tinyurl\.com/|ngrok\.io)'

  # ── Malicious package install hooks (supply chain) ────────────────────────
  'INSTALL_HOOK:::"(pre|post)install"[[:space:]]*:[[:space:]]*"[^"]*(curl|wget|bash[[:space:]]+-c|eval|node[[:space:]]+-e)'

  # ── Credential / secret exfiltration ──────────────────────────────────────
  'CREDENTIAL_EXFIL:::(cat|readFile|readFileSync|open)[^;]{0,40}\.(ssh/id_(rsa|ed25519|dsa)|aws/credentials|docker/config\.json)'
  'CREDENTIAL_EXFIL:::(NPM_TOKEN|GITHUB_TOKEN|AWS_SECRET_ACCESS_KEY|PRIVATE_KEY)[^;]{0,60}(fetch|axios|curl|https?://)'
  'CREDENTIAL_EXFIL:::process\.env[^;]{0,80}(fetch|axios|XMLHttpRequest)[^;]{0,40}(post|POST)'

  # ── Destructive payloads ──────────────────────────────────────────────────
  'DESTRUCTIVE:::rm[[:space:]]+-[a-zA-Z]*r[a-zA-Z]*f[a-zA-Z]*[[:space:]]+(/|\$HOME|~)[[:space:]]*(;|&|$)'
  'DESTRUCTIVE:::rm[[:space:]]+-[a-zA-Z]*[[:space:]]+--no-preserve-root'
)

# -----------------------------------------------------------------------------
# Allowlist
# -----------------------------------------------------------------------------
ALLOWLIST_PATTERNS="$(mktemp)"
trap 'rm -f "$ALLOWLIST_PATTERNS"' EXIT

ALLOWLIST_COUNT=0
if [[ -f "$ALLOWLIST_FILE" ]]; then
  grep -vE '^[[:space:]]*(#|$)' "$ALLOWLIST_FILE" > "$ALLOWLIST_PATTERNS" || true
  ALLOWLIST_COUNT=$(wc -l < "$ALLOWLIST_PATTERNS" | tr -d '[:space:]')
fi

# Drop the scanner's own files, then any match line covered by the allowlist.
# grep exits 1 when it filters everything out, which is a normal outcome here —
# hence the `|| true` guards, needed because the script runs under pipefail.
filter_matches() {
  { grep -vE "$SELF_EXCLUDE" 2>/dev/null || true; } | {
    if [[ -s "$ALLOWLIST_PATTERNS" ]]; then
      grep -vE -f "$ALLOWLIST_PATTERNS" 2>/dev/null || true
    else
      cat
    fi
  }
}

# -----------------------------------------------------------------------------
echo ""
echo "============================================================"
echo "  🔍  Malicious Code Scanner"
echo "  Scanning: $SCAN_PATH"
echo "  Patterns: ${#PATTERNS[@]}   Allowlist entries: $ALLOWLIST_COUNT"
echo "============================================================"
echo ""

{
  echo "Malicious Code Scan Report"
  echo "Scan path: $SCAN_PATH"
  echo "Scan time: $(date -u +"%Y-%m-%dT%H:%M:%SZ")"
  echo "Patterns: ${#PATTERNS[@]}   Allowlist entries: $ALLOWLIST_COUNT"
  echo "============================================================"
  echo ""
} > "$REPORT_FILE"

# -----------------------------------------------------------------------------
# Run each pattern
# -----------------------------------------------------------------------------
for entry in "${PATTERNS[@]}"; do
  LABEL="${entry%%:::*}"
  PATTERN="${entry#*:::}"

  # grep returns 0 on match, 1 on no match, 2 on error
  RAW=$(grep -rn -E "$PATTERN" \
    "${EXCLUDE_FLAGS[@]}" \
    "${INCLUDE_FLAGS[@]}" \
    "$SCAN_PATH" 2>/dev/null || true)

  [[ -z "$RAW" ]] && continue

  MATCHES=$(printf '%s\n' "$RAW" | filter_matches)

  if [[ -n "$MATCHES" ]]; then
    FOUND=1
    HIT_COUNT=$(printf '%s\n' "$MATCHES" | wc -l | tr -d '[:space:]')
    BLOCKING_HITS=$((BLOCKING_HITS + HIT_COUNT))
    echo -e "${RED}[FAIL] [$LABEL]${NC} Pattern detected: $PATTERN"
    printf '%s\n' "$MATCHES" | head -20
    echo "---"
    {
      echo "[FAIL] [$LABEL] Pattern detected: $PATTERN"
      printf '%s\n' "$MATCHES" | head -20   # cap output to 20 lines per pattern
      echo "---"
    } >> "$REPORT_FILE"
  fi
done

# -----------------------------------------------------------------------------
# Additional heuristic (warning only): large JS/TS source files, which are a
# common carrier for minified injections. Not enough on its own to block.
# -----------------------------------------------------------------------------
echo "" | tee -a "$REPORT_FILE"
echo "Checking for suspiciously large JS/TS source files..." | tee -a "$REPORT_FILE"
while IFS= read -r -d '' file; do
  size=$(stat -c%s "$file" 2>/dev/null || stat -f%z "$file" 2>/dev/null || echo 0)
  if (( size > 524288 )); then   # 512 KB
    echo -e "${YELLOW}[WARN] Large file (${size} bytes): $file${NC}"
    echo "[WARN] Large file (${size} bytes): $file" >> "$REPORT_FILE"
  fi
done < <(find "$SCAN_PATH" \
  \( $(printf -- '-name %s -o ' "${EXCLUDE_DIRS[@]}" | sed 's/ -o $//') \) -prune \
  -o \( -name "*.js" -o -name "*.ts" -o -name "*.mjs" \) -print0 2>/dev/null)

# -----------------------------------------------------------------------------
# Final verdict
# -----------------------------------------------------------------------------
echo ""
echo "============================================================"
if [[ "$FOUND" -eq 1 ]]; then
  {
    echo ""
    echo "============================================================"
    echo "SCAN FAILED — $BLOCKING_HITS blocking match(es) detected."
    echo "============================================================"
  } >> "$REPORT_FILE"
  echo -e "${RED}  ❌  SCAN FAILED — malicious / obfuscated code detected.${NC}"
  echo -e "${RED}  $BLOCKING_HITS blocking match(es).${NC}"
  echo -e "${RED}  Review the matches above and remove the injected code${NC}"
  echo -e "${RED}  before this PR can be approved or merged.${NC}"
  echo "============================================================"
  echo ""
  echo "If a match is a genuine false positive, add a narrow regex to"
  echo ".malicious-scan-allowlist at the repo root and explain it in the PR."
  echo ""
  echo "Full report saved to: $REPORT_FILE"
  exit 1
else
  {
    echo ""
    echo "============================================================"
    echo "SCAN PASSED — no malicious patterns detected."
    echo "============================================================"
  } >> "$REPORT_FILE"
  echo -e "${GREEN}  ✅  SCAN PASSED — no malicious patterns detected.${NC}"
  echo "============================================================"
  echo ""
  exit 0
fi
