#!/usr/bin/env bash
set -euo pipefail

DEFINES="$(cd "$(dirname "$0")/.." && pwd)/external/bgfx/include/bgfx/defines.h"
version="$(sed -n 's/.*BGFX_API_VERSION[[:space:]]*UINT32_C(\([0-9]*\)).*/\1/p' "$DEFINES")"
if [ -z "$version" ]; then
    echo "Could not read BGFX_API_VERSION from $DEFINES." >&2
    exit 1
fi

echo "$version"
