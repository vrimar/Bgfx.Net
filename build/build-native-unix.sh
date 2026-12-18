#!/usr/bin/env bash
# Builds bgfx-shared-lib + shaderc/texturec/geometryc on Linux or macOS.
#
# Usage: build-native-unix.sh <rid>
# Where <rid> is one of: linux-x64, linux-arm64, osx-x64, osx-arm64
#
# Stages artifacts into artifacts/native/<rid>/ and artifacts/tools/<rid>/.
set -euo pipefail

if [ "$#" -ne 1 ]; then
    echo "Usage: $0 <rid>" >&2
    echo "  rid: linux-x64 | linux-arm64 | osx-x64 | osx-arm64" >&2
    exit 1
fi

RID="$1"
REPO="$(cd "$(dirname "$0")/.." && pwd)"
BGFX="$REPO/external/bgfx"

# Map RID to genie's --gcc flag, make config, build subdir, and platform name.
case "$RID" in
    linux-x64|linux-arm64)
        GCC_FLAG="--gcc=linux-gcc"
        PROJ_DIR=".build/projects/gmake-linux-gcc"
        CONFIG="release64"
        BIN_DIR=".build/linux64_gcc/bin"
        SUFFIX="Release"
        LIB_EXT="so"
        ;;
    osx-arm64)
        GCC_FLAG="--gcc=osx-arm64"
        PROJ_DIR=".build/projects/gmake-osx-arm64"
        CONFIG="release"
        BIN_DIR=".build/osx-arm64/bin"
        SUFFIX="Release"
        LIB_EXT="dylib"
        ;;
    osx-x64)
        GCC_FLAG="--gcc=osx-x64"
        PROJ_DIR=".build/projects/gmake-osx-x64"
        CONFIG="release"
        BIN_DIR=".build/osx-x64/bin"
        SUFFIX="Release"
        LIB_EXT="dylib"
        # bx toolchain.lua defaults macosPlatform to 10.13.6 when _ACTION is
        # "gmake", which clang turns into -target x86_64-apple-macos10.13.6.
        # That overrides MACOSX_DEPLOYMENT_TARGET env vars and makes
        # std::filesystem::absolute "unavailable" (introduced 10.15) — bgfx's
        # vendored glslang uses it. Raise the floor to 11.0.
        GENIE_EXTRA="--with-macos=11.0"
        ;;
    *)
        echo "Unsupported RID: $RID" >&2
        exit 1
        ;;
esac

NPROC="$(getconf _NPROCESSORS_ONLN 2>/dev/null || sysctl -n hw.physicalcpu 2>/dev/null || echo 4)"

echo "[build-native-unix] cd $BGFX && genie --file=$REPO/build/genie.lua $GCC_FLAG ${GENIE_EXTRA:-} --with-shared-lib --with-tools gmake"
cd "$BGFX"
"$REPO/build/genie.sh" --file="$REPO/build/genie.lua" "$GCC_FLAG" ${GENIE_EXTRA:-} --with-shared-lib --with-tools gmake

if [ "$RID" = "linux-arm64" ]; then
    # bx applies x86-only flags to every linux-gcc build, and aarch64 gcc rejects them.
    sed -i 's/ -m64//g; s/ -msse4\.2//g; s/ -mfpmath=sse//g' "$PROJ_DIR"/*.make
    # bx's GCC NEON shuffle uses a compound literal, which -Wpedantic under -Werror rejects.
    sed -i 's/ -Wpedantic//g' "$PROJ_DIR/bx.make"
    if grep -lE -- '-m64|-msse|-mfpmath' "$PROJ_DIR"/*.make; then
        echo "x86-only flags remain in the makefiles above; bx's linux-gcc flags changed" >&2
        exit 1
    fi
fi

echo "[build-native-unix] make -C $PROJ_DIR config=$CONFIG bgfx-shared-lib shaderc texturec geometryc -j$NPROC"
make -C "$PROJ_DIR" "config=$CONFIG" bgfx-shared-lib shaderc texturec geometryc -j"$NPROC"

# Locate produced binaries — bgfx names them <target><Suffix>[.<ext>].
SHARED="$BGFX/$BIN_DIR/libbgfx-shared-lib${SUFFIX}.${LIB_EXT}"
SHADERC="$BGFX/$BIN_DIR/shaderc${SUFFIX}"
TEXTUREC="$BGFX/$BIN_DIR/texturec${SUFFIX}"
GEOMETRYC="$BGFX/$BIN_DIR/geometryc${SUFFIX}"

for f in "$SHARED" "$SHADERC" "$TEXTUREC" "$GEOMETRYC"; do
    if [ ! -f "$f" ]; then
        echo "Expected output missing: $f" >&2
        ls -la "$BGFX/$BIN_DIR" >&2 || true
        exit 1
    fi
done

NATIVE_OUT="$REPO/artifacts/native/$RID"
TOOLS_OUT="$REPO/artifacts/tools/$RID"
mkdir -p "$NATIVE_OUT" "$TOOLS_OUT"

cp -f "$SHARED" "$NATIVE_OUT/libbgfx.${LIB_EXT}"
cp -f "$SHADERC" "$TOOLS_OUT/shaderc"
cp -f "$TEXTUREC" "$TOOLS_OUT/texturec"
cp -f "$GEOMETRYC" "$TOOLS_OUT/geometryc"

chmod +x "$TOOLS_OUT/shaderc" "$TOOLS_OUT/texturec" "$TOOLS_OUT/geometryc"

# Linux shaderc compiles HLSL through d3d4linux: Microsoft's d3dcompiler run under Wine.
if [ "$RID" = "linux-x64" ]; then
    mkdir -p "$TOOLS_OUT/windows"
    cp -f "$BGFX/tools/bin/windows/d3d4linux.exe"      "$TOOLS_OUT/windows/"
    cp -f "$BGFX/tools/bin/windows/d3dcompiler_47.dll" "$TOOLS_OUT/windows/"
fi

# Strip and produce separate .dbg files for the shared lib.
if [ "$LIB_EXT" = "so" ]; then
    SO="$NATIVE_OUT/libbgfx.so"
    objcopy --only-keep-debug "$SO" "${SO}.dbg" || true
    strip --strip-unneeded "$SO" || true
    objcopy --add-gnu-debuglink="${SO}.dbg" "$SO" || true

    if command -v patchelf >/dev/null 2>&1; then
        patchelf --set-soname libbgfx.so "$SO" || true
    fi
elif [ "$LIB_EXT" = "dylib" ]; then
    DY="$NATIVE_OUT/libbgfx.dylib"
    if command -v dsymutil >/dev/null 2>&1; then
        dsymutil "$DY" -o "${DY}.dSYM" || true
    fi
    strip -S "$DY" || true
fi

if [ "$LIB_EXT" = "so" ]; then
    nm -D --defined-only "$NATIVE_OUT/libbgfx.so" | "$REPO/build/build-native-check-exports.sh" libbgfx.so
else
    nm -gU "$NATIVE_OUT/libbgfx.dylib" | "$REPO/build/build-native-check-exports.sh" libbgfx.dylib
fi

echo "[build-native-unix] symbol check OK — $RID artifacts staged."
ls -la "$NATIVE_OUT" "$TOOLS_OUT"
