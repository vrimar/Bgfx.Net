# Bgfx.Net

Cross-platform .NET bindings for [bgfx](https://github.com/bkaradzic/bgfx).

| Package | Purpose |
|---|---|
| `Bgfx.Net` | Managed API plus the native bgfx library for every supported RID |
| `Bgfx.Net.Tools` | Compiles shaders at build time; ships `shaderc`, `texturec` and `geometryc` |

## What Bgfx.Net adds to bgfx

- **No `unsafe`**: the API is generated from `bgfx.idl`. No public member takes a pointer, uploads take spans, and strings marshal as UTF-8.
- **Checked handles**: every handle carries a generation, so a destroyed or forged handle throws instead of reaching bgfx.
- **Checked arguments**: view ids, stages, streams and palette indices are checked against `Caps.Limits`, and every refusal throws `BgfxRefusedException` with its reason, in release builds too.
- **`HostBuffer`**: native memory bgfx can keep using for reads, `SetUniformRef` and referencing uploads, locked while bgfx holds it.
- **Thread checks**: calls bgfx allows only on the API thread throw on other threads, and `Frame` throws while the calling thread holds an encoder.
- **Callbacks**: a native shim owns bgfx's callback table, `Frame` rethrows exceptions from your callbacks, and a lost device throws `BgfxDeviceLostException`.
- **No allocation after `Init`**: `Init` sizes every pool from `Caps.Limits` and `BgfxNetLimits`.
- **A patched bgfx**: a fork checks in release builds what upstream bgfx only asserts. See [carried patches](RELEASING.md#carried-patches).
- **Prebuilt natives** for desktop, Android, iOS (NativeAOT) and browser WebGPU in one package.
- **MSBuild shader compilation**: `BgfxShader` items compile incrementally, including DXBC on a linux-x64 host through Wine.

## Supported platforms

| Platform | RIDs | Renderers | Minimum |
|---|---|---|---|
| Windows | `win-x64`, `win-arm64` | D3D12, D3D11, Vulkan, OpenGL, WebGPU | Windows 10 |
| Linux | `linux-x64`, `linux-arm64` | Vulkan, OpenGL, WebGPU, D3D12 (WSL) | glibc 2.35 |
| macOS | `osx-x64`, `osx-arm64` | Metal, Vulkan (MoltenVK), WebGPU | macOS 11 |
| Android | `android-arm64`, `android-x64` | Vulkan, OpenGL ES | API 24 |
| iOS | `ios-arm64`, `iossimulator-arm64` | Metal | iOS 16 |
| Browser | `browser-wasm` | WebGPU | WebGPU support |

- **Android**: set `Init.SwapChain.Nwh` to the `ANativeWindow*`. The APK bundles only the ABIs in the app's `RuntimeIdentifiers`.
- **iOS**: NativeAOT only. Publish with `PublishAot`, or pass `-p:_IsPublishing=true` to a simulator build; other builds warn `BGFXNET002`. Set `Nwh` to a `CAMetalLayer`.
- **Browser**: the page resolves a `GPUDevice` into `Module.preinitializedWebGPUDevice`. Set `Init.PlatformData.Context = Bgfx.ImportPageWebGpuDevice()`. Callbacks are not supported.

## Quick start

```csharp
using BgfxNet;

Bgfx.Init(new Init
{
    Type = RendererType.Vulkan,
    Reset = ResetFlags.Vsync,
    SwapChain = { Nwh = nativeWindowHandle, Width = 1280, Height = 720 },
});
Bgfx.SetViewClear(0, ClearFlags.Color | ClearFlags.Depth, 0x303080ff, 1.0f, 0);
Bgfx.SetViewRect(0, 0, 0, 1280, 720);

while (running)
{
    Bgfx.Touch(0);
    Bgfx.Frame();
}

Bgfx.Shutdown();
```

[samples/Bgfx.Net.Sdl2Sample](samples/Bgfx.Net.Sdl2Sample) runs this with an SDL2 window.

Each release is built against one bgfx commit, which `BgfxBuildInfo.Revision` reports at runtime. Using a different native bgfx library is unsupported.

## Building

Requires the .NET SDK 11 and a C++ toolchain (MSVC, gcc/clang or the Xcode command line tools). On Windows the build also needs Git Bash's `bash` on `PATH`.

```sh
./build/bootstrap.sh                   # submodules; bgfx is the vrimar/bgfx fork
./build/build-native-unix.sh linux-x64 # build-native-win.ps1 on Windows, build-native-android.sh for Android
./build/sync-bindings.sh               # bgfx.idl -> Generated/bgfx.idl.json
./build/run-generator.sh               # emits Generated/*.g.cs
dotnet build Bgfx.Net.sln
```

[RELEASING.md](RELEASING.md) covers versioning and bumping bgfx.

## License

BSD-2-Clause: [LICENSE](LICENSE). Third-party attributions: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
