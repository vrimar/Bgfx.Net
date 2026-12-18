#!/usr/bin/env bash
set -euo pipefail

if [ "$#" -lt 1 ] || [ "$#" -gt 2 ] || { [ "$#" -eq 2 ] && [ "$2" != "--browser" ]; }; then
    echo "Usage: <symbol table> | $0 <library name> [--browser]" >&2
    exit 1
fi

LIB="$1"
REPO="$(cd "$(dirname "$0")/.." && pwd)"
SOURCES=("$REPO/src/Bgfx.Net/Native/NativeShim.cs")
if [ "${2:-}" = "--browser" ]; then
    SOURCES+=("$REPO/src/Bgfx.Net/Extensions/BrowserWebGpu.cs")
fi

TABLE="$(tr -d '\r')"
EXPECTED="bgfx_init $(sed -nE 's/.*[[:space:]]partial[[:space:]].*[[:space:]](bgfx_net_[a-z0-9_]+)\(.*/\1/p' "${SOURCES[@]}")"

missing=0
for sym in $EXPECTED; do
    if ! grep -Eq "[[:space:]]_?$sym\$" <<<"$TABLE"; then
        echo "$LIB does not define $sym" >&2
        missing=1
    fi
done

if [ "$missing" -ne 0 ]; then
    exit 1
fi

echo "[build-native-check-exports] $LIB defines $(wc -w <<<"$EXPECTED") expected symbols"
