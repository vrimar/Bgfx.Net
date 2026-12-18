#!/usr/bin/env bash
set -euo pipefail
REPO="$(cd "$(dirname "$0")/.." && pwd)"

case "$(uname -s)-$(uname -m)" in
    Linux-x86_64) GENIE="$REPO/external/bx/tools/bin/linux/genie" ;;
    Darwin-*)     GENIE="$REPO/external/bx/tools/bin/darwin/genie" ;;
    MINGW*|MSYS*|CYGWIN*) GENIE="$REPO/external/bx/tools/bin/windows/genie.exe" ;;
    *)            GENIE="" ;;
esac

# bx's x86_64 genie may need a newer glibc than the host has, so check that it starts.
if [ -z "$GENIE" ] || [ ! -x "$GENIE" ] || ! { "$GENIE" 2>&1 || true; } | grep GENie >/dev/null; then
    GENIE_SRC="$REPO/external/genie"
    GENIE="$GENIE_SRC/bin/$( [ "$(uname -s)" = Darwin ] && echo darwin || echo linux )/genie"
    if [ ! -x "$GENIE" ]; then
        if [ ! -f "$GENIE_SRC/makefile" ]; then
            echo "external/genie submodule missing; run 'git submodule update --init external/genie'" >&2
            exit 1
        fi
        # GENie's checked-in gmake.linux makefile hardcodes -m64, which arm64 gcc rejects.
        case "$(uname -m)" in
            aarch64|arm64) sed -i 's/ -m64//g' "$GENIE_SRC/build/gmake.linux/genie.make" ;;
        esac
        echo "[genie] building genie from source ($GENIE_SRC)" >&2
        make -C "$GENIE_SRC" -j"$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 2)" >&2
    fi
fi

exec "$GENIE" "$@"
