#!/usr/bin/env bash
set -euo pipefail
ROOT=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
CC=${CC:-cc}
OUT=${1:-"$ROOT/tools"}
mkdir -p -- "$OUT"
MATH="$ROOT/components/VeraCryFox/math/lifox"
SECURITY="$ROOT/components/VeraCryFox/security/lifox"
"$CC" -O2 -std=c11 -Wall -Wextra -shared -fPIC -I"$MATH" -I"$SECURITY" \
  "$MATH/lifox_math.c" "$SECURITY/lifox_security.c" "$SECURITY/lifox_capi.c" \
  -o "$OUT/liblifox.so"
"$CC" -O2 -std=c11 -Wall -Wextra -Werror -shared -fPIC \
  "$ROOT/components/FoxEntropy/fox_entropy.c" -o "$OUT/libfoxentropy.so"
printf 'Built: %s\n' "$OUT/liblifox.so" "$OUT/libfoxentropy.so"
