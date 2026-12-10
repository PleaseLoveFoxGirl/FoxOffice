#!/usr/bin/env bash
set -euo pipefail

ROOT=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
DOTNET_BIN=${DOTNET_BIN:-dotnet}
GO_BIN=${GO_BIN:-go}
RID=${RID:-linux-x64}
VERSION=0.6.0
OUTPUT=${1:-"$ROOT/artifacts/FoxSuite-$VERSION-$RID"}
ARCHIVE=${ARCHIVE:-1}

case "$OUTPUT" in ''|/|.) echo 'Refusing unsafe output path.' >&2; exit 2;; esac
mkdir -p -- "$(dirname -- "$OUTPUT")"
PARENT=$(cd -- "$(dirname -- "$OUTPUT")" && pwd)
OUTPUT="$PARENT/$(basename -- "$OUTPUT")"
ARCHIVE_PATH="$OUTPUT.tar.gz"
[[ ! -e "$OUTPUT" && ! -e "$ARCHIVE_PATH" ]] || {
  echo "Output already exists: $OUTPUT or $ARCHIVE_PATH" >&2
  exit 1
}
mkdir -- "$OUTPUT"
trap 'rm -rf -- "$OUTPUT"; rm -f -- "$ARCHIVE_PATH"' EXIT

PQSEAL_BIN=${PQSEAL_BIN:-"$ROOT/components/PQSeal/build/pqseal"}
[[ -f "$PQSEAL_BIN" && -x "$PQSEAL_BIN" ]] || {
  echo 'Set PQSEAL_BIN to a tested Linux x64 pqseal executable.' >&2
  exit 1
}
command -v "$DOTNET_BIN" >/dev/null
command -v "$GO_BIN" >/dev/null
bash "$ROOT/scripts/build-native.sh"

mkdir -p -- "$OUTPUT/tools" "$OUTPUT/cli"
"$DOTNET_BIN" publish "$ROOT/src/FoxSuite.App/FoxSuite.App.csproj" \
  -c Release -r "$RID" --self-contained true -o "$OUTPUT" \
  -p:DebugType=None -p:DebugSymbols=false
"$DOTNET_BIN" publish "$ROOT/src/FoxOffice.Cli/FoxOffice.Cli.csproj" \
  -c Release -r "$RID" --self-contained true -o "$OUTPUT/cli" \
  -p:DebugType=None -p:DebugSymbols=false

install -m 0755 -- "$PQSEAL_BIN" "$OUTPUT/tools/pqseal"
install -m 0755 -- "$ROOT/tools/liblifox.so" "$ROOT/tools/libfoxentropy.so" "$OUTPUT/tools/"
mkdir -p -- "$OUTPUT/cli/tools"
install -m 0755 -- "$ROOT/tools/liblifox.so" "$ROOT/tools/libfoxentropy.so" "$OUTPUT/cli/tools/"
(
  cd "$ROOT/components/FoxLedger"
  CGO_ENABLED=0 "$GO_BIN" build -buildvcs=false -trimpath -ldflags='-s -w' \
    -o "$OUTPUT/tools/foxledger" ./cmd/foxledger
)
chmod 0755 "$OUTPUT/tools/foxledger"

cat >"$OUTPUT/foxoffice" <<'SH'
#!/bin/sh
exec "$(dirname "$0")/cli/foxoffice" "$@"
SH
chmod 0755 "$OUTPUT/foxoffice"

cp -- "$ROOT/README.md" "$ROOT/SECURITY.md" "$ROOT/THIRD_PARTY_NOTICES.md" "$ROOT/LICENSE" "$OUTPUT/"
if [[ -d "$ROOT/licenses" ]]; then cp -a -- "$ROOT/licenses" "$OUTPUT/"; fi

[[ $("$OUTPUT/foxoffice" --version) == "$VERSION" ]]
"$OUTPUT/foxoffice" scan "$OUTPUT/tools/pqseal" >/dev/null
"$OUTPUT/tools/pqseal" --version | grep -q '0.1.0'
"$OUTPUT/tools/foxledger" --help >/dev/null
if command -v ldd >/dev/null; then
  ! ldd "$OUTPUT/tools/pqseal" | grep -q 'not found'
fi

if [[ "$ARCHIVE" == 1 ]]; then
  tar -C "$PARENT" -czf "$ARCHIVE_PATH" "$(basename -- "$OUTPUT")"
fi
trap - EXIT
printf 'Package: %s\n' "$OUTPUT"
[[ "$ARCHIVE" == 1 ]] && printf 'Archive: %s\n' "$ARCHIVE_PATH"
