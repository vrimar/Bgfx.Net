# Changelog

All notable changes to this project are documented here; each version's section is its GitHub Release's notes.
Versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html) as [RELEASING.md](RELEASING.md)
describes.

## [0.14.0] - 2026-12-18

A new API, generated from `bgfx.idl`, in which safe C# cannot corrupt bgfx's memory and nothing allocates after `Init`. Every caller needs updating. bgfx moves to API 178, which adds transient textures and frame buffers, reports GPU memory by kind of resource and decodes VP9.

Breaking managed API changes:
- The namespace is `BgfxNet` (was `Bgfx.Net`), so `using BgfxNet;` lets `Bgfx.Frame()` compile without an alias.
- Every method takes its IDL name as an overload set: `Bgfx.Destroy(TextureHandle)`, `Bgfx.SetVertexBuffer(...)`, `Bgfx.Read(...)`, `layout.Add(...)`. The exceptions are `SetViewClearMrt`, the form of `SetViewClear` that takes a palette index per attachment, and the video texture calls below. No public member has a pointer type, so callers need no `unsafe`.
- Handles are 64 bits and carry a 32-bit generation; `default` is invalid. A destroyed or forged handle throws `ArgumentException` instead of reaching bgfx. There is no constructor from an index; `Idx` is read-only and `TryFromBits` restores a stored handle while it is live.
- A texture a frame buffer owns throws `InvalidOperationException` on `Destroy`, and stays valid until the last frame buffer holding it is destroyed. `GetShaderUniforms` hands out a reference per uniform, destroyed like one from `CreateUniform`; `GetTexture` returns the attachment's live handle, or `default` when no caller holds one. A handle from before `Shutdown` stays invalid after the next `Init`.
- There is no public `Memory`: uploads take a `ReadOnlySpan<byte>` (copied), a size and `FillAction<TState>` that fills bgfx's block in place, or a `HostBuffer` reference. `Alloc`, `Copy` and `MakeRef` are gone.
- `HostBuffer` replaces caller-kept pointers for `Read`, `SetUniformRef` and referencing uploads. `Write` and `Fill` throw while bgfx holds it, and references while a read is in flight; `TryCopyTo` returns false until a read lands, and after one fails. `Destroy`, `Read` or a referencing upload inside the buffer's own `Fill`, and `Frame` or `Shutdown` inside any fill callback, throw. While one thread fills a buffer, other threads that write, fill, copy, reference, read into or destroy it throw instead of waiting; `TryDestroy` frees a buffer being filled once its fill returns.
- `Read` refuses a texture without `TextureFlags.ReadBack`, an out-of-range mip or layer, a region short of the whole mip, and a destination smaller than the mip in the larger of the texture's requested and stored formats, in release builds too, throwing `BgfxRefusedException`. It now works on browser WebGPU, completing when the data has landed. A read the backend could not perform, the Noop renderer's included, leaves `HostBuffer.ReadStatus` at `Failed` until the next `Read`.
- Every create returns a live handle or throws `BgfxRefusedException`; none returns `default`. A refused `CreateProgram(..., destroyShaders: true)` leaves the shaders with the caller, and a refused `CreateFrameBuffer` from a size or ratio destroys the texture it created.
- An `Update` that has to grow a `BufferFlags.AllowResize` dynamic buffer when bgfx has no index or vertex buffer left to grow into throws `BgfxRefusedException` (`HandleLimit`) and leaves the buffer as it was; bgfx indexed past its buffer table. `CreateDynamicVertexBuffer`, `CreateDynamicIndexBuffer` and `CreateIndirectBuffer` throw `BgfxRefusedException` (`OutOfRange`) for a buffer past 4 GiB, where bgfx wrapped the size and handed out a smaller buffer that draws read past.
- `AllocTransientVertexBuffer`, `AllocTransientBuffers` and the transient vertex copy-ins throw `BgfxRefusedException` (`HandleLimit`) when bgfx has no vertex layout left for a new layout; bgfx handed out a buffer whose layout the renderer indexed past its layout table.
- `CreateTexture2D`, `CreateTexture3D` and `CreateTextureCube` take no `external`. `CreateTexture2DExternal`, `CreateTexture3DExternal` and `CreateTextureCubeExternal` wrap a texture the backend already created, from a required `external` bgfx uses unchecked; like `SwapChain.Nwh`/`Ndt`, `PlatformData.Context`/`Queue` and `Init.Allocator`, a wrong value is undefined behaviour in native code.
- A short texture upload on create (in debug builds too), texture data on create starting with `TEX\0`, `VDI\0` or `VDF\0`, and a texel update to a video texture are refused, as is a frame buffer with more attachments than bgfx was built for.
- View ids, texture and compute stages, vertex streams and palette indices are checked against `Caps.Limits`, a frame buffer attachment index against the attachments bgfx was built for, and enum arguments and struct fields against their `Count`. `TextureFormat.Unknown` and `UnknownDepth` are refused wherever a format is used, and every enumerated flag field whose value bgfx indexes with (depth test, blend, cull, primitive type, stencil test and ops, sampler filter and compare, reset and swap-chain MSAA) must name one of its values, as must the MSAA `Init` combines from `Reset` and `SwapChain.Flags`, sampler bits cast into `TextureFlags`, and, with `StateFlags.BlendIndependent`, each render target's blend in `SetState`'s `rgba`. `StateBlendFuncRt` takes one blend value per argument and throws for `BlendEquationMax` on render target 3. Markers over 1022 bytes, view names over 248, screenshot paths over 1023 and uniform names over 254 throw, as does setting more than 1023 uniform elements at once. Indirect draws, compute dispatches and swap-chain frame buffers throw `NotSupportedException` when the renderer lacks `DrawIndirect`/`DrawIndirectCount`, `Compute` or `SwapChain`. 32-bit indices, transient or in an index buffer created with `BufferFlags.Index32`, throw `NotSupportedException` when the renderer lacks `CapsFlags.Index32`. `SetTransform`, `SetScissor` and `SetDepthControl` return `TransformCache`, `ScissorCache` and `DepthControlCache` tokens for their cached forms.
- `UpdateTexture2D`, `UpdateTexture3D` and `UpdateTextureCube` throw `BgfxRefusedException` for a mip, side, layer or region outside the texture or a `pitch` shorter than the region's rows (`OutOfRange`), a texture created with data (`TextureImmutable`) and data short of the region (`TextureMemoryShort`), where bgfx copied out of range or dropped the update. `Clear(TextureHandle, ...)`, the four `Blit`s, `CreateFrameBuffer(in SwapChain)`, `UpdateSwapChain` and `Reset(flags, swapChain)` throw for what bgfx only asserted: a depth, compressed or multisampled texture to clear, formats or flags a blit or `SwapChain.Depth` doesn't allow (`Incompatible`), and mips, layers, origins, offsets and pitches outside the resource (`OutOfRange`). An `Update` of a dynamic buffer from a start past its end throws `OutOfRange`; bgfx wrote past its buffer. `SetVertexBuffer` of a transient or dynamic vertex buffer with a layout of another stride throws `Incompatible`; bgfx read past the buffer. A compressed texture update off the block grid throws `Incompatible`, and so does a `SetBuffer` offset that isn't a multiple of 256; a binding past the buffer throws `OutOfRange`. `CreateUniform` and `CreateShader` throw `BgfxRefusedException` (`UniformTypeMismatch`) for a uniform that already exists with another type, where bgfx grew it.
- Flag arguments that set bgfx's reserved bits (`StateBits.ReservedMask`, `TextureBits.ReservedMask`, `SamplerBits.ReservedMask`, `ResetBits.ReservedMask`) throw `ArgumentOutOfRangeException`. An instance stride over `16 × Caps.Limits.MaxInstanceData` bytes throws: `ArgumentOutOfRangeException` from `AllocInstanceDataBuffer` and `GetAvailInstanceDataBuffer`, `ArgumentException` from the instance copy-ins, and `BgfxRefusedException` (`Incompatible`) from `SetInstanceDataBuffer` of a vertex or dynamic vertex buffer; Direct3D wrote past a stack array. A transient `SetIndexBuffer` whose `firstIndex` is past the buffer throws, and with the default count draws only the indices from `firstIndex` on, as an index buffer's does. `VertexLayout.Add` and `Skip` throw on a layout never begun. A `TransformCache`, `ScissorCache` or `DepthControlCache` from an earlier frame throws instead of naming this frame's entry. `CreateUniform` and `RequestScreenShot` throw for text containing U+0000. `SetUniform`, `SetViewUniform`, `SetFrameUniform` and `SetUniformRef` throw `ArgumentException` for a uniform created at another `UniformFreq`, and `SetViewClear` for a depth outside 0 to 1. After `Init`, `RenderFrame` throws on any thread but the one that last called it before `Init`, and always when none did, since bgfx then renders on its own thread. `CreateTexture2DExternal`, `CreateTexture3DExternal` and `CreateTextureCubeExternal` throw `NotSupportedException` when the renderer lacks `CapsFlags.TextureExternal`.
- A texture used as `SwapChain.Depth` stays alive while the swap chain uses it, after `Destroy` too; one a frame buffer owns becomes invalid when the last swap chain or frame buffer holding it lets go. From the frame after a frame buffer is destroyed, views and `SetDebug` still targeting it draw to the back buffer instead of into a frame buffer that reuses its index; draws in the frame of the destroy still land in it.
- Calls bgfx restricts to the API thread (`Frame`, `Reset`, `Shutdown`, debug text, screenshots, `SetDebug` and the global draw calls) throw elsewhere, and inside a `BgfxCallback` method, where bgfx is mid-frame.
- `Shutdown` waits for the calls other threads have in flight to return, and calls that start meanwhile throw `InvalidOperationException`, so a thread blocked inside a fill callback blocks `Shutdown`.
- Calls that take bgfx's locks (creating, updating, destroying or querying resources, `GetStats`, `TryBegin`, view setters), `Init`, `Frame`, `Shutdown` and `Reset` throw `InvalidOperationException` when called from a `BgfxCallback` method, since bgfx may hold those locks, and after `Init` on a render thread of the app's own that isn't the API thread, since `Frame` holds them while it waits for `RenderFrame`; `TryDestroy` returns false in both. `GetCaps`, `GetRendererType`, `IsTextureValid`, `IsVideoCodecValid` and host-buffer creation and destruction work, during `Init` and `Shutdown` too.
- `TryBegin` replaces a null `Begin`; `Frame` throws while the calling thread holds an encoder, and a second `Dispose` does nothing. `Frame` waits for other threads to end their encoders and for a moment when no transient-buffer write, and no call that uses a handle, is in flight, so a handle destroyed meanwhile throws `ArgumentException` in that call instead of reaching bgfx freed; a `Destroy` racing a `CreateFrameBuffer(..., destroyTexture: true)` or `CreateProgram(..., destroyShaders: true)` that takes the same handle either throws or makes the create throw. `TryBegin` waits while `Frame` runs unless a transient-buffer write is in flight, and `TryBegin` while `Frame` waits for an encoder the calling thread holds throws.
- `Init(in Init, BgfxCallback?, in BgfxNetLimits)` replaces `Init.Callback`. `Init` returns nothing: when bgfx doesn't initialize it throws `BgfxRefusedException` (`InitHeadlessSize` or `InitRendererFailed`), or rethrows an exception a callback threw meanwhile. `Init.Allocator`, `SwapChain.Nwh`/`Ndt` and `PlatformData.Context`/`Queue` are `nint`. On browser, where bgfx can't call into managed code, a callback throws `PlatformNotSupportedException`.
- A fatal error other than a debug check or a lost device aborts after `BgfxCallback.Fatal` runs. A lost device makes `Frame` throw `BgfxDeviceLostException`; other callback exceptions are rethrown by `Frame`.
- Strings go in as `ReadOnlySpan<char>` or UTF-8 bytes and marshal as UTF-8; native strings come back as UTF-8 spans. `DbgTextPrintf` prints its text verbatim and cuts it at 511 bytes.
- A span `SetUniform` without `num` sets every element the uniform declares. `BgfxNetLimits` pools hold at most 65535, a negative size throws, and a full one throws `BgfxPoolExhaustedException`, whose `Limit` names the field to raise.
- `BgfxRefusedException`, `BgfxPoolExhaustedException` and `BgfxDeviceLostException` derive from `BgfxException`. A `BgfxRefusedException`'s `Reason` and message say why bgfx refused, in release builds too.
- A field left at `default` means bgfx's default, with no native call, so `new Init()`, `new SwapChain()` and `new Attachment()` are `default`; the `Init`, `SwapChain`, `PlatformData` and `InitLimits` constructors are gone. Where zero is a value of its own the field is nullable and null is bgfx's default: `Init.Type` and `BackendType` (automatic), `Capabilities` (all), `Debug` and `Profile` (on in a debug build of bgfx), `Fallback` (true), `InitLimits.NumDrawCallPeakFrames` and `NumTransientKeepFrames` (60 each), `SwapChain.FormatColor`, `ColorSpace` and `FormatDepthStencil` (in `Init`, BGRA8 and D24S8; on `Reset` and a window frame buffer, picked by bgfx or kept from `Init`), `Attachment.Access` (`Write`) and `Flags` (`AutoGenMips`). A zero `InitLimits` size, `SwapChain.NumBackBuffers` or `Attachment.NumLayers` is bgfx's default too. An unset `Init.SwapChain` size stays 0×0 instead of 1280×720, and the main swap chain gets no depth only from an explicit `FormatDepthStencil = TextureFormat.Count`. `SetImage` takes a `TextureFormat?`, null keeping the texture's own format.
- Stats are copied out: `GetStats()`, `GetViewStats(Span<ViewStats>)`, `GetEncoderStats(Span<EncoderStats>)`. The last two throw off the API thread, since `Frame` frees or rewrites what they copy.
- Flag parameters take flag enums, and texture creation takes `TextureFlags` and `SamplerFlags` separately. Eight-bit flag enums (`DiscardFlags` and five others) are `byte`-backed.
- Flag enums hold only flag values, so they print by name (`StateFlags.WriteB.ToString()` is `WriteB`). Field shifts, and the masks of fields with no named values (`AlphaRef`, `PointSize`, `FuncRef`, `FuncRmask`, `MipCount`, `BorderColor`, `Fullscreen`, `Reserved`), are constants on `StateBits`, `StencilBits`, `TextureBits`, `SamplerBits`, `ResetBits` and `SwapChainBits`: `StateBits.BlendShift` is an `int`, `StateBits.AlphaRefMask` a `StateFlags`. `StencilFlags.None`, which was 0xff00, is `StencilFlags.Default`.
- Nested structs are named `CapsLimits`, `CapsGPU` and `InitLimits`.
- `BgfxBuildInfo.Revision` and `ApiVersion` are read-only fields instead of constants, so a new bgfx pin changes no public API.
- `Stats.TextureMemoryUsed` and `RtMemoryUsed` are gone; `Stats.GpuMemoryUsedByType[MemoryType.Texture]` and `[MemoryType.RenderTarget]` replace them. The new `CapsFlags.TextureAliasing` takes bit 15, so every `CapsFlags` value from `TextureCubeArray` on moves up one bit.

New:
- Video decoding: `CreateVideoTexture(..., VideoCodec, parameterSets, ...)` and `UpdateVideoTexture(handle, presentationTimeUs, bitstream, accessUnits)`, with `IsVideoCodecValid` taking a `VideoChroma`.
- `TryCreateDynamicIndexBuffer`, `TryCreateDynamicVertexBuffer`, `TryCreateTexture2D` (without data) and `TryCreateFrameBuffer` (from textures) return false, without allocating, where their throwing forms throw, for refusals a caller expects, such as a full handle pool.
- `IBgfxHandle<T>`, which every handle type and `HostBuffer` implement, so code generic over handles can call `T.Destroy(handle)`, `T.TryDestroy(handle)` and `T.IsLive(handle)`. `Bgfx.IsLive(handle)` says whether a handle was created in this session and not destroyed since, and `Bgfx.TryDestroy(handle)` returns false instead of throwing when it was not, or bgfx is not initialized; a texture a frame buffer owns still throws.
- `HostBuffer.ReadStatus`: `None`, `Pending`, `Done` or `Failed`, held until the next `Read`.
- The package ships `Bgfx.Net.xml`, so IntelliSense shows the docs. bgfx's C names in them become C# references: `BGFX_*` flags their enum members, shifts and field masks their `*Bits` constants, `UINT16_MAX` and its kin `MaxValue`, `BGFX_INVALID_HANDLE` `default`.
- `Bgfx.IsApiThread`: whether the calling thread is the one that called `Init`.
- `SetUniformRef` through `HostBuffer`, an overridable `BgfxCallback.ParallelFor`, `VertexLayout.Has`, `GetOffset`, `GetStride` and `GetSize`, transient copy-in overloads, and blend helpers such as `Bgfx.StateBlendAlpha`.
- A `BgfxCallback.ParallelFor` override must run every element of bgfx's job exactly once, in ranges of at most `grain`: `ParallelJob.Run` throws for a range outside the job or overlapping one already run, an override that runs none of it leaves Bgfx.Net to run the whole job, and one that runs only part of it fails fast.
- `VertexLayout.End` returns the layout, as `Begin`, `Add` and `Skip` do, so a layout can be built and stored in one expression. `Add` and `Skip` throw after `End`, and a layout must be ended to create a buffer, allocate transient vertices or convert vertices. `VertexConvert` throws `ArgumentException` for an attribute the running renderer sizes past the layout's stride, as one built with `Begin` for another renderer can be; bgfx wrote past the span.
- `Stats.GpuMemoryUsedByType`, indexed by the new `MemoryType`, and `Stats.GpuMemoryReusable`, the memory the renderer keeps for reuse; either is `-long.MaxValue` where the renderer doesn't report it. `ViewStats.NumCalls` counts the blits, dispatches or draws submitted to a view.
- `VideoCodec.VP9`, and video decoding on Android's Vulkan renderer through MediaCodec.
- Transient textures and frame buffers: `AllocTransientTexture2D`, `AllocTransientTexture3D`, `AllocTransientTextureCube` and `AllocTransientFrameBuffer` return handles that last until the next `Frame`. bgfx frees them itself, so `Destroy` and `TryDestroy` throw `InvalidOperationException`, and hands one out again in a later frame for the same arguments. A transient texture has memory only while the views that use it run, shared with others whose uses don't overlap where the renderer has `CapsFlags.TextureAliasing`, so only views write it: its flags must make it a render target, compute image or blit destination and not `ReadBack`, and `UpdateTexture2D`, `3D`, `Cube`, `Clear`, `SwapChain.Depth` and `CreateFrameBuffer` throw `BgfxRefusedException` (`Incompatible`) for one. A texture attached to a transient frame buffer can't later be owned by a frame buffer through `destroyTexture`, and one a frame buffer owns can't be attached, both throwing `InvalidOperationException`, since bgfx would free it unseen. `InitLimits.NumTransientKeepFrames` sets how many frames bgfx keeps one no frame allocates, and `Stats.TransientTextureMemoryUsed` and `Aliased` report their memory.
- Not exposed: `GetDirectAccessPtr`, because bgfx gives no extent.

Native:
- Every native build gains the `bgfx_net` shim, which owns bgfx's callback table and an interop layout table that `Init` checks.
- The bgfx fork carries release-mode checks for `read`, texture creation and the frame buffer attachment count and index, a read completion word, the frame a submission is due, a frame buffer destroy that reports the textures it took along, `bgfx_net_release`, the reason for each refusal, a refused dynamic buffer grow, the refusal, before it grows any other uniform, of a shader declaring a uniform bgfx can't create (it crashed on use), a refused dynamic vertex buffer create that leaks no vertex layout, a transient vertex buffer refused for want of a vertex layout instead of handed out with an invalid one, in debug builds too, a lock around every view setter, `ResetView` and `SetViewOrder`, so threads setting different views no longer corrupt bgfx's memory, release-build refusals for out-of-range dynamic buffer and texture updates, blits, texture clears and swap-chain depths, draw counts clamped to the buffer from the first index, a reference on `SwapChain.Depth`, views and the debug frame buffer cleared when their frame buffer's index is freed, the swap-chain depth texture bgfx destroys, `IsTextureValid` refusing a width or height past `maxTextureSize`, refused compute bindings outside the buffer, a refused uniform type change, the uniform frequency for the managed check, refused texture update pitches shorter than a row, with longer pitches repacked to tight rows before the renderers that convert or swizzle read them, refused dynamic and indirect buffers past 4 GiB, refused instance strides past `BGFX_CONFIG_MAX_INSTANCE_DATA_COUNT` vec4s, and release-build refusals of transient textures no view writes or read back, of transient frame buffer attachments before bgfx indexes with them, and of texel updates, clears and swap-chain depths of a transient texture. `Init` also checks that bgfx's C++ enum values match the managed enums.

Shader tools (Bgfx.Net.Tools):
- Two `BgfxShader` items with the same `Out`, compared without case, fail the build with `BGFXNET104` instead of compiling both into one file.

bgfx changes:
- Vulkan: vsync works on window swap chains, and a swap chain without a current frame buffer is no longer rendered to.
- A frame buffer destroyed while bound is resolved on Direct3D 11, Direct3D 12 and OpenGL, and its attachments go back to their sampled layout on Vulkan.
- Direct3D 12: draws that reuse a binding set no longer skip its resource transitions.
- OpenGL ES: window frame buffers with MSAA or depth no longer present black.
- External texture views work on OpenGL and Vulkan, and libEGL stays loaded on Linux.
- Metal: compute shaders write images of every storage format and read them as the device's read-write tier allows, and H.264 decoding can start at an open GOP.
- Metal and WebGPU: a window resized before `Reset` keeps presenting at its swap chain's size, and video decoding carries on across a change of the video's size.

bgfx fixes carried on the fork:
- New: the MediaCodec decoder types its NDK imports past API 24 by hand, so the Android natives, built for API 24, compile.
- Dropped: the Windows ARM64 shaderc build from v0.11.0, which upstream merged.
- Kept: the two shaderc fixes from v0.9.0.

bgfx pin: dac4d923893c3c1ab7cd9fbfabc7210d0114f6c1 (bgfx.net branch: upstream 991098b5e plus the three fixes above and the fork patches above), BGFX_API_VERSION 178. bx and bimg stay at 733a128 and 38ceda5.

## [0.13.0] - 2026-12-08

bgfx moves to API 175: swap chains can present in wide-gamut and HDR color spaces, and render targets can be transient.

Breaking (binary):
- `Caps` gains `ColorSpace` ahead of `Formats`, and `SwapChain` gains `ColorSpace` after `FormatColor`, so both change layout. The managed API is unchanged, but `Bgfx.Net` and its native library must come from the same release.

New:
- `SwapChain.ColorSpace` picks the color space the swap chain presents in: `ColorSpace.DisplayP3`, `ScRgb` (with `TextureFormat.RGBA16F`), or `Bt2100Pq` and `Bt2100Hlg` (with `TextureFormat.RGB10A2`). `Caps.ColorSpace[n]` is nonzero for each one the window can present in, and one it can't is ignored. `ColorSpace.Count`, which `InitCtor` sets, keeps the `SwapChainFlags.Hdr10` behaviour; a zeroed `SwapChain` asks for `ColorSpace.Srgb`.
- `TextureFlags.RtTransient`: a render target whose contents live only within a render pass, never loaded or stored (a multisampled one is still resolved). Metal, Vulkan and WebGPU skip allocating its memory where they can.
- `PciIdFlags.Imagination` and `PciIdFlags.Qualcomm`.

Shader tools (Bgfx.Net.Tools):
- Vertex shaders can write `gl_PointSize`. SPIR-V and Metal output it; other targets ignore it.

bgfx changes:
- Metal: iOS 16 no longer renders a black screen, which it did because no uniform or texture was reflected there.
- Metal: the iOS simulator no longer aborts on packed 16-bit texture formats, which it emulates as BGRA8, and doesn't report sRGB `R8` and `RG8`.
- Vulkan: resizing no longer crashes on a null frame buffer, a failed swap chain update or semaphore creation is reported rather than crashing, surface creation is retried after a failure, up to 16 GPUs are enumerated, and a failed allocation is not recycled.
- Metal and Vulkan: `ClearFlags.Discard*` on a multisampled attachment resolves it without storing its samples.
- OpenGL: OpenGL ES 3.1 is detected at runtime, a shader with a large source no longer overflows the stack, and compute bindings are clamped to the storage block limits.

bgfx fixes carried on the fork:
- Kept: all three from v0.12.0, none of them merged upstream yet.

bgfx pin: 332d17adc66bdcdd421412215b798ed90b86d6c3 (bgfx.net branch: upstream 614b87a79 plus the three fixes above), BGFX_API_VERSION 175. bx moves to upstream 733a128; bimg stays at 38ceda5.

## [0.12.0] - 2026-11-25

Breaking release: bgfx moves to API 172, where a view's stats are split by the kind of work submitted to it.

Breaking managed API changes:
- `Stats.NumViews` is renamed `NumViewStats`. A view has one `ViewStats` entry for each kind of work submitted to it, told apart by the new `ViewStats.Type` (`ViewStatsType.Blit`, `Compute` or `Draw`), so the same `ViewStats.View` can appear up to three times.

New:
- `PlatformData.Queue` takes a Metal command queue as well as a Direct3D 12 one, so bgfx submits on the app's queue. `InternalData.Queue` returns the queue bgfx uses on Direct3D 12 and Metal.
- Metal: `FrameFlags.DebugCapture` writes a `.gputrace` file when Xcode isn't attached and `MTL_CAPTURE_ENABLED=1` is set.
- Compute shaders can use two-channel 16- and 32-bit float, integer and unsigned images, and Metal reports `RG11B10F` as writable from compute.

Shader tools (Bgfx.Net.Tools):
- shaderc records which `i_dataN` each instance input is in SPIR-V and WGSL shaders, so Vulkan and WebGPU bind it by index rather than by position. Shaders built by earlier shaderc still load.
- texturec reads and writes PFM images, writes EXR as `RGBA32F` as well as `RGBA16F`, and decodes an EXR without an alpha channel as opaque.
- geometryc builds with meshoptimizer 1.3.

bgfx changes:
- Instanced draws on Vulkan, OpenGL, Metal and WebGPU feed each `i_dataN` to the input the shader declares for it, rather than assuming instance inputs follow the vertex attributes.
- OpenGL maps depth to 0..1 with `ARB_clip_control` where the driver has it, instead of patching every vertex shader.
- Render passes and MSAA resolves cover only the rect a view renders into, leaving the rest of the frame buffer as it was.
- Uploading to and reading back a 3D texture's slices work on every renderer.
- Metal: updating an index buffer no longer writes past its end, buffers still alive at shutdown are freed, a buffer at the last stage is bound, and a compute view that follows a blit gets a compute encoder.
- Direct3D 11: a blit between a buffer and a texture no longer conflicts with the bound frame buffer, a clear covers every layer of a layered attachment, and `Init.Capabilities` without `CapsFlags.TextureDirectAccess` turns direct texture access off.

bgfx fixes carried on the fork:
- Dropped: VK/WebGPU compute-only views in the view stats, which upstream's per-type view stats cover.
- Kept: the two shaderc fixes from v0.9.0, and the Windows ARM64 shaderc build from v0.11.0.

bgfx pin: 225dfd041c3174b87a5674f91c93c8549448c7be (bgfx.net branch: upstream 3fe177f61 plus the three fixes above), BGFX_API_VERSION 172. bx and bimg move to upstream b8ee10a and 38ceda5.

## [0.11.0] - 2026-11-20

Breaking release: `Bgfx.Net` targets .NET 11 only, and the package adds iOS, Linux arm64 and Windows arm64.

Breaking:
- `Bgfx.Net` targets `net11.0` instead of `net10.0`. A project on .NET 10 stays on 0.10.x.

New:
- iOS: `ios-arm64` and `iossimulator-arm64`, with the Metal renderer, from iOS 16. bgfx ships as a static library that the app links directly, which only NativeAOT can do: set `PublishAot` and publish the app. Any other build warns with `BGFXNET002`, and its first bgfx call throws `DllNotFoundException`. Set `Init.SwapChain.Nwh` to a `CAMetalLayer`.
- `linux-arm64` and `win-arm64` natives, and `Bgfx.Net.Tools` ships shaderc, texturec and geometryc for both hosts. A linux-arm64 host cannot compile DXBC shaders.
- `DiagnosticFlags.DrawValidation`: a debug build of bgfx with `Init.Debug` set asserts when a fragment shader output's type doesn't match the frame buffer attachment it writes.

Shader tools (Bgfx.Net.Tools):
- `varying.def.sc` can give `gl_FragData[N]` a type other than `vec4`, such as `uvec4 gl_FragData[1];` for an integer attachment.
- shaderc's preprocessor expands named variadic macro parameters correctly.
- texturec writes EXR files with a correct offset table and orientation, and decodes images with stb_image 2.32.

bgfx changes:
- Integer color attachments clear correctly, and Direct3D 11 and 12 no longer blend them.
- Metal times compute views.
- Resources still alive at shutdown are freed.

bgfx fixes carried on the fork:
- New: shaderc builds for Windows ARM64.
- Kept: VK/WebGPU compute-only views in the view stats, and the two shaderc fixes from v0.9.0.

Packaging:
- Every release first builds an iOS app against the packed `Bgfx.Net` with NativeAOT, links it for a device, and renders with Noop and Metal on the iOS simulator. The shader tools are also checked on Windows and Linux arm64.

bgfx pin: 7068c26229e7be611ac0572c0ed41074daaab4eb (bgfx.net branch: upstream f3bd091b4 plus the four fixes above), BGFX_API_VERSION 170. bx and bimg move to upstream fcaf6fd and b58f8e5.

## [0.10.0] - 2026-11-16

Breaking release: bgfx moves to API 169, where transient buffers grow on demand and Direct3D 12 is the default renderer on Windows. Shaders compiled by this release's shaderc load only in this release's `Bgfx.Net` or later.

Breaking managed API changes:
- `Init.Limits` and `Caps.Limits` rename `MaxTransientVbSize` and `MaxTransientIbSize` to `MinTransientVbSize` and `MinTransientIbSize`. Transient buffers start at that size and grow on demand.

Behaviour changes:
- On Windows, an `Init` that leaves `Type` at `RendererType.Count` gets Direct3D 12 instead of Direct3D 11, and Windows 10 is the minimum. Set `RendererType.Direct3D11` to keep the old renderer.
- Blits between a buffer and a multisampled texture are rejected, and a depth texture or one created with `TextureFlags.MsaaSample` can only be blitted a whole mip at a time.

New:
- `Init.Diagnostics` takes `DiagnosticFlags`: `Verbose`, `GpuValidation` and `SyncValidation` turn on more of the debug layer and need `Init.Debug`; `Serialize` waits for the GPU after each command buffer.
- `Init.BackendType` picks the native API a layered renderer (WebGPU) runs on.
- `PciIdFlags.Google`.
- `ResetFlags.TransparentBackbuffer` works on Direct3D 11 and 12 (through DirectComposition), Metal and WebGPU.

Shader tools (Bgfx.Net.Tools):
- shaderc writes shader binary version 14, which stores uniform array sizes in 16 bits, so arrays of more than 255 elements compile. This release's `Bgfx.Net` still loads shaders built by earlier shaderc; earlier `Bgfx.Net` cannot load shaders built by this one.
- shaderc's preprocessor is faster.
- texturec decodes PNGs under 8 bits per channel, grayscale images decoded to a color format, HDR images built with GCC 15, and compressed images that aren't a multiple of the block size correctly, and no longer overflows on very large images.

bgfx changes:
- Direct3D 12, Vulkan and WebGPU: mip generation, blit and swap chain fixes, and cube and MSAA cube render targets resolve correctly.
- Integer color attachments blend and clear correctly, including partial clears on Metal and WebGPU.
- Vulkan: vsync turns off on drivers without the IMMEDIATE present mode, aliased lines use Bresenham rasterization, and zero-area swap chains are deferred.
- Direct3D 12: wireframe and a scratch descriptor heap overflow are fixed.
- Metal: anisotropy without a main swap chain, depth texture sampling and user uniforms are fixed, and float32 and RGB9E5 formats generate mips.
- GL and GLES: texture to buffer blits, image layer binding, the ASTC probe and EGL swap chain contexts are fixed.
- WebGPU: bind group, callback and browser fixes.
- Texture copies and sampling on Mali are fixed.

bgfx fixes carried on the fork:
- Kept: VK/WebGPU compute-only views in the view stats, and the two shaderc fixes from v0.9.0.
- The WGPU external device through `PlatformData::context` has landed upstream and is no longer carried.

Packaging:
- The Android libraries are still built for API 24 (Android 7.0), though bx now defaults to API 34.

bgfx pin: c1340445ea150112f52393ef1cd586e735fa60fb (bgfx.net branch: upstream 3aab3201a plus the three fixes above), BGFX_API_VERSION 169. bx and bimg move to upstream 93ab098 and f091e14.

## [0.9.3] - 2026-11-04

Fix release for the shader tools; `Bgfx.Net` is unchanged apart from its version.

Shader tools (Bgfx.Net.Tools):
- shaderc, texturec and geometryc move from `runtimes/<rid>/native/` to `tools/<rid>/` in the package, so they no longer get copied into the build and publish output of the app that references it. A project that hard-codes a path into the package must use `$(BgfxShaderC)`, `$(BgfxTextureC)` and `$(BgfxGeometryC)` instead.

Packaging:
- When the bgfx pin, native build scripts and compilers are unchanged, a release reuses the earlier build's win-x64, linux-x64 and osx binaries (bgfx and the shader tools) instead of rebuilding them, so they stay byte-identical across those releases. Android and browser-wasm still rebuild every release.

bgfx pin: unchanged from 0.9.0, 028ed92929fd123fec638f9325ba14dfaf163ad2, BGFX_API_VERSION 167.

## [0.9.2] - 2026-11-04

Fix release for the shader tools; `Bgfx.Net` is unchanged apart from its version.

Shader tools (Bgfx.Net.Tools):
- A project that only references the package and adds `BgfxShader` items now compiles on Windows, Linux and macOS. Two bugs stopped it on every OS:
  - On .NET SDK 10 the package's props ran before the SDK defined its RID, so the tool paths had no RID in them and shaderc was "not found".
  - On Linux and macOS each tool sits in a folder of its own name, `native/shaderc/shaderc`, but the props pointed at the folder.
- `BgfxShaderC`, `BgfxTextureC` and `BgfxGeometryC` now get their defaults in the package's targets, not its props. Setting them in your project still overrides them; reading them in your project's own properties now finds them empty.
- Every release first builds a consumer project against the packed tools on Windows, Linux and macOS.

bgfx pin: unchanged from 0.9.0, 028ed92929fd123fec638f9325ba14dfaf163ad2, BGFX_API_VERSION 167.

## [0.9.1] - 2026-11-04

Fix release for the shader tools; `Bgfx.Net` is unchanged apart from its version.

Shader tools (Bgfx.Net.Tools):
- `BgfxCompileShaders` compiles on a Windows host. The default `BgfxShaderIncludePath` ends in a backslash, which escaped the closing quote of shaderc's `-i`, so every shader failed with "Could not open include file 'bgfx_shader.sh'". A path you set yourself may end in a backslash too.

bgfx pin: unchanged from 0.9.0, 028ed92929fd123fec638f9325ba14dfaf163ad2, BGFX_API_VERSION 167.

## [0.9.0] - 2026-10-30

Breaking release: bgfx moves to API 167, which reports MSAA support per sample count. On Linux, shaderc's Direct3D shaders now declare only the uniforms they read, and shaderc rejects instance data on the wrong semantic.

Breaking managed API changes:
- `CapsFormatFlags` gains `TextureFramebufferMsaaX2`, `X4`, `X8` and `X16`, one per sample count a format can render at. `TextureFramebufferMsaa` is now the mask of all four, so `(caps & TextureFramebufferMsaa) == TextureFramebufferMsaa` asks for every count: test the count you render at instead.
- `TextureMsaa`, `TextureMipAutogen`, `TextureBackbuffer` and `TextureVideoDecodeDst` each move down one bit; anything that stored them as numbers must be rebuilt.

Shader tools (Bgfx.Net.Tools):
- shaderc fails a `varying.def.sc` that puts `i_data<N>` on any semantic but `TEXCOORD<31-N>`, on every backend. Direct3D binds instance data by that semantic alone, so a mismatch drew from the mesh's own vertex stream on Windows and correctly everywhere else.
- On Linux, shaderc's Direct3D shaders declare only the uniforms they read, as a Windows-hosted build's do. d3d4linux reported every uniform as used, so each shader carried bgfx's whole predefined block, about 700 bytes of constant buffer per stage on every draw.
- shaderc's default Metal profile is MSL 3.0, and profiles older than MSL 2.0 are gone.

bgfx changes:
- MSAA requests are clamped to what each format supports.
- Lower submit and upload overhead on D3D11, D3D12, Vulkan and WebGPU.
- Transient buffers no longer misreport space after wrapping, and D3D12 releases resources sooner.
- Vulkan: descriptor pool exhaustion and occlusion query stalls are fixed, and GPU memory and viewport layer arrays are reported on devices without the EXT extensions.
- GL and GLES: window swap chains pace to vsync, with MSAA and sRGB back buffers fixed.
- WebGPU: the main swap chain follows a new window on reset, and an expired canvas texture is no longer rendered into on Emscripten.
- `gl_NumWorkGroups` is predefined in non-GLSL compute shaders.

bgfx fixes carried on the fork:
- New: the two shaderc fixes above.
- Kept: VK/WebGPU compute-only views in the view stats, and the WGPU external device through `PlatformData::context`.
- The other three WGPU/WebGL fixes carried in v0.8.0 have landed upstream.

bgfx pin: 028ed92929fd123fec638f9325ba14dfaf163ad2 (bgfx.net branch: upstream 376ed1b10 plus the four fixes above), BGFX_API_VERSION 167. bx and bimg move to upstream 0e5bbca and 9bfbd64.

## [0.8.0] - 2026-10-20

Breaking release: bgfx moves to API 166, the Vulkan swap chain now uses a format and composite alpha the surface supports, which fixes black frames on Android, and the Android libraries are 16 KB page-aligned.

Breaking managed API changes:
- `CapsFlags` from `PrimitiveId` up each move one bit to make room for `LowLatency`; anything that stored them as numbers must be rebuilt.
- `Stats` gains seven `Latency*` fields after `WaitSubmit`, so every field after them moves.

New:
- `ResetFlags.LowLatencyOn`/`LowLatencyBoost` and `CapsFlags.LowLatency`: NVIDIA Reflex on Windows, with its timings in `Stats.LatencySleep`, `LatencyTotal`, `LatencySimulation`, `LatencyRenderSubmit`, `LatencyPresent`, `LatencyQueue` and `LatencyGpu`.
- Vulkan falls back to a swap-chain format and composite alpha the surface lists. Android surfaces offer neither bgfx's default BGRA8 nor opaque composite alpha, so every frame there rendered black; pass `TextureFormat.Count` as `SwapChain.FormatColor` on reset to keep the format bgfx chose.
- The main window follows a new native window handle on every renderer, and Android recreates its main EGL surface.
- Vulkan HDR10, and HDR10 colour space fixes on D3D11 and D3D12.
- Fixes for draws and dispatches whose dynamic buffer grows later in the same frame, sampling MSAA depth, 3D texture conversion, D3D11 multi-window vsync, Vulkan GPU selection, Metal occlusion queries, and resource creation after device removal.

Packaging:
- The android-arm64 and android-x64 libraries are linked with 16 KB page alignment, which Android 15 devices with 16 KB pages need, whatever NDK builds them; the build fails if a segment comes out below 16 KB.

bgfx fixes carried on the fork:
- The five fixes from v0.7.0: VK/WebGPU compute-only views in the view stats, and the four WGPU/WebGL fixes. None has landed upstream.

bgfx pin: 1f5b2c84a2c755d8103da97dbbeca1b6de703238 (bgfx.net branch: upstream 10a105be8 plus the five fixes above), BGFX_API_VERSION 166. bx and bimg move to upstream dd261e2 and 34cb73b.

## [0.7.1] - 2026-10-17

- Bgfx.Net.Tools ships Microsoft's d3dcompiler beside the linux-x64 shaderc, so DXBC shaders build under Wine.

## [0.7.0] - 2026-10-16

Breaking release: bgfx moves to API 165, and the fork carries a fix that times compute-only views on Vulkan and WebGPU.

Breaking managed API changes:
- `CapsFlags` from `SwapChain` up each move one bit to make room for `ShaderF16`; anything that stored them as numbers must be rebuilt.
- `SetTextureView` and its encoder form take `lodMin` and `lodMax`, in quarter-mip steps relative to `firstMip`; pass `0, byte.MaxValue` for the previous behaviour.
- `Init.Limits` gains `MinViews` and `MinUniformCacheSize`, and `Caps.Limits` gains `MinUniformCacheSize`, so both structs change layout.

New:
- `CapsFlags.ShaderF16`: 16-bit floats are supported in shaders.
- `TextureFlags.MipCountShift`/`MipCountMask`: an explicit mip count, which overrides `hasMips` when set.
- bgfx 165 sizes its view storage, handle tables, sort keys and uniform cache by use, up to 4096 view ids; `Init.Limits.MinViews` and `MinUniformCacheSize` reserve ahead.

bgfx fixes carried on the fork:
- VK/WebGPU: a view that only runs compute shows in the view stats, so its GPU time is measured.
- The four WGPU/WebGL fixes from v0.6.0. The WGPU 32-bit build fix landed upstream and is no longer carried.

bgfx pin: 8da274db00b8b959c65f974a690b0f6247241674 (bgfx.net branch: upstream 73183bea9 plus the five fixes above), BGFX_API_VERSION 165.

Third-party notices now list nanosvg (Zlib), which the bimg update brings in.

## [0.6.2] - 2026-10-10

- The linux-x64 natives build on Ubuntu 22.04, so they load on glibc 2.35.

## [0.6.1] - 2026-10-01

- The Windows binaries no longer carry build-machine paths.

## [0.6.0] - 2026-09-23

Breaking release: bgfx moves to API 161, and the browser build now hands bgfx the page's WebGPU device.

Breaking managed API changes:
- `SetViewRect` takes `minDepth`/`maxDepth`; pass `0.0f, 1.0f` for the previous behaviour.
- `ResetFlags.DepthClamp` is gone; depth clamp is per draw via `SetDepthControl(..., depthClamp)`.
- `ResolveFlags` is now `AttachmentFlags`, and `Attachment.Resolve` is now `Attachment.Flags`.
- `SetCompute{Index,Vertex,DynamicIndex,DynamicVertex}Buffer` and their encoder forms take `offset` and `size`.
- `DbgTextPrintf(x, y, attr, format, args)` is now `DbgTextPrint(x, y, attr, text)`: the text is printed as is, so format it in C#. The old binding crashed on browser-wasm and read garbage on Apple arm64 whenever the format used an argument.
- `DbgTextVprintf` is removed; a `va_list` cannot be built portably from C#.

New:
- `Bgfx.ImportPageWebGpuDevice()` (browser-wasm): returns the `GPUDevice` the page stored in `Module.preinitializedWebGPUDevice` as a `WGPUDevice` for `Init.PlatformData.Context`. The page resolves the device before the .NET runtime starts, and chooses its features and limits. See the README.
- bgfx API 161 additions: `SetViewDepthBias`, `SetViewSampleMask`, `SetSampleMask`, `SetDepthControl`, `SetUniformRef`, sRGB-mutable textures and read-only depth/stencil attachments.

bgfx fixes carried on the fork (each verified against upstream on Linux desktop and in Chrome/Firefox):
- WGPU: 32-bit build fix (wasm32 did not compile with WebGPU on).
- WebGL: instance data attributes are no longer left enabled across frames (a non-instanced draw after an instanced frame was dropped).
- WGPU: a shader input missing from the vertex layout no longer invalidates the pipeline when the stride is under 12 bytes.
- WGPU: the canvas texture is acquired on first use in the browser, so frames that draw nothing keep the last image instead of erroring or going black.
- WGPU: an app-supplied device through `PlatformData.Context` (all platforms).

bgfx pin: aca8642f72520b17b3f25cbf631b8a3dc726fcb8 (bgfx.net branch: upstream 81d81fba7 plus the five fixes above), BGFX_API_VERSION 161.

Known issues, present upstream too:
- Desktop WebGPU: recreating a swap chain on a window whose swap chain was just destroyed can fail with `VK_ERROR_NATIVE_WINDOW_IN_USE_KHR`, which can happen when bgfx is shut down and started again on the same window with an app-supplied device.
- Browser: `RequestScreenShot` does nothing on WebGPU.

Versions before 0.6.0 are in the git history.
