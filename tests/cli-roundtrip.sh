#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
DOTNET_BIN="${DOTNET_BIN:-dotnet}"
CLI="${1:-src/FoxOffice.Cli/bin/Release/net10.0/foxoffice.dll}"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
python3 -c 'import sys; open(sys.argv[1], "wb").write(bytes((i * 17) % 256 for i in range(70000)))' "$TMP/source.bin"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" block-create --output "$TMP/block.foxblock" --bucket 1 --password-stdin "$TMP/source.bin"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" block-inspect --input "$TMP/block.foxblock" --password-stdin --json > "$TMP/block.json"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" block-extract --input "$TMP/block.foxblock" --output-dir "$TMP/block-out" --password-stdin
cmp "$TMP/source.bin" "$TMP/block-out/000-source.bin"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" depth-create --input "$TMP/source.bin" --output "$TMP/depth.foxblock" --bucket 1 --password-stdin > "$TMP/depth-create.json"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" depth-verify --input "$TMP/depth.foxblock" --password-stdin > "$TMP/depth-verify.json"
printf 'foxoffice integration password\n' | "$DOTNET_BIN" "$CLI" block-extract --input "$TMP/depth.foxblock" --output-dir "$TMP/depth-out" --password-stdin
cmp "$TMP/source.bin" "$TMP/depth-out/000-00-original.bin"
if printf 'wrong password\n' | "$DOTNET_BIN" "$CLI" depth-verify --input "$TMP/depth.foxblock" --password-stdin >/dev/null 2>&1; then
  echo 'wrong password was accepted' >&2
  exit 1
fi
python3 -c 'import json,sys; assert len(json.load(open(sys.argv[1]))["entries"]) == 1; assert json.load(open(sys.argv[2]))["valid"] is True' "$TMP/block.json" "$TMP/depth-verify.json"
echo 'FoxOffice CLI integration: PASS'
