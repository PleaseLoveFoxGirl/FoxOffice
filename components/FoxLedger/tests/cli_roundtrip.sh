#!/usr/bin/env bash
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT
PASS='integration test passphrase'
BIN="$TMP/foxledger"
(cd "$ROOT" && go build -trimpath -o "$BIN" ./cmd/foxledger)
printf '%s\n%s\n' "$PASS" "$PASS" | "$BIN" keygen --prefix "$TMP/key" >/dev/null
"$BIN" init --dir "$TMP/log" --public "$TMP/key.pub" >/dev/null
printf '%s\n' "$PASS" | "$BIN" append --dir "$TMP/log" --private "$TMP/key.sec" --message 'first record' >/dev/null
"$BIN" checkpoint --dir "$TMP/log" --out "$TMP/old.json" >/dev/null
printf 'second record' >"$TMP/payload.bin"
printf '%s\n' "$PASS" | "$BIN" append --dir "$TMP/log" --private "$TMP/key.sec" --file "$TMP/payload.bin" >/dev/null
VERIFY=$("$BIN" verify --dir "$TMP/log" --public "$TMP/key.pub")
grep -q '"signed_size": 2' <<<"$VERIFY"
"$BIN" prove --dir "$TMP/log" --public "$TMP/key.pub" --index 1 --out "$TMP/inclusion.json" >/dev/null
"$BIN" verify-proof --proof "$TMP/inclusion.json" --public "$TMP/key.pub" >/dev/null
"$BIN" consistency --dir "$TMP/log" --public "$TMP/key.pub" --old "$TMP/old.json" --out "$TMP/consistency.json" >/dev/null
"$BIN" verify-consistency --proof "$TMP/consistency.json" --public "$TMP/key.pub" >/dev/null
if printf 'wrong password\n' | "$BIN" append --dir "$TMP/log" --private "$TMP/key.sec" --message bad >/dev/null 2>&1; then
  echo 'wrong password accepted' >&2
  exit 1
fi
if printf '%s\n%s\n' "$PASS" 'different confirmation' | "$BIN" keygen --prefix "$TMP/mismatch" >/dev/null 2>&1; then
  echo 'mismatched confirmation accepted' >&2
  exit 1
fi
if "$BIN" prove --dir "$TMP/log" --public "$TMP/key.pub" --index 2 --out "$TMP/outside.json" >/dev/null 2>&1; then
  echo 'out-of-checkpoint proof accepted' >&2
  exit 1
fi
cp "$TMP/inclusion.json" "$TMP/tampered.json"
python3 - "$TMP/tampered.json" <<'PY'
import json, sys
p = sys.argv[1]
with open(p, encoding='utf-8') as f:
    value = json.load(f)
value['head_hash'] = 'A' * 43 + '='
with open(p, 'w', encoding='utf-8') as f:
    json.dump(value, f)
PY
if "$BIN" verify-proof --proof "$TMP/tampered.json" --public "$TMP/key.pub" >/dev/null 2>&1; then
  echo 'tampered proof accepted' >&2
  exit 1
fi
if "$BIN" checkpoint --dir "$TMP/log" --out "$TMP/old.json" >/dev/null 2>&1; then
  echo 'existing output overwritten' >&2
  exit 1
fi
echo 'FoxLedger CLI integration: PASS'
