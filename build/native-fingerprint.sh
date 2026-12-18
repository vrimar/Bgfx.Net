#!/usr/bin/env bash
set -euo pipefail

if [ "$#" -ne 1 ]; then
    echo "Usage: $0 <rid>" >&2
    exit 1
fi

RID="$1"
REPO="$(cd "$(dirname "$0")/.." && pwd)"
cd "$REPO"
inputs="$(mktemp)"
trap 'rm -f "$inputs"' EXIT

# Every input that reaches the binaries belongs here, or a stale build is reused.
{
    git -C "$REPO" ls-tree -r HEAD -- external build/build-native-* build/genie.lua build/genie.sh src/Bgfx.Net/Native .github/workflows/build-native.yml
    case "${RUNNER_OS:-$(uname -s)}" in
        Windows|MINGW*|MSYS*|CYGWIN*)
            vs=$(cygpath -u "$("/c/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe" -latest -property installationPath | tr -d '\r')")
            ls "$vs/VC/Tools/MSVC"
            ls -d "/c/Program Files (x86)/Windows Kits/10/Include"/10.* | sort -V | tail -n 1
            ;;
        Linux)
            gcc --version | sed -n 1p
            ld --version | sed -n 1p
            ldd --version | sed -n 1p
            ;;
        macOS|Darwin)
            xcodebuild -version
            xcrun --show-sdk-version
            ;;
    esac
} > "$inputs"

cat "$inputs" >&2
echo "bgfx-native-$RID-$(git -C "$REPO" hash-object "$inputs")"
