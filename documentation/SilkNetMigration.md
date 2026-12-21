# Silk.NET migration plan

Status: Phase 0 done (2026-12-14) — Silk.NET packages + .NET 10 multi-targeting are in,
verified by building every converted project and running the net10 game headlessly
(`--glui-render-test`, all pixel checks pass; log shows `[Silk.NET.OpenGL] bound over
current context: 4.6.0 ...` and `[Vulkan] loader 1.4.309, 1 device(s): ...`).
This document records the decisions, the current OpenTK footprint, the migration
phases and their exit criteria, and the open risks. It is a plan for incremental
work, not a description of a finished migration.

## Goal and end state

Migrate OpenBVE from OpenTK to Silk.NET **incrementally**: adopt individual
Silk.NET NuGets first, not everything at once, keeping the game buildable at
every step.

The end state is `LibRender2` with **two rendering backends behind one renderer**:

| Backend | Binding | Notes |
|---|---|---|
| OpenGL | `Silk.NET.OpenGL` | Same GL context and API as today, migrated leaf-by-leaf from the OpenTK GL binding. Silk.NET still does OpenGL here — `Silk.NET.OpenGL` is the binding. |
| Vulkan | `Silk.NET.Vulkan` | New backend, new code path, gated on the Vulkan probe and an option flag (Phase 5). |

OpenTK is removed project by project (Phase 6). Nothing in the end state
references OpenTK.

## Current OpenTK footprint (verified by grep)

Method: `rg -l --glob '*.cs' 'OpenTK' source` — **174 files**, of which 2 are the
new transitional helpers under `source/LibRender2/SilkNet/`, leaving **172
pre-existing files**. By project (excluding `SilkNet/`):

| Project area | Files mentioning OpenTK |
|---|---:|
| LibRender2 | 87 |
| OpenBVE (main game) | 39 |
| InputDevicePlugins | 17 |
| OpenBveApi | 7 |
| TrainEditor2 | 7 |
| RouteViewer | 6 |
| ObjectViewer | 4 |
| SoundManager | 4 |
| GLSceneEditor | 1 |
| **Total** | **172** |

By usage pattern (patterns overlap; do not sum the rows):

| Pattern | Files |
|---|---:|
| `using OpenTK.Graphics.OpenGL` | 75 |
| `OpenTK.Input` (keys, mouse, joystick) | 69 |
| Windowing types (`GameWindow`/`DisplayDevice`/`WindowState`/`MouseCursor`/`GLControl`) | 115 |
| `OpenTK.Audio` (OpenAL) | 8 |
| `OpenTK.Vector*`/`Matrix4`/`Quaternion`/`MathHelper` | 20 |

Notes:

- OpenGL use is mostly in LibRender2. Windowing (`GameWindow`, `DisplayDevice`,
  `WindowState`) is in OpenBVE, ObjectViewer and RouteViewer. Input includes the
  `InputDevicePlugins` projects.
- `OpenBveApi` has its own **double-precision** math (`Vector2/3/4`, `Matrix4D`,
  `Quaternion`) and is not built on OpenTK types; only a few files mention
  OpenTK at all (e.g. `Interface/Key.cs` holds an internal clone of the OpenTK
  key enum so the API itself needs no OpenTK reference). The 7 files above
  include resource/designer artefacts.

## Phase 0 — Foundations (done)

Silk.NET and the .NET 10 move start together, deliberately small:

- `Silk.NET.Core`, `Silk.NET.Maths`, `Silk.NET.OpenGL`, `Silk.NET.Vulkan`
  **2.23.0** are added to **LibRender2 only**. `Silk.NET.Windowing`, `Input` and
  `OpenAL` are *not* referenced yet — they arrive in Phases 3–4.
- `source/LibRender2/SilkNet/SilkGl.cs` — lazily creates a
  `Silk.NET.OpenGL.GL` binding over the current (still OpenTK-owned) context.
  OpenTK and Silk.NET resolve to the same native entry points, so migrated code
  can drive the live context through Silk.NET while the rest of the renderer
  still uses OpenTK. Creation failure is sticky (`Context` stays null) and call
  sites keep an OpenTK fallback until the windowing phase.
- `source/LibRender2/SilkNet/SilkMathConversions.cs` — conversions between
  OpenBveApi double math and Silk.NET.Maths float types, plus transitional
  OpenTK float-vector conversions (removed with the last OpenTK math user).
- `source/LibRender2/SilkNet/VulkanProbe.cs` — headless Vulkan loader/device
  enumeration via `Silk.NET.Vulkan`. Non-throwing: every failure is reported in
  the result so the renderer can log it at init and carry on with GL. The
  future Vulkan renderer gates on `VulkanProbeResult.Usable`.
- First live GL leaf migrated: `ToneMapLuts` (PostProcessing) now goes through
  `SilkGl`, with the OpenTK path kept as fallback during transition. Verified
  against a real OpenTK-owned context: Allocate/Upload through Silk leave no GL
  error and the 33³ storage is intact. (One known resolver gap: `glGetTexImage`
  is exported by neither `opengl32` nor `wglGetProcAddress`; avoid it.)
- First math leaf migrated: `DfgLut` computes with `Silk.NET.Maths.Vector3D<float>`.
- Renderer init logs both backends (`[Silk.NET.OpenGL] ...`, `[Vulkan] ...` in
  `BaseRenderer.Initialize`, via `SilkGl.Ensure()` + `VulkanProbe.Probe()`).

### The parallel .NET 10 decision

| Scope | Target framework | Consequence |
|---|---|---|
| Main game (OpenBVE) | `net10.0-windows`, AnyCPU/x64 only | No more 32-bit main game: `PIEHid32Net`, `JoystickManager32` and `RailDriver32` are dropped from the game build. |
| Shared libraries: OpenBveApi, LibRender2, SoundManager, RouteManager2, TrainManager, Formats.OpenBve, Formats.Msts | Multi-target `net48;net10.0-windows` | The `net48` builds are the fallback that .NET Framework plugins compile against. |
| Remaining plugin projects (`Object.*`, `Route.*`, `Texture.*`, `Sound.*`, `Train.*`, InputDevice plugins) | Stay `net48` for now | Loaded at runtime by the .NET 10 host. |
| Tools (ObjectViewer, RouteViewer, TrainEditor2, GLSceneEditor) | Stay `net48` against the `net48` library builds for now | Migrated later, after the libraries. |

Plugin compatibility hinges on one mechanism: plugins compiled against the
`net48` OpenBveApi (same assembly name, `AssemblyVersion` **1.5.5.0**) are
unified onto the host's `net10.0-windows` OpenBveApi at load time via
`AssemblyLoadContext` resolving
(`HostInterface.RegisterPluginAssemblyResolving`, net10 only). The cast between
the two must never fork — that version identity is what makes unification
possible. Verified: a net48-built `Texture.BmpGifJpegPngTiff` plugin loads,
instantiates and casts to the host's `TextureInterface` on a net10 host.

Conversion notes (learned the hard way, keep for the remaining projects):

- Framework APIs that moved to packages on net10: WCF contracts
  (`System.ServiceModel.Primitives`), `Directory.GetAccessControl`
  (`System.IO.FileSystem.AccessControl`, as a `DirectoryInfo` extension),
  named-pipe WCF (`System.ServiceModel.NetNamedPipe`). Use the packages; do
  not hand-roll replacements.
- SDK-style globbing pulls in orphan `.cs` files the old explicit lists
  excluded (e.g. `OpenBveApi/Texture.cs`, `Sound.cs`); exclude them with
  `<Compile Remove>` instead of deleting files.
- `OpenBVE`'s `AssemblyInfo.cs` is generated from a text template; the
  generation target needs an explicit `WorkingDirectory` under SDK-style
  builds (the `PreBuildEvent` runs from the intermediate directory).

## Migration phases

### Phase 1 — OpenGL leaf-by-leaf (done for LibRender2)

All LibRender2 files are now Silk.NET.OpenGL-only for GL calls
(`using OpenTK.Graphics.OpenGL` count: 0). Remaining OpenTK type references
in LibRender2 are boundary types only: `BlendingFactor`/`MatrixMode`/
`TextureUnit` in BaseRenderer signatures (callers qualify Silk at their
sites or cast through `int`), `OpenTK.Matrix4` staging in the identity UBO,
and windowing types (`GameWindow`/`DisplayDevice`/`GraphicsMode`) until
Phase 3. Verified by full LibRender2 + OpenBVE builds and the net10
`--glui-render-test` self-test passing.

Migrate LibRender2 (then other GL callers) from OpenTK GL to `Silk.NET.OpenGL`
in small leaves, starting with self-contained post-processing/texture code.

Done so far (each fully migrated: no `using OpenTK`, no OpenTK fallback):

- `PostProcessing/ToneMapLuts.cs` — Silk-only; unavailable binding ⇒ upload
  returns false and callers use the analytic tonemap path.
- `PostProcessing/SinglePassDownsampler.cs` — Silk-only; unavailable binding ⇒
  compute path disabled, `glGenerateMipmap` fallback (the file's own designed
  degradation). Verified in-game: `[SPD] GL 4.3 compute path available.`
- `openGL/TextureBinder.cs` — Option B: signatures switched to Silk enums,
  bodies Silk-only (no-op when unbound). Only 5 caller files needed enum-arg
  updates (DfgLut, EnvironmentMap, EnvironmentPrefilter, TextureManager,
  CascadedShadowMap); the enum-free surface (Bind/ResetActiveUnit, ~70 sites)
  is untouched. Silk naming differs from OpenTK in places — `MemoryBarrierMask`,
  `BufferTargetARB`/`BufferUsageARB`/`BufferAccessARB`, `InternalFormat` for
  `PixelInternalFormat`, `UIntPtr` sizes — see the 1:1 docs at
  https://dotnet.github.io/Silk.NET/docs/opengl/c1/1-hello-window and reflect
  over the assembly rather than guessing (the tutorial's `CreateOpenGL()`
  pattern is what `SilkGl` approximates until Phase 3).
- `Lighting/DfgLut.cs` — math (Phase 0) + GL now Silk; `Bind(TextureUnit)`
  signature is Silk's.
- `openGL/GlCapabilities.cs` — queries migrated to Silk (identical log values
  verified in-game); `CreateWindow` still returns OpenTK `GameWindow` until
  Phase 3, so the file keeps `using OpenTK;` for that one method.
- `openGL/GlCore.cs` (`GlSampler` class only) — Silk-only sampler wrapper
  (Silk splits sampler params into `SamplerParameterI`/`SamplerParameterF`;
  anisotropy is `TextureMaxAnisotropy`, not `...Ext`). The rest of GlCore
  (`MemoryBarrierFlags` consts, `GlDebug` callback) stays OpenTK for its own leaf.
- `openGL/VertexArrayObject.cs` + `VertexBufferObject.cs` +
  `IndexBufferObject.cs` — the VAO/VBO/IBO group, Option B: Silk-enum signatures
  (`BufferUsageARB`, Silk `PrimitiveType`/`DrawElementsType`), Silk-only bodies
  including the persistent-mapping path. Handles stay `int` storage (cast at the
  GL boundary) so `BaseRenderer.lastVAO` and the deferred-delete lists are
  untouched. Silk's `PrimitiveType` lacks `Polygon`/`QuadStrip` members —
  `BaseRenderer.GetPrimitiveType` casts the GL constants (`0x0009`/`0x0008`).
  Caller churn was confined to enum-argument lines in BaseRenderer, Shadows,
  Background, Cube, Particle, RailPath. `IndirectDrawBatcher` retyped to Silk;
  its `PersistentUniformBuffer` ctor cast was removed once PUB migrated (below).
- `Lighting/EnvironmentPrefilter.cs` — maths to `Vector3D<float>`, Gen/Delete
  via Silk; fully migrated.
- `Overlays/Marker.cs` — fully migrated via `Silk.NET.OpenGL.Legacy` (added to
  LibRender2 for the remaining `glColor4` sites in Marker/MotionBlur/OpenGlString,
  exposed as `SilkGl.LegacyContext`).
- Shader core (`Shaders/AbstractShader.cs`, `Shader.cs`, `ComputeShader.cs`,
  `ShadowDepthShader.cs`) — Silk-only. `Shader.cs` keeps its public API
  (OpenBveApi types); the 148 uniform-location queries go through small
  helpers and matrix uploads through one `UploadMatrix4` using
  `SilkMathConversions` (same column-major convention as before). The
  `AlphaFunction` enum retype (Silk) cascaded through `BaseRenderer.SetAlphaFunc`
  fields/signature and literal sites in Background/Rectangle/Particle +
  OpenBVE/ObjectViewer/RouteViewer renderers (the two tools gained a
  HintPath `Silk.NET.OpenGL` reference + packages.config entries, since
  old-style projects don't flow transitive package references).
- `PostProcessing/Passes/TaaPass.cs` + `PostProcessPasses.cs` — Silk-only
  (state save/restore, lut texture management, DOF mip-source prep); TaaPass's
  float-matrix helper deleted in favour of `SilkMathConversions.ToSilk`.
- `Text/OpenGlString.cs` — shader text path on core Silk; the legacy
  immediate-mode path (`DrawImmediate`) on `SilkGl.LegacyContext`.
- `PostProcessing/PostProcessPass.cs` — Silk-only (`PostMaterial` uniform
  setters retyped to Silk maths vectors/matrix; `FullScreenTriangle` on Silk).
  Pass callers (AoPass/PhotoPasses/PostProcessPasses/TaaPass) updated to pass
  Silk vectors at their `SetVec*`/`SetMatrix4` sites.
- `MotionBlur/MotionBlur.cs` — core Silk for the history texture, Legacy GL
  (`SilkGl.LegacyContext`) for the immediate-mode fullscreen quad; keeps
  qualified OpenTK `BlendingFactor` args to `BaseRenderer.SetBlendFunc`.
- `GLUI/GLBackdropBlur.cs` — Silk-only (FBO save/restore, blit, two-pass blur
  with current-program `Uniform1/2` like the original).
- `GLUI/GLScrollContainer.cs` — GL calls Silk-only (scissor save/restore);
  keeps `using OpenTK.Input` until the input phase.
- `Primitives/Rectangle.cs` + `Backgrounds/Background.cs` — Silk-only
  (DepthMask/LineWidth-style state calls, raw texture binds, backed VAO draws).
- `Shadows/CascadedShadowMap.cs` + `Shadows/Shadows.cs` — Silk-only pair:
  atlas allocation (border-colour parameter, PCF compare state), per-tile
  scissor clears, compute-filter canary/dispatch, state save/restore.
  Atlas format/bind signatures retyped to Silk (`InternalFormat`,
  `TextureUnit`); Silk spells the cull enum `TriangleFace`.
- `GLUI/GLSceneEditorPanel.cs` — Silk-only (scissor save/restore around the
  selection outline; migrated by subagent, verified here).
- `openGL/GpuBuffers.cs` (`ShaderStorageBuffer`, `AtomicCounterBuffer`,
  `IndirectCommandBuffer`) — Silk-only, including persistent-mapped SSBO and
  indirect/multi-draw-count paths; signatures retyped to Silk enums (the
  classes currently have no instantiations outside the file, so this is
  compile-verified only). The GlCore.BindBufferBase boundary casts at its
  two call sites are now direct Silk-target calls.
- `openGL/FrameBufferObject.cs` — Silk-only, signatures retyped to Silk enums
  (`InternalFormat` for texture/renderbuffer storage, `DrawBufferMode[]` for
  draw buffers); sole external caller `Touch.cs` updated to Silk literals.
  (Silk has no `GetPName.FramebufferBinding` member - the identical
  `DrawFramebufferBinding` constant is queried instead.)
- `Backgrounds/RealisticSky.cs` — Silk-only (dome draw + state
  save/restore/repair, scattering LUT array + tone-map 3D texture creation,
  moon/galaxy/cloud bitmap uploads, slice uploads, sampler diagnostics).
  Remaining `OpenTK.MathHelper.Clamp` sites replaced with `Math.Max/Min`.
- `PostProcessing/Compositor.cs` — Silk-only (bodies-only: HDR probe,
  texture-unit reservation query, and the four save/restore state blocks in
  EndFrame/ProcessBeforeUpscale/ProcessAfterUpscale/PresentUpscaled with
  their exact finally ordering preserved).
- `Upscaling/Upscaler.cs` — Silk-only (scene/MSAA targets, FSR/SGSR program
  build, state save/restore, MSAA resolve blit). Blend factors are read via
  `BaseRenderer`'s still-OpenTK getters and cast through `int` at the
  `BlendFunc` call until BaseRenderer migrates; `GL_ALPHA_TEST` has no Silk
  `EnableCap` member, so the raw constant is disabled via `GLEnum`.
- `Backgrounds/CloudPass.cs` — Silk-only volumetric prepass (noise uploads
  via immutable/mutable paths with pinned pixels, state save/restore,
  diagnostics readbacks, prev-view-proj matrix via `SilkMathConversions`).
- `Textures/TextureManager.cs` — bodies-only migration (no signature carries
  OpenTK types): Gen/Bind/params/uploads via Silk with pinned `void*`
  `TexImage2D` (shared `UploadTexture2D` helper), swizzle via pinned
  `TexParameterI`, anisotropy via `TextureMaxAnisotropy`. `OpenGlTexture.Name`
  stays `int` storage; bind/active-unit/`Valid` choreography preserved
  exactly (bare `glGenerateMipmap` on the still-bound texture, no DSA switch).
- `PostProcessing/Passes/AoPass.cs` — Silk-only (compute canary/kernels,
  image binds, texture allocation, state save/restore); format fields
  retyped to Silk `SizedInternalFormat`. `AoUniformState.BentLightDir`
  remains an OpenTK.Vector3 field, converted via `SilkMathConversions`
  at its single upload site.
- `PostProcessing/RenderTarget.cs` — Silk-only (FBO/texture allocation,
  mip storage, completeness via the `GL_FRAMEBUFFER_COMPLETE` constant;
  Silk spells the RG formats `RG16f`/`RG` and draw buffers are
  `DrawBufferMode` spans).
- `Textures/TextureArrayAtlas.cs` — Silk-only (DSA storage + legacy
  `TexStorage3D`/`TexImage3D` paths, layer uploads with pinned pixels).
- `openGL/PersistentUniformBuffer.cs` (+ `UniformBufferStore`) — Silk-only,
  including the persistent-mapped triple-buffer path and fence rotation
  (`ClientWaitSync` returns a raw `GLEnum` in Silk; statuses are
  `GLEnum.AlreadySignaled` etc.). Matrix uploads take `Matrix4X4<float>[]`;
  the store converts from `Matrix4D` via `SilkMathConversions` into a reused
  scratch array (C# 7.3 note: pin it with `GCHandle`, `fixed` on constructed
  unmanaged types needs C# 8). This unblocks its dependents:
- `Lighting/FroxelCompute.cs` — Silk-only (PUB ctor args, `BufferSubData`,
  `MemoryBarrierMask`).
- Small-leaf batch (single-call-site files): `Overlays/RailPath.cs` (`LineWidth`),
  `Loading/Loading.cs` (`Clear`), `GLUI/Picturebox.cs` (`DepthMask`),
  `Smoke/ParticleSource.cs` (`Enable`/`DepthMask`), `Primitives/Particle.cs` +
  `Primitives/Cube.cs` (legacy `Enable(Texture2D)`/`BindTexture`),
  `Lighting/EnvironmentMap.cs` (Gen/Delete + Silk `TextureUnit` bind
  signatures), `Shaders/LineShader.cs` (uniform locations + matrix uploads via
  `SilkMathConversions`). Loading/Particle keep fully-qualified OpenTK
  `BlendingFactor`/`AlphaFunction` arguments to `BaseRenderer` until that
  signature migrates.
- `openGL/GlCore.cs` — whole file Silk-only now: `MemoryBarrierMask` consts,
  `BindBufferBase(BufferTargetARB, …)`, clip control, invalidate/clear
  helpers, `GlDebug` on Silk's `DebugProc`, and the previously migrated
  `GlSampler`. Most helpers had no callers; live ones are `BindBufferBase`
  (GpuBuffers casts its OpenTK target through `int` at the boundary,
  BaseRenderer literals qualified Silk) and `UseLegacyClipControl`.

- **Rule:** a migrated file drops its `using OpenTK...` entirely. Mixed files
  (half OpenTK, half Silk) are only acceptable mid-leaf, via `SilkGl`.
- **Rule:** remove the OpenTK fallback at a call site as soon as its file is
  fully migrated; `SilkGl`'s sticky-failure fallback is scaffolding, not a
  permanent feature.
- **Exit criteria:** no `using OpenTK.Graphics.OpenGL` remains in migrated
  files; remaining OpenTK GL use is confined to not-yet-migrated files.

### Phase 2 — Math

- New renderer code uses `Silk.NET.Maths` float types.
- OpenBveApi's double-precision math **stays** — it is the plugin-facing API.
  Conversions happen at the boundary (`SilkMathConversions`): double→float
  narrows and is lossy at extreme magnitudes; float→double widens exactly.
- **Exit criteria:** no renderer file uses `OpenTK.Vector*`/`Matrix4`; the
  transitional OpenTK overloads in `SilkMathConversions` are deleted.

### Phase 3 — Windowing and input (GLFW chosen; GLSceneEditor pilot done)

Replace OpenTK `GameWindow`/`DisplayDevice`/`WindowState`/`MouseCursor` and
`OpenTK.Input` (keyboard, mouse, joystick) with Silk.NET.Windowing + Input.

**Decision — GLFW backend** (`Window.PrioritizeGlfw()`, explicit): it is Silk's
own default and the only actively supported desktop backend in 2.23 (SDL is
mobile-first per Silk's support matrix); both hide Vulkan surface creation
behind `window.VkSurface.CreateSurface(...)`, so Vulkan loses nothing. The
old "SDL2 option" was OpenTK's internal fallback switch, not a user feature.
Accepted costs: joystick GUIDs change (persisted `controls.cfg` bindings need
a name/index fallback migration), no exclusive-mode `ChangeResolution`
equivalent found (borderless-fullscreen fallback to verify per host), and
`IWindow.Closing` has no veto (loading-cancel / save-on-close flows need
redesign). Native `glfw3.dll` ships via `Ultz.Native.GLFW` (a `Silk.NET.GLFW`
dependency); net48 tools copy it flat beside the exe.

Pilot done — `GLSceneEditor` (net48, single-file host) now runs on
`Silk.NET.Windowing.Glfw` + `Silk.NET.Input.Glfw` 2.23.0 (added to LibRender2's
package set; the tool gets HintPath references + a new `packages.config`, the
ObjectViewer precedent):

- `GlCapabilities.CreateSilkWindow` — the version ladder over `IWindow`
  (must `Initialize()` before any GL call; that fires `Load`).
- `SilkGl.BindToWindow(window)` — binds Silk.NET.OpenGL over
  `window.GLContext` via GLFW's loader, replacing the hand-rolled resolver
  (OpenTK hosts keep the resolver until their own leave).
- Silk hosts leave `BaseRenderer.GameWindow` null; its cursor/window-state
  helpers and the VAO `Context.IsCurrent` checks are null-guarded ("null
  OpenTK window" = Silk render thread, context current by construction).
- `SilkInputState` — transitional bridge: Silk hosts report left-button state
  from `IMouse` events for GLUI's synced-pointer polls; absence = keep polling
  OpenTK. Keyboard is translated Silk.Key → OpenTK.Input.Key by member name at
  the host boundary until GLUI retypes to `OpenBveApi.Key`.
- Verified live: editor window renders the built-in door panel (GL 4.6 context
  via GLFW), clean exit on close; main-game net10 self-test still passes.
- `ObjectViewer` migrated the same way (window host, Toolkit.Init deleted,
  mouse/key handlers retyped to primitives with translation at the host,
  Silk-tracked mouse position/buttons replacing `Mouse.GetState()`, titles
  applied on the render thread via a pending-title slot, loading-screen
  `ReadPixels` on Silk). Lesson from its first crash: the host's own renderer
  file (`NewRendererS`) still had direct OpenTK `GL.*` calls, which fault
  (null entry points) under a GLFW-owned context — a Silk host's whole call
  tree must be Silk GL. Verified live: window renders, clean exit on close.
  Still OpenTK in ObjectViewer: input *types* at the GLUI boundary
  (`OpenTK.Input.Key` parameters, `MouseCursor` in menu code) and the assembly
  reference itself, pending the GLUI retype to `OpenBveApi.Key`.
- `RouteViewer` migrated the same way (done with three parallel subagents on
  disjoint files). RouteViewer-specific adaptations: `ShouldSwapAutomatically`
  is **off** (the paused options preview and loading loop present on demand,
  so explicit swap points are preserved); the loading close-veto is emulated
  by resetting `window.IsClosing = false` in the no-veto Silk `Closing`
  callback (unverified under an actual route load — needs a live load test);
  `LoadingScreenLoop` keeps its nested event pump as `window.DoEvents()`
  (GLFW poll reentry from inside a callback — works in this testing so far,
  not officially blessed); VSync/FPS-limit apply live via
  `Program.ApplyVSyncAndFpsLimit()`; the AA-samples option can no longer be
  applied to a live window (flag kept, applies on restart — it never
  recreated the window before either). Its audio (`Sounds.Update.cs`) stays
  OpenTK OpenAL until Phase 4. Verified live: empty scene + F7/F8 overlay
  render, clean exit on close; GLSceneEditor/ObjectViewer still build.
- `OpenBVE` main game migrated (core by hand, joystick + launcher leaves by
  parallel subagents): `OpenBVEGame` is a Silk host (same panel-intercept
  ordering, loading close-veto via `IsClosing` reset, nested-pump loading
  loop as in RouteViewer); `Screen` fullscreen is creation-time exclusive
  via `WindowOptions.VideoMode` (matched by resolution only — Silk modes
  have no bits-per-pixel) and borderless at runtime; keys translate once in
  `SilkKeyTranslation` (name parse + alias table: Quote/Plus/Grave/
  BracketLeft/Right/WinLeft/Right) to `OpenBveApi.Key` for plugins/controls
  (config files store names, so they survive), with a reverse path for the
  GLUI menu boundary and the controls grab poll; joysticks enumerate from
  the Silk input context behind the existing abstraction with own
  `ButtonState`/`HatPosition` enums carrying the exact OpenTK numeric values
  (persisted hat directions survive; device GUIDs are now name-derived MD5s,
  so pre-migration SDL-GUID joystick bindings need rebinding — legacy
  int-index bindings still migrate); RailDriver PIEHid path unchanged
  except its hat stub now returns Centered instead of throwing (unreachable,
  HatCount is 0). The launcher (`GLPageHost`) is a Silk manual-loop window.
  Drag-drop still constructs an OpenTK `FileDropEventArgs` by reflection
  (get-only FileName) until LibRender2's `DragFile` retypes to `string[]`;
  LibRender2's menu-internal resolution switching still calls OpenTK
  `DisplayDevice` (follow-up leaf; the game's own toggle path is Silk).
  Verified: net10 build, `--glui-render-test` all PASS on the Silk launcher,
  real launcher UI renders and closes cleanly; the in-game window path
  itself (route load) shares the viewers' proven host pattern but has not
  yet been driven through a live route load.

- Map `OpenBveApi.Key` ↔ Silk.NET input `Key` at the API boundary; plugins
  keep seeing `OpenBveApi.Key`.
- **Exit criteria:** windows/cursors/input come from Silk.NET; `SilkGl` no
  longer resolves entry points through OpenTK platform loaders (it must not
  depend on an OpenTK-owned context).

### Phase 4 — OpenAL (done)

Move `SoundManager` (and its OpenBVE/RouteViewer/TrainEditor2 callers) from
`OpenTK.Audio.OpenAL` to `Silk.NET.OpenAL` (2.23.0, SoundManager only; native
OpenAL Soft loading is unchanged — same shipped/system library, same
`SetDllDirectory` search-path setup before binding creation).

- Process-wide binding holder `SoundManager.Al.Instance` (created in
  `SoundsBase.Initialize`); the duplicated per-app update loops drive it
  directly — consolidation of those three copies remains a separate,
  optional cleanup.
- Buffer/source names are `uint` now (Silk's type). Capture has no Silk
  binding, so `MicCapture` resolves the six `alcCapture*` entry points via
  `ALContext.GetProcAddress` — mirrors the small `AudioCapture` surface used.
- Old-style TrainEditor2/RouteViewer gained HintPath refs + packages.config
  entries (ObjectViewer precedent); TrainEditor2 keeps its OpenTK reference
  for the unrelated `GLControl` motor preview.
- Verified: SoundManager (net48 + net10), OpenBVE, RouteViewer, TrainEditor2
  build with 0 errors; net10 `--glui-render-test` PASS; RouteViewer through
  its Silk audio initialize stays alive and closes cleanly; repo-wide grep
  for `OpenTK.Audio` is empty. Audible playback/mic passthrough not
  exercised (no automated audio check).
- **Exit criteria:** no `OpenTK.Audio` references remain; audio behaviour
  (buffers, sources, update loop) is unchanged. (Met, modulo the audible
  check above.)

### Phase 5 — Vulkan renderer (backend slice done; scene renderer pending)

New backend in LibRender2, alongside the Silk.NET.OpenGL backend.

- Gated on `VulkanProbe` (`Usable` = loader present and ≥1 device) **and** an
  option flag; failure or absence falls back to the GL backend.
- Surface comes from the Silk.NET windowing backend chosen in Phase 3.
- Shaders need a SPIR-V pipeline (GLSL → SPIR-V); the toolchain and build
  integration are **research items**, not yet decided.
- **Exit criteria:** Vulkan backend can render the scene behind the flag on
  probe-passing machines, with GL remaining the default fallback.

Progress (first slice, verified live):

- `LibRender2/Vulkan/VulkanBackend.cs` — real backend: instance (extensions from
  `window.VkSurface.GetRequiredExtensions()`), surface via
  `VkSurface.Create<AllocationCallbacks>(instance.ToHandle(), null)`, physical
  device pick (graphics+present family, `VK_KHR_swapchain` present, discrete
  preferred), logical device, swapchain + image views + renderpass +
  framebuffers, command pool/buffer, single-frame-in-flight sync, presents
  clear-color frames and recreates the swapchain on out-of-date/suboptimal.
  `TryCreate` returns null on any failure (GL fallback). Not yet wired into
  `BaseRenderer` scene rendering — GL stays active; `BaseRenderer.Initialize`
  logs the gate state when `OPENBVE_VULKAN=1`. The gate also attempts a
  one-shot backend bring-up on the host's Silk window (game and launcher
  renderers): on this GLFW setup a GL-created window has no `VkSurface`, so
  it logs "backend unavailable" and GL continues — verified live, no crash,
  no flicker. Full wiring therefore needs the window created Vulkan-first,
  which only makes sense once the scene renderer itself is Vulkan.
  (Also fixed during this work: the game window initially double-presented
  — Silk auto-swap plus the original explicit `SwapBuffers()` sites —
  causing visible menu/black flicker; the game window now uses explicit
  swaps with `ShouldSwapAutomatically=false`, matching the original
  OpenTK present points.)
- Opt-in flag: environment variable `OPENBVE_VULKAN=1` (no config-file option
  yet). Packages added: `Silk.NET.Vulkan.Extensions.KHR` 2.23.0 (only — the
  "some, not all" subset grows by one).
- **SPIR-V decision (for now):** official Khronos `glslangValidator` (16.7.0,
  downloaded from the glslang `main-tot` Windows release asset — tagged
  releases ship no binaries) used offline to compile the triangle shaders;
  resulting SPIR-V is checked in as byte arrays in
  `LibRender2/Vulkan/TriangleShaders.cs` with full provenance + GLSL sources
  in the header. No build-time shader compilation yet; when the real scene
  shaders migrate, revisit (build-time glslang vs checked-in blobs per shader).
  Note `-R` was needed for `gl_VertexID` → SPIR-V `VertexIndex`.
- LibRender2 `LangVersion` raised 7.3 → 12.0: Silk's managed Vulkan signatures
  use `ref readonly` parameters and `nuint`, unavailable in 7.3. Verified no
  regressions (full builds + GL self-test pass).
- Verification (`--vulkan-test` in OpenBVE, hidden harness): window created with
  `WindowOptions.DefaultVulkan`, backend presents 150/150 frames on the AMD
  Radeon iGPU here; external window capture shows the clear color and the
  RGB triangle. `RESULT PASS` written to the result file, exit 0.

Remaining for the exit criterion at this point: port `BaseRenderer` scene
rendering (or a parallel Vulkan scene path) behind the flag, SPIR-V build
integration for the real shader set. (Route-load exercise: see third slice.)

Parallel scene path (second slice, verified live):

- `VulkanBackend` grew a mesh pipeline: position+color vertex attributes,
  push-constant MVP, staging→device-local vertex buffer upload
  (`UploadMesh`), drawn when a mesh is uploaded (triangle pipeline remains
  the fallback). Mesh SPIR-V generated the same glslang-offline way
  (`LibRender2/Vulkan/MeshShaders.cs`, provenance in header).
- `--vulkan-scene-test[=<objectfile>]` harness: loads plugins, parses a real
  object file through the normal `Host.LoadObject` pipeline, flattens its
  meshes (StaticObject, or AnimatedObjectCollection first-state meshes) to a
  lambert-shaded triangle soup with material colors, uploads and presents a
  slow orbit. Verified: built-in limit sign renders; the Fujikyu 6000 addon
  car `6501.Animated` (user-supplied addon) renders recognizably — 11
  meshes, 67,200 vertices. No textures, depth buffer, or world transforms
  yet (hence the x-ray look); `Extensions.cfg` itself is train config, not
  loadable as an object — its referenced car files are the test inputs.
  Note: net10 output needs plugin DLLs copied into `Data/Plugins` for the
  harness. Handled by the build: `source/Plugins/Directory.Build.targets` mirrors
  each net48 plugin DLL into `<root>\net10.0-windows\Data\Plugins` and
  `<root>\net10.0\Data\Plugins`, the host/tool `CopyAssetsToData` targets also copy
  from the root `Data\Plugins`, and `source/PluginDependencyCopy.targets` copies the
  plugins' third-party deps (NAudio, NLayer, AssimpParser, Bve5_Parsing, ...) next to
  the host exe, where `RegisterPluginAssemblyResolving` loads them from.
- Camera math note: Silk.NET.Maths matrix storage uploads to GLSL push
  constants untransposed (verified numerically — transposing was the bug);
  its perspective is LH while look-at is RH, handled by the harness-side
  depth remap (the backend itself is convention-agnostic: it just pushes
  the 64 bytes it is given).

Remaining for the exit criterion at this point: textures/depth/world
transforms in the Vulkan path, `BaseRenderer` scene port behind the flag,
SPIR-V build integration for the real shader set. (All but the port and
SPIR-V build integration are covered by the third slice below.)

Depth + textures + transforms (third slice, verified live):

- Depth: D32Sfloat (fallback D24UnormS8Uint) optimal-tiling image recreated
  with the swapchain, second renderpass attachment cleared to 1.0, depth
  test/write LessOrEqual in both pipelines. Occlusion is now correct
  (previously x-ray see-through).
- Textures: mesh pipeline samples one combined-image-sampler (descriptor
  set 0, linear clamp, placeholder 1x1 white until replaced); vertex format
  gained UVs (stride 32); image upload is staging→image with layout
  barriers; decoding via System.Drawing in the backend (no new package),
  rows flipped for OpenBVE's bottom-left UV origin. Mesh shaders
  regenerated with the same offline glslang process (see MeshShaders.cs).
  The harness uploads the first material's daytime texture it finds —
  verified on the limit sign (digits legible) and the Fujikyu car
  (single-texture approximation; per-material texture atlases are future work).
- Transforms: harness soup can place meshes through yaw+translation
  (route-style placement is CPU-side matrix application before upload —
  the Vulkan path itself only sees final positions + push-constant MVP).
  Diagnosed en route: Silk.NET.Maths storage uploads to GLSL untransposed
  (transposing was the bug; center NDC now exactly 0,0 with w>0).
- Live route load under Vulkan: **exercised** via `--vulkan-route-test=<route.csv>`.
  Route parsing turns out to be GL-free in practice (`CreateStaticObject`
  only registers CPU-side `ObjectState`s; VAOs are created at render time),
  given three harness prerequisites: plugins loaded with the train-manager
  reference (the CSV parser's apply phase creates scripted trains through
  it), ensured object-state lists, and a null-guard in
  `Host.ShowObject/HideObject` (visibility library exists only after GL
  renderer init — a real robustness fix for headless parses). Verified on
  the Chasinai Ishinden Line route: 10,730 static + 1,024 dynamic states
  registered; objects within ±window of the first station (188k vertices)
  upload and present in Vulkan with correct world transforms (ground/
  station geometry recognizable in capture). Static objects only in this
  slice — tracks (RailPath GL geometry), trains, signals (dynamic states)
  and per-material textures are not yet in the Vulkan path. GL self-test
  and viewer builds still pass.
- Dynamics + per-material textures (fourth slice, verified live): the route
  harness now also flattens dynamic placed objects inside the static bounds
  and groups soup vertices by material daytime texture — one vertex buffer,
  one draw per texture group with per-group descriptor-set binds (256-set
  pool; slot 0 is the white placeholder). Verified on the Animated Object
  Demonstration Route (`RUTE\DemoRoute1 orig`): 247 static + 17 dynamic
  states, 54 texture groups uploaded, 30,237 vertices presented; capture
  shows the textured route corridor in correct world placement. Tracks need
  no separate path: rail/ground geometry already arrives as
  parser-created static objects (the `RailPath` overlay is debug lines only).
- Face topology fix + Vulkan-first game window (fifth slice, verified live):
  soup flattening initially fan-triangulated every face, garbling
  strip/quad faces into spikes converging on the first vertex (user-spotted
  in-game). `SceneSoup.ExpandFace` now expands per `FaceFlags`
  (Triangles/TriangleStrip/Quads/QuadStrip/Polygon), used by both the game
  path and the harnesses. And the game window itself now supports
  Vulkan-first creation behind the flag: `Screen` checks the probe, creates
  a `DefaultVulkan` window (`Program.VulkanSceneMode`), and `OpenBVEGame`
  loads/renders the route through `VulkanBackend` (static+dynamic soup,
  per-material textures, orbiting camera) with GL as fallback at creation
  time only. Verified live on the DemoRoute: route+train load completes
  (loader texture jobs degrade via `SilkGl.MarkUnavailable` — no GL context
  exists by design), corridor presents correctly in the game window.
  Remaining for full equivalence: trains/dynamic animation states, GL menu
  and HUD equivalents, sky/fog/lighting, and the `BaseRenderer` scene port
  proper (the harness path is still a parallel soup renderer, not the
  BaseRenderer draw pipeline).
- Transform/orientation fixes (user-reported, verified by capture):
  (1) `Vector3.Transform(matrix)` defaults to `ignoreW: true`, which skips the
  translation row — objects were rotated around the world origin instead of
  placed (the "pinching toward center" report). Soup vertex transforms now
  use `ignoreW: false` (full point transform); normals use `ignoreW: true`.
  Per-state centroid diagnostics confirm smooth 25 m stepping along track.
  (2) Vulkan NDC Y is down: camera matrices negate the clip-Y row (standard
  Vulkan Y-flip). (3) Texture rows are uploaded top-down like the GL plugins
  (memory row 0 = image top sampled at v=0; an early row flip here made trees
  upside down and was removed). Route selection now
  includes the whole route (vertex cap still applies), and both harness and
  game Vulkan cameras support drag-orbit + wheel-zoom with closer default
  framing. Note OpenBVE world axes: X right, Y up, Z forward (track
  direction); the GL renderer's Z-negation in translations is part of its
  convention and is already inside `ModelMatrix`.
- Texture / blend / fog / facing fixes (verified by harness screenshots on
  DemoRoute1): (1) top-down texture upload matching GL plugins (flip removed;
  negative-stride GDI copies flip back); (2) soup uploads processed `OpenBveApi`
  textures (`DecodedTexture`, parameters applied) via
  `VulkanBackend.AddTextureFromTexture` instead of re-decoding files, so
  color-key transparency (blue-keyed tree sprites) works — grouping by texture
  identity + parameters signature; (3) sampler wrap Repeat (GL content tiles
  with UVs outside [0,1]); (4) full blit-generated mip chains +
  `LinearMipmapLinear`; (5) alpha-blend pipeline for translucent faces (GL
  cutout rule inverted), depth-write off — soft pole shadows; (6) exponential
  fog via push constants (camera pos + fog color/density); (7) pole-facing:
  cameras built in renderer space with an RH look-at exactly like GL
  (screen-right = +X), orbit azimuth kept in world terms via negated Z offset
  (a world-space look-at + un-reflect mirrored left-right: right poles showed
  on the left); the soup also negates local Z before ModelMatrix, replicating
  `default.vert` (`pos.z = -pos.z`, normals too) — without it, geometry
  extending in local +Z (a pole's 20 m shadow plane, `Rotate,0,1,0,7`)
  extended toward the camera instead of away; (8) instance negotiates API
  1.3 -> 1.2 -> 1.1 -> 1.0 (this machine grants 1.3.0).
- Additive (glow) pipeline: per-group `SoupGroupBlendMode` (Opaque/Blend/
  Additive) in `SceneSoupData.GroupBlendModes` (`GroupBlend` bool still derived).
  Additive mirrors GL `BlendFunc(SrcAlpha, One)`, depth-write off, no-fog frag
  (`MeshShaders.FragmentAddSpv`), unshaded vertex color. Fallback additive ->
  blend -> opaque. Harnesses log `route soup groups by mode: ...`.
- Real fog + baked lighting (no shader regen): clear/fog color from
  `CurrentRoute.CurrentFog` (enabled iff Start<End and Start<600 like GL;
  density midpoint-matched onto the single exp term — linear: ln2/mid, exp:
  density²·mid; exact shapes are a later shader slice). `SceneSoup.Build`
  optionally takes light dir (soup space: OptionLightPosition with Z flipped,
  like GL's TransformedLightPosition), ambient/diffuse, and
  `OptionLightingResultingAmount` (ambient sum/480): per-channel
  `ambient + diffuse·max(0,n·L)` × GL day/night brightness (`1-0.7·blendFactor`
  without a distinct nighttime texture; blendFactor from per-state
  DaytimeNighttimeBlend). `DynamicLighting` routes call `UpdateLighting` per
  frame in Vulkan mode, picked up by throttled dynamic rebuilds. Defaults
  reproduce the previous hardcoded lambert (89/166 grey) exactly.
- Parser/animated compatibility audit (soup vs GL RenderFace):
  Handled: FaceFlags topologies; local-Z negation; keyframe matrix chains
  (`AnimatedVertex.MatrixChain` × `state.Matricies`, before the Z-negation like
  the shader); `TextureTranslation` UV transform (animated scrolling);
  `MaterialFlags.DisableLighting` (ambient-only shade); `Emissive` (unshaded
  stopgap); `GlowAttenuationData` via `Glow.GetDistanceFactor` baked with a
  camera proxy (last orbit eye for dynamics, focus center for statics);
  per-state DaytimeNighttimeBlend; animated Translation/Rotation/Scale via
  ModelMatrix in dynamic rebuilds; dynamic visibility filtering
  (`VisibleObjects` created headlessly + `InitializeVisibilityCpuOnly`, so
  Show/Hide variants are excluded instead of ghosting — falls back to all
  states until anything is shown); fingerprint includes model translation
  (door slides) and visible count.
  Approximated: emissive color lighting (unshaded), glow distance (bake-time
  proxy), material Color.A on blend/additive groups (no vertex alpha channel),
  static-soup lighting frozen at build.
  Deferred: nighttime textures + CrossFadeTexture (needs 2nd sampler binding),
  per-material WrapMode (single Repeat sampler), PBR/lightmap/normal/occlusion/
  emissive textures (ignored), overlay/cab sections (world space; filter does
  not distinguish overlay), per-frame visibility thread (initial snapshot only;
  statics drawn whole-route anyway).
  Compatible no-ops: `DisableTextureAlpha` (no GL consumer; MSTS setter only),
  `Specular` (GL OptionSpecularColor is black today), `NoShadow` (no shadow
  pass), `TransparentColor` (baked into DecodedTexture parameters).
- BaseRenderer wiring progress: headless `VisibleObjects`/`Fog` +
  `InitializeVisibilityCpuOnly` (above), real fog/lighting feeding the backend,
  and a Vulkan resize branch (`OnResize` tracks renderer screen size only; the
  backend recreates its swapchain on OutOfDate/Suboptimal; the Vulkan camera now
  uses the live window aspect instead of hardcoded 800/600).
  Remaining wiring slice (next): extract `NewRenderer.PrepareSceneState()`
  (view matrix :126, viewport :133, route-fog interpolation :153-203) shared by
  `RenderScene` and the Vulkan branch; run `World.UpdateAbsoluteCamera` in
  Vulkan mode so `Camera.Absolute*` track the player; replace the orbit camera
  with renderer matrices (`TranslationMatrix * CurrentViewMatrix *
  CurrentProjectionMatrix` via `SilkMathConversions.ToSilk`, with the same
  depth-remap/Y-flip and default.vert local-Z negation already replicated in
  the soup); guard `Touch.UpdateViewport` for headless. GL fallback untouched:
  everything stays behind `Program.VulkanSceneMode`.

### Phase 6 — Remove OpenTK (in progress)

- Remove the OpenTK reference project by project (LibRender2, OpenBVE,
  SoundManager, viewers/tools, InputDevicePlugins, OpenBveApi if any remain).
- **Exit criteria:** `rg -l OpenTK source --glob '*.csproj'` is empty and the
  `.cs` grep above finds no OpenTK mentions outside historical comments.

Progress so far:

- SoundManager: OpenTK reference removed (Phase 4).
- LibRender2 GL/windowing/input/OpenAL surfaces: Silk-only (Phases 1/3/4).
  Boundary types retyped: `BlendingFactor` → Silk, `MatrixMode` → own
  `LibRender2.MatrixMode`, GLUI/menu key events `OpenTK.Input.Key` →
  `OpenBveApi.Input.Key` (hosts translate Silk→api once via
  `SilkKeyMap`/`SilkKeyTranslation`), identity UBO staging is raw floats,
  dead OpenTK `GlCapabilities.CreateWindow` ladder and the
  `GameWindow`/`GraphicsMode` renderer fields deleted (hosts are all Silk
  windows now; menu VSync/FPS and VAO context checks route through
  `SilkWindow`/`IsGLContextCurrent`). GLUI modifier/drag polls go through
  `SilkInputState` (Silk keyboard/mouse reported by hosts, OpenTK fallback
  retained inside SilkInputState for legacy hosts).
- Cursors retyped: `OpenTK.MouseCursor` → own `LibRender2.CursorImage`
  (custom RGBA bitmaps or standard-cursor kinds), applied via the Silk mouse
  (`SilkInputState.ApplyCursor`); `BaseRenderer.SetCursor(CursorImage)` and
  all callers updated. Menu file-drop retyped `FileDropEventArgs` → `string[]`.
- `DisplayDevice` removed: DPI scale factor via Win32 `GetDpiForSystem`,
  monitor resolution enumeration via `SilkWindow.Monitor.GetAllVideoModes()`
  (lazily populated `Screen.AvailableResolutions`), and runtime mode switching
  via a small Win32 `ChangeDisplaySettingsEx` helper
  (`LibRender2.SilkNet.DisplayMode`) since Silk has no equivalent.
  `OpenTK.MathHelper.Clamp` → own `ClampHelper`; `AoPass.BentLightDir` →
  `OpenBveApi.Math.Vector3`; dead OpenTK math-conversion overloads deleted.
  LibRender2 code touched OpenTK only in the three `SilkInputState` fallback
  polls — since removed (see the TrainEditor2 update below), so LibRender2
  builds with no OpenTK reference at all.
- OpenBVE (main game): code is OpenTK-free (Touch retyped to
  `OpenBveApi.Math.Vector2`, crash-handler platform checks via
  `RuntimeInformation`, SDL2 joystick-view hack and dead
  `TryTranslateToOpenTK` deleted, legacy `GL.Color4` via Silk Legacy binding)
  and its csproj no longer references OpenTK/OpenTK.GLControl directly
  (OpenTK.dll still arrives transitively via LibRender2). GLSceneEditor,
  ObjectViewer and RouteViewer csprojs likewise dropped their OpenTK
  references (all build clean).
- Still OpenTK elsewhere: TrainEditor2 (`GLControl` motor preview — no Silk
  WinForms-embedding equivalent; **decision (2026-12-14): keep GLControl for
  now**), and InputDevicePlugins (see below). Update: LibRender2's OpenTK
  reference is now removed anyway — the three `SilkInputState` fallback polls
  are deleted (hosts that never report Silk input simply read "not pressed";
  all current hosts report), so LibRender2 is Silk-only and builds clean on
  both TFMs. OpenBVE (net10) likewise no longer receives OpenTK transitively.
- TrainEditor2 GL calls migrated to Silk (2026-12-15, "migrate the OGL to
  Silk OGL first"): motor-preview immediate mode (`Motor.Functions.cs`,
  ~96 call sites) now goes through `SilkGl.LegacyContext` (Begin/Vertex2/
  Color4/LoadMatrix/...) and core `SilkGl.Context` (Hint/BlendFunc/Viewport/
  Clear) over the GLControl-owned context via the wgl resolver; its
  `NewRenderer` cull disable and the Paint clear branch likewise. Local
  `Box2d` struct replaces OpenTK.Box2d. Silk references added in the project's
  existing packages.config style (HintPath, 2.23.0 lockstep).
- TrainEditor2 preview host migrated (2026-12-15): the embedded OpenTK
  GLControl is replaced by `LibRender2.SilkNet.SilkPreviewWindow`, a separate
  Silk GLFW window on its own STA thread (binds SilkGl over its context, runs
  `Renderer.Initialize` once, draws via the existing `DrawGlControl` command,
  polls mouse/keyboard per frame and marshals input to the UI thread).
  `Toolkit.Init` removed from Program.cs; OpenTK + OpenTK.GLControl references
  and packages.config entries removed — **no OpenTK references remain anywhere
  in the tree** (`rg -l OpenTK --glob '*.csproj'` is empty; remaining mentions
  are comments/history). Runtime-verified: form loads, preview thread runs,
  user confirmed "TrainEditor looks ok". Notable net48 trap found en route:
  IMouse.Position/MouseMove tokens fail JIT resolution in net48 hosts because
  Roslyn unifies Numerics.Vector2 to framework System.Numerics (4.0.0.0) while
  Silk's netstandard asset returns the Vectors-package Vector2 (4.1.3.0) —
  the preview reads position reflectively and polls instead of subscribing.
- InputDevicePlugins: **decision (2026-12-14): host snapshot API.** New
  `OpenBveApi.Interface.JoystickState` registry + `JoystickDeviceSnapshot`
  (index/name/guid/connected/axes/buttons/hat-direction-flags); the host
  registers a provider at startup (`Program.Joysticks.BuildSnapshots()`) and
  plugins read snapshots instead of polling a concrete input library.
  ZuikiInput migrated first (name-based device matching — snapshots carry no
  VID/PID — plus capability gates; OpenTK reference removed, builds clean).
  KatoInput, DenshaDeGoInput (incl. calibration UI and `InputTranslator`
  retype; LibUsb PS2 paths untouched) and SanYingInput (wrapper facade
  preserved over snapshots; `ConfigForm` unchanged) followed — all four
  plugins now have zero OpenTK mentions and no OpenTK csproj reference.
  Remaining OpenTK csproj references: none — LibRender2's reference was removed
  with the fallback polls, and TrainEditor2's (core + GLControl) went with the
  Silk preview-window host migration above.

## Building

- **SDK-style projects** (converted libraries, main game): `dotnet build` —
  this also performs NuGet restore.
- **Remaining old-style projects** (tools, most plugins): restore with NuGet
  (`nuget restore`) as before; they still target `net48`.
- Multi-target builds land in per-framework output folders
  (`bin_debug/<tfm>/`, `bin_release/<tfm>/`), while consumers and the
  deployment layout copy assemblies **flat**. A deployment folder must
  contain either the `net48` set or the `net10.0-windows` set — **never mix
  both**: whichever OpenBveApi sits next to the executable is the one the
  host loads and unifies plugins onto.

## Risks and open decisions

| Risk / decision | Detail |
|---|---|
| net48 plugins on a net10 host | Plugins touching WinForms/`System.Drawing` may need conversion even if they only use OpenBveApi. `AssemblyLoadContext` resolving unifies OpenBveApi, but framework surface differences remain the main plugin-compat risk. |
| OpenTK (net20) dll referenced from net10 builds | Until Phase 3, net10 builds still load the old OpenTK assembly for windowing/GL. This works but is a compat shim to watch, and it disappears only in Phase 6. |
| Framework-dll references | `PIEHid64Net` and `TolkDotNet` are framework-era binaries referenced by the game; their behaviour under net10 needs verification (PIEHid32Net is dropped with 32-bit). |
| CS-Script warnings | NU1701-style warnings from .NET-Framework-era packages (CS-Script) are expected noise during transition; watch for real load failures hiding among them. |
| Deployment packaging | `makefile`/installers still assume a flat `net48` `bin_release` layout. Packaging must learn the `<tfm>` folders and the no-mixing rule above. |
| GLFW vs SDL (Phase 3) | Resolved: GLFW (see Phase 3). Remaining per-host unknowns: exclusive fullscreen/`ChangeResolution`, `Closing` veto redesign, joystick GUID continuity for persisted bindings. |
| SPIR-V toolchain (Phase 5) | GLSL→SPIR-V compiler choice and build integration are undecided research items. |
