#!/usr/bin/env bash
set -euo pipefail
REPO="$(cd "$(dirname "$0")/.." && pwd)"

generatorProj="$REPO/src/Bgfx.Net.Generator/Bgfx.Net.Generator.csproj"
idl="$REPO/src/Bgfx.Net/Generated/bgfx.idl.json"

if [ ! -f "$idl" ]; then
    echo "bgfx.idl.json not found at $idl. Run build/sync-bindings.sh first." >&2
    exit 1
fi

echo "[run-generator] Building generator and emitting the bindings"
dotnet run --project "$generatorProj" --configuration Release -- "$idl" "$REPO/src/Bgfx.Net"
