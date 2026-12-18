# Releasing Bgfx.Net

How to ship a release of `Bgfx.Net` and `Bgfx.Net.Tools` to NuGet.org.

## Versioning policy

Bgfx.Net uses **independent [Semantic Versioning](https://semver.org/)** — the
package version tracks the *wrapper's* managed API, not the bgfx revision it embeds.
bgfx is a versionless, rolling-release library (no upstream tags), so embedding its
revision in our version number is meaningless; instead the bgfx pin travels as
**metadata** (see below). This is the same approach SkiaSharp (rolling Skia) and
`sharp` (libvips) take.

The wrapper owns all three version components:

| Change | Bump |
|---|---|
| Breaking managed API change (rename/remove/signature) | **MAJOR** |
| Binary-incompatible bgfx upgrade (ABI break), even if the managed API is unchanged | **MAJOR** |
| New binding feature — an overload, a helper, a newly exposed bgfx function | **MINOR** |
| Non-breaking bgfx upgrade bundled with no managed API change | **MINOR** |
| Bug fix, no API change | **PATCH** |

- **0.x.y** — pre-stable. While we're below 1.0 the managed API hasn't settled, so
  breaking changes ride a MINOR (standard SemVer pre-1.0 convention). Promote to
  `1.0.0` as a deliberate, one-time event once the surface stabilizes.
- The ABI-break rule is the *only* place bgfx vetoes our number: a bgfx upgrade that
  breaks binary compatibility forces a MAJOR even if our C# didn't change, because
  consumers' compiled code is affected.

Pre-release suffixes use the `-alpha.N` / `-beta.N` / `-rc.N` convention
(e.g. `v0.2.0-rc.1`). The NuGet workflow accepts any tag matching `v*` and fails the
build if the resolved version isn't valid SemVer.

### Recording the bgfx pin

Every release ships against exactly one bgfx commit. The pin is captured
**automatically** by `build/sync-bindings.sh` from the submodule — no manual
`defines.h` lookup — and surfaced three ways:

- Public read-only fields `BgfxNet.BgfxBuildInfo.Revision` / `.ApiVersion` (AOT-friendly,
  no reflection) in the generated `BgfxBuildInfo.g.cs`. They are fields, not constants, so a
  new pin changes no line of the public API.
- `AssemblyMetadata("BgfxRevision", "<sha>")` and `AssemblyMetadata("BgfxApiVersion", "<n>")`,
  written beside those fields from the same values.
- The package's `<PackageReleaseNotes>`, auto-filled from `BGFX_API_VERSION` at pack
  time, so the gallery page always states the bundled API version.

When writing the version's `CHANGELOG.md` section, copy these already-captured values
through (SHA + `BGFX_API_VERSION`); you don't need to look them up by hand.

## Release flow (tag-driven)

The [`package` workflow](.github/workflows/package.yml) fires on any tag matching
`v*`. It checks the version, runs the [`ci-pr` workflow](.github/workflows/ci-pr.yml),
builds natives across all RIDs, regenerates bindings, packs both packages, pushes to
NuGet.org with `--skip-duplicate`, and creates the GitHub Release.

### Prerequisites

- A trusted publishing policy on nuget.org (account → Trusted Publishing) for owner
  `vrimar`, repository `Bgfx.Net`, workflow `package.yml` and environment `nuget`.
  `NuGet/login` trades the run's OIDC token for a short-lived API key, so there is no
  key to store or rotate.
- `CHANGELOG.md` has a `## [x.y.z] - YYYY-MM-DD` section for the version, on `main`.
- `main` is green on CI.
- Generated bindings (`src/Bgfx.Net/Generated/bgfx.idl.json`, `*.g.cs` and
  `src/Bgfx.Net/Native/bgfx_net_layout.g.h`) are committed and in sync with the
  submodule. The workflow fails the build if they've drifted — re-run
  `build/sync-bindings.sh` + `build/run-generator.sh` and commit if so.

### Steps

1. Decide the version (see policy above).
2. Add its section to `CHANGELOG.md`, which becomes the GitHub Release's notes,
   covering:
   - What changed in the wrapper.
   - bgfx pin: SHA + `BGFX_API_VERSION`.
   - Any caveats (RID coverage, known issues).
3. For a release (no `-` in the version), ship the public API: move every line of
   `src/Bgfx.Net/PublicAPI.Unshipped.txt` after `#nullable enable` into `PublicAPI.Shipped.txt`,
   keeping it sorted, except that a `*REMOVED*` line deletes the Shipped line it names. A prerelease
   leaves them unshipped.

   Commit the changelog and API files to `main`, and confirm `main` is the commit you want to ship.
4. Create and push an annotated tag:
   ```pwsh
   git tag -a v0.1.0 -m "v0.1.0"
   git push origin v0.1.0
   ```
5. Watch the workflow run under Actions → **package**. It will:
   - Fail unless the version is SemVer, `CHANGELOG.md` has its section, and the tag
     is on `main`.
   - Run the `ci-pr` checks and tests.
   - Build native `bgfx` for all RIDs (plus shader tools for the desktop RIDs). A desktop or iOS RID
     reuses an earlier run's build, up to 90 days old, when its pins, build scripts and compilers match.
   - Verify generated bindings match the submodule.
   - Pack `Bgfx.Net` and `Bgfx.Net.Tools`.
   - Build `tests/Bgfx.Net.Tools.Smoke` against the packed `Bgfx.Net.Tools` on Windows and Linux (x64 and arm64) and macOS, as a
     consumer would, so a tool path or command line that breaks on one OS stops the release.
   - Build `tests/Bgfx.Net.IosSmoke` against the packed `Bgfx.Net` with NativeAOT, link it for a device,
     and render with Noop and Metal on the iOS simulator.
   - Push to NuGet.org.
   - Create the GitHub Release, marked as a prerelease when the version has a `-`.

### Dry run

To produce nupkgs without publishing (useful for verifying the build before the
real tag):

- GitHub UI → Actions → **package** → *Run workflow* → enter version, leave
  **publish** unchecked. The nupkgs land as a workflow artifact. A dry run needs no
  changelog section; checking **publish** requires one and pushes without creating a
  GitHub Release.

Locally (no native binaries — package will warn `BGFXNET001` and ship empty
`runtimes/` folders, so only useful for sanity-checking the managed assembly):

```pwsh
dotnet build Bgfx.Net.sln -c Release -p:Version=0.1.0 -p:SkipNativeWarning=true
dotnet pack src/Bgfx.Net/Bgfx.Net.csproj             -c Release -p:Version=0.1.0 -o packages
dotnet pack src/Bgfx.Net.Tools/Bgfx.Net.Tools.csproj -c Release -p:Version=0.1.0 -o packages
```

## Bumping the bgfx submodule

`external/bgfx` tracks the `bgfx.net` branch of the `vrimar/bgfx` fork: upstream
master plus the fixes carried until they land upstream, rebased so that
`git -C external/bgfx log upstream/master..bgfx.net` is exactly the carried set.
A bgfx update is a release-worthy event. Procedure:

1. `build/sync-bgfx-fork.sh` — rebases `bgfx.net` onto upstream master, leaving it checked out.
   Resolve rebase conflicts there; a fix merged upstream drops out on its own.
2. Run `build/sync-bindings.sh` and `build/run-generator.sh`. The generator stops on a
   new IDL attribute, a raw pointer without an entry, a changed signature or a handle
   without a lifetime mapping, naming it; resolve it in
   `src/Bgfx.Net.Generator/Shape/Overrides.cs`. The shim's build stops if bgfx's
   callback table changes size.
3. Declare the public API the bump changed; until then the build fails with RS0016 for each new or
   changed member and RS0017 for each one gone.
   `dotnet format analyzers src/Bgfx.Net/Bgfx.Net.csproj --diagnostics RS0016 --include-generated`
   writes the new and changed members to `src/Bgfx.Net/PublicAPI.Unshipped.txt`, dropping the
   unshipped lines they replace. For each RS0017 left, delete the member's line from
   `PublicAPI.Unshipped.txt`, or, if it is in `PublicAPI.Shipped.txt`, repeat it in
   `PublicAPI.Unshipped.txt` after `*REMOVED*`. Review its diff: a removed or changed line is a
   breaking change.
4. Build natives locally and run the test suite; `tests/Bgfx.Net.Tests` covers the
   carried patches below on the Noop renderer.
5. `build/sync-bgfx-fork.sh --push` — publishes the rebased `bgfx.net` once it builds and passes.
6. Commit submodule bump, regenerated bindings and public API files together.
7. Release a new MINOR (or MAJOR if the bgfx API broke binary compat).

To carry a new fix: commit it on `bgfx.net`, push, bump the pointer, and open the
upstream PR from a branch on the fork holding the same commit.

The `sync-upstream` workflow, started by manual dispatch, runs `build/sync-bgfx-fork.sh` itself and
pushes only after the native build and tests pass, so it needs a `BGFX_FORK_TOKEN` secret with push
access to the fork's `bgfx.net` branch. It runs step 3's `dotnet format` but stops at the build on an
RS0017, which needs the bump done by hand.

### Carried patches

Besides upstream fixes awaiting merge, `bgfx.net` carries the checks Bgfx.Net's safety
rests on. They add no IDL functions; their C exports are declared in the fork-only
`include/bgfx/c99/bgfx_net.h`, and are worth offering upstream:

- `bgfx_net_read_texture` / `bgfx_net_read_buffer`: `read` with every precondition
  checked in release builds, a capacity sized from the larger of the requested and stored
  formats, and a completion
  word the backend sets when the data lands (browser WebGPU from its map callback).
- Release-build texture upload size check on `createTexture2D`, `3D` and `Cube`.
- Release-build refusal of a frame buffer with more than
  `BGFX_CONFIG_MAX_FRAME_BUFFER_ATTACHMENTS` attachments, and of a `getTexture` attachment
  index past them, either of which would overrun bgfx's arrays.
- `bgfx_net_due_frame`: the frame a read or uniform reference submitted now is due.
- `bgfx_net_destroy_frame_buffer`: destroys a frame buffer and reports the textures whose
  last reference it held, so the binding retires exactly those.
- `bgfx_net_release`, so a fill callback that throws frees its block.
- `bgfx_net_take_refusal`: why bgfx last refused a create, `init` or `bgfx_net_read_*` on the calling
  thread, as a `BGFX_NET_REFUSAL_*` code and bgfx's message, recorded in release builds at each
  refusal bgfx otherwise only traces in debug builds.
- `createFrameBuffer` from a size or back buffer ratio destroys the texture it created when the frame
  buffer is refused, instead of leaking it.
- `update` of a dynamic index or vertex buffer that has to grow, when no index or vertex buffer is left
  to grow into, is refused and keeps the buffer as it was, instead of indexing past bgfx's buffer table.
- `createShader` reads a shader's uniform table before creating or growing any uniform, and refuses a
  shader that declares a uniform bgfx can't create (no uniform handle left, or an invalid name), or whose
  table is truncated, leaving bgfx's uniforms as they were, instead of keeping an invalid uniform that
  reading the shader's uniforms or destroying it indexes with.
- `createDynamicVertexBuffer` creates its vertex layout last, as `createVertexBuffer` does, so a create
  refused for want of a handle or buffer leaves no layout behind, instead of leaking one per attempt
  until every new layout is refused.
- `allocTransientVertexBuffer` with a new layout when no vertex layout handle is left returns an empty buffer,
  and `allocTransientBuffers` false, instead of a buffer whose invalid layout the renderer indexes its
  layout table with; debug builds warn rather than assert.
- Every view setter (`setViewRect`, `setViewScissor`, `setViewClear`, `setViewMode`, `setViewFrameBuffer`,
  `setViewTransform`, `setViewUniform` and so `setFrameUniform`, the rest) and `resetView` and `setViewOrder`
  take the resource API lock, as `setViewName` does, so threads setting different views don't corrupt the shared
  uniform cache or view order, or write into a view block `frame` frees as unused.
- `update` of a dynamic index or vertex buffer refuses a start past the buffer, whose copy size bgfx's
  arithmetic otherwise underflows into a copy past the shared pool buffer.
- Transient index and vertex draws, static index and vertex buffers, instance data from a vertex buffer and
  indirect draws and dispatches are clamped to the buffer from the first index, vertex or command, instead of
  reading past it; a transient or dynamic vertex buffer drawn with a layout of another stride is refused.
- `setBuffer` refuses a binding offset that isn't a multiple of 256 or a range outside the buffer.
- `createUniform`, and `createShader` before it creates anything, refuse a uniform redeclared with another type,
  since bgfx would grow the type under callers that sized their data for the old one.
- `bgfx_net_uniform_freq`: a uniform's frequency, so a value set at the wrong one is refused before it reaches
  bgfx, which only asserts.
- `updateTexture` refuses a mip, side, layer or region outside the texture, a compressed region off the block
  grid, a texture created with data, memory short of the region and a pitch shorter than its rows, in release
  builds, instead of copying out of range or dropping the update. A longer pitch is repacked to tight rows, which
  the renderers that convert or swizzle an upload read whatever the pitch.
- The texture, buffer and texture-buffer `blit`s, `clear` of a texture and `SwapChain::depth` refuse in release
  builds what upstream only asserts: formats or flags that don't allow it, and mips, origins, offsets and pitches
  outside the resource, or a buffer layout spanning more than 4 GiB.
- `SwapChain::depth` holds a reference on its texture while a swap chain or `reset` uses it, so destroying the
  texture leaves it alive until the swap chain lets go.
- `bgfx_net_swap_chain_depth` and `bgfx_net_take_released_depth`: a swap chain's depth texture, and the one a
  swap chain destroyed on the calling thread by letting go of its last reference, so the binding retires it.
- When a destroyed frame buffer's index is freed, at the end of the frame it was destroyed in, every view and
  `setDebug` still targeting it are cleared, so neither renders into a frame buffer that reuses its index.
- `isTextureValid` refuses a width or a height past `maxTextureSize`, not only both.
- `createDynamicVertexBuffer`, `createDynamicIndexBuffer` and `createIndirectBuffer` refuse a buffer past 4 GiB,
  whose 32-bit size bgfx otherwise wraps into a small buffer that draws read past.
- `setInstanceDataBuffer` from a vertex or dynamic vertex buffer refuses a stride past
  `BGFX_CONFIG_MAX_INSTANCE_DATA_COUNT` vec4s, which Direct3D 11 and 12 otherwise turn into input elements
  past the end of a stack array.
- `allocTransientTexture*` refuses `BGFX_TEXTURE_READ_BACK`, a texture no view writes and a 3D depth of 0, and
  `allocTransientFrameBuffer` validates its attachments before indexing bgfx's texture table with them and refuses a
  transient texture from an earlier frame, in release builds. Texel updates, texture clears and `SwapChain::depth`
  refuse a transient texture, which has memory only while the views that use it run, and `createFrameBuffer` records
  why it refused one.

## If a release fails mid-flight

- **Pack succeeded, push failed**: re-run the workflow. `--skip-duplicate` makes
  the push idempotent for nupkgs that already landed.
- **Push succeeded, GitHub Release failed**: re-run failed jobs, which reruns the
  release job alone.
- **Pushed a bad package**: NuGet does not allow deletion, only *unlisting*.
  Unlist the bad version on nuget.org and ship a `+1` patch with the fix. Do not
  reuse the version number.
- **Pushed with wrong tag**: delete the tag locally and on origin
  (`git push origin :v0.1.0`) only *before* the workflow has published.
  After publish, the tag is part of the public record — fix forward.
