# OpenBveApi audit: can SkiaSharp / Silk.NET be used inside, compatibly?

**Question:** OpenBveApi still carries a System.Drawing/WinForms surface. Can it be
replaced by SkiaSharp (and Silk.NET where relevant) while retaining compatibility?

**Short answer:**

- **SkiaSharp — yes, but only additively and internally.** Signature-changing swaps are
  binary-breaking for net48 plugins. The one real candidate (MeshBuilder text overlay)
  needs *new* SKBitmap-typed APIs alongside the old ones; see "Phase 2 candidate" below.
- **Silk.NET — no role inside OpenBveApi today.** The API assembly contains no
  GL/windowing/input/audio code; its math types *are* the plugin-facing API shapes and
  cannot be re-typed to Silk.NET.Maths without breaking every plugin. Silk correctly
  stays in LibRender2 and the hosts.

## Compatibility constraints (why "just swap it" breaks)

1. **AssemblyVersion is pinned at 1.5.5.0** on all three TFMs
   (`Properties/AssemblyInfo.cs`). The net10 host loads net48 plugins by unifying their
   `OpenBveApi, Version=1.5.5.0` reference onto its own copy. Any removed/renamed/
   re-signed public member is a `MissingMethodException`/`TypeLoadException` for
   already-compiled plugins at the moment they touch it.
2. **Lazy assembly loading cuts both ways.** Referenced assemblies load on first
   touch of a signature that mentions them. *Adding* a reference (e.g. SkiaSharp) to
   OpenBveApi is safe for existing plugins **only if** no signature they already use
   gains a SkiaSharp type — and only in hosts that ship `SkiaSharp.dll` next to the exe
   (all in-repo hosts do, via LibRender2).
3. **TFM split is the current compat mechanism.** net48 and net10.0-windows expose the
   full surface (281 exported types, identical Drawing/WinForms member lists — probe
   below); plain net10.0 excludes the GDI types (279) and must stay that way.

## Evidence: built-assembly probe (MetadataLoadContext, 2026-12-15)

| TFM | AssemblyVersion | Exported types | Drawing/WinForms public members | Notable refs |
|---|---|---|---|---|
| net48 | 1.5.5.0 | 281 | 17 | System.Drawing, System.Windows.Forms, System.ServiceModel, CSScriptLibrary |
| net10.0-windows | 1.5.5.0 | 281 | 17 (identical list) | System.Drawing.Common, System.Windows.Forms, System.ServiceModel.Primitives |
| net10.0 (plain) | 1.5.5.0 | 279 | 4 (Color ops only, Drawing.Primitives) | no Drawing.Common/WinForms |

The 17 windows-only members: `Color24/32` implicit ops ×4,
`HostInterface.RegisterTexture(Bitmap,…)` ×1, `IInputDevice.Config(IWin32Window)`,
`InputDevicePlugin.CallPluginConfig(IWin32Window,…)`,
`Translations.ListLanguages/SelectedLanguage(ComboBox)` ×3,
`Package.PackageImage` (Image field), `BitmapOrigin` ctor×2 + field,
`TextOverlay.AddTextToBitmap`, `Texture(Bitmap)` ctor×2.

## Site-by-site verdicts

| # | Site | Public? | Current tech | Swap to Skia/Silk? | Verdict |
|---|---|---|---|---|---|
| a | `Colors.Color24/32` implicit `System.Drawing.Color` ops | Public | Drawing.Primitive `Color` struct | N/A — Primities `Color` is cross-platform shared-framework, present on plain net10.0 | **Keep.** Not GDI. |
| b | `Textures.BitmapOrigin`, `Texture(Bitmap)` ctors | Public | GDI `Bitmap` pixel extraction + format conversion | Signature-bound (Bitmap in). Internal Skia conversion would still need Bitmap out | **Keep** (windows TFMs); already excluded on plain net10.0 |
| c | `Textures.StreamingGifOrigin` | Public (Stream-based signature — Drawing-free) | GDI `Image` frame decode → indexed frames | **Blocked:** managed SkiaSharp 4.159 exposes GIF `FrameCount`/`GetFrameInfo` but no per-frame pixel decode (probe-verified); paletted frame production has no Skia equivalent | **Keep** GDI internally |
| d | `Textures.TextOverlay.AddTextToBitmap` | Public static | GDI `Graphics`/`Font` text draw, Bitmap in/out | Additive SKBitmap overload feasible (see Phase 2) | **Keep signature;** optional additive Skia twin |
| e | `HostInterface.RegisterTexture(Bitmap,…)` | Public virtual | default `return false`; hosts override | Removing = binary break. Additive `RegisterTexture(SKBitmap,…)` virtual with default impl is safe | **Keep;** additive twin is the Phase-2 path |
| f | `Packages.Package.PackageImage` (decode at `Packages.cs:506`) | Public field (`Image`) | GDI `Image.FromFile` | Decode via Skia then convert back to Bitmap = pointless (adds Api→SkiaSharp dep, same output type) | **Keep** |
| g | `MeshBuilder` daytime-texture `new Bitmap(path)` + text overlay (`MeshBuilder.cs:130-137`) | Public class, internal path | GDI decode + TextOverlay → `RegisterTexture(Bitmap)` | The one real migration candidate (Phase 2 below) | **Phase 2 candidate** |
| h | `Translations.ListLanguages/SelectedLanguage(ComboBox)`, `IInputDevice.Config(IWin32Window)`, `CallPluginConfig` | Public | WinForms | Silk.NET has no widget toolkit; these serve plugin/host WinForms dialogs | **Keep** windows-only (`#if` already) |
| i | `Translations.ShowLanguageError` (MessageBox) | Private | WinForms MessageBox | Already `#if`'d with Console fallback | **Done** |
| j | `FileSystem` Registry (Loksim path, `FileSystem.cs:120`) | Internal | Win32 Registry | No Silk/Skia equivalent (OS API) | **Keep;** already double-guarded (runtime platform check + `#if`) |
| k | `FileSystem` ACL check | Internal | `FileSystemAclExtensions` | Already `OperatingSystem.IsWindows()`-guarded | **Done** |
| l | `System/Interop.cs` WCF contracts (`IAtsPluginProxy`/callback) | Public | System.ServiceModel (framework on net48, Primitives pkg on net10) | Silk has no WCF/named-pipe RPC; the 32-bit proxy transport *is* WCF | **Keep** |
| m | `FunctionScripts/CSAnimationScript` (CS-Script) | Public class, used by Formats.OpenBve | CSScriptLibrary (net45-only asset, NU1701 inherent) | Scripting semantics compat risk; Roslyn swap is a separate project, unrelated to Skia/Silk | **Keep** |
| n | `OpenBveApi.Math.*` types | Public API shapes | Hand-rolled double math | Re-typing to Silk.NET.Maths/System.Numerics = signature break for all plugins | **Keep** |
| o | `Input.Key` enum, `HostApplication.OpenTK` member | Public enums | Legacy plugin-facing identifiers | Removal/reorder = binary break; translation already lives in hosts/LibRender2 | **Keep** |
| p | Ude/Charset, SharpCompress, Encoding.CodePages | Internal/deps | — | Unrelated to Skia/Silk | N/A |

Internal-caller evidence (greps, 2026-12-15): the only in-repo caller of the Bitmap
`RegisterTexture` overload is `MeshBuilder` (via TextOverlay); no plugin calls the
Bitmap overload (all call the `string`/`Texture` overloads). `TextOverlay`'s only
caller is `MeshBuilder`. `BitmapOrigin`/`StreamingGifOrigin` internal references are
the TextureOrigin equality/clone paths in `Textures.Functions.cs`.

## Phase 2 candidate (the one worthwhile Skia migration)

Migrate the MeshBuilder text-overlay path (items d/e/g) additively:

1. Add `SkiaSharp` PackageReference (4.159.0, pinned with LibRender2) to OpenBveApi.
   Lazy-load safety: existing plugins never touch SKBitmap signatures; in-repo hosts
   already ship `SkiaSharp.dll` next to the exe.
2. Add public `TextOverlay.AddTextToBitmap(SKBitmap, …)` (Skia twin; old Bitmap
   signature untouched).
3. Add `HostInterface.RegisterTexture(SKBitmap texture, TextureParameters, out Texture)`
   virtual with default `return false` (binary-compatible addition); hosts override
   via `TextureManager.RegisterTextureSkia` (already exists in LibRender2).
4. MeshBuilder: decode daytime texture with `SKBitmap.Decode`, draw via the Skia
   twin, register via the new virtual; fall back to the GDI path when it returns false
   (keeps behavior on hosts without the override, e.g. legacy TrainEditor).
5. QA: GDI vs Skia font metrics differ (fallback fonts, measurement) — signage objects
   using material text need visual comparison before flipping the default.

Not done in this audit: steps are documented, not implemented, pending that visual QA.

## Silk.NET inside OpenBveApi: verdict

No. Grep evidence: zero Silk references in code or project file (comments only). There
is no GL, windowing, input, or audio code in the API assembly to migrate; its public
math/input/host-enum shapes are the compatibility surface itself. Adding Silk packages
would burden every plugin's runtime closure for no internal gain. If a future API
addition needs GPU-adjacent types, the additive-internal rule above applies (new
members only, lazy-load safe).

## Rules for future work (derived from the above)

- Never remove/rename/re-sign a public member; AssemblyVersion stays 1.5.5.0.
- New assembly references in OpenBveApi must be lazy-load safe: hosts ship the DLL,
  existing plugins must never need it unless they call a new API (compile-time opt-in).
- Plain net10.0 must remain Drawing/WinForms-free (probe counts: 279 types, 4 members).
- Anything Bitmap-typed stays behind `#if NETFRAMEWORK || WINDOWS`.
