# Shader layout

Files are grouped by purpose. `LibRender2.csproj` embeds them with **flat**
manifest names (`LibRender2.<filename>`), so shader loaders and `#include`
directives do not need to know about these folders.

| Folder | Contents |
|---|---|
| `core/` | Main geometry and sky programs (`default`, `sky`, `line`, `rectangle`, `text`, `picking`, `fullscreen`) |
| `post/` | Post-processing fragment passes and `post.vert` / `post_spd.comp` |
| `compute/` | Compute kernels (AO, bilateral, froxel lighting, shadow filter) |
| `common/` | Shared GLSL includes (`pbr.glsl`, `common_ao.glsl`, `common_color.glsl`, `tonemap/display.glsl` for the LUT shaper and sRGB encode, `tonemap/tonemap.glsl` for the operators) |
| `upscale/` | FSR1 / SGSR1 upscaler fragments |
| `shadow/` | Shadow depth map vertex/fragment programs |
| `data/` | Generated `sky_lut.bin` (baked by `DevTools/SkyLutGenerator`) |

Display transforms are not in here: `assets/Environments/tonemap-luts.bin` holds the
AgX, Filmic, ACES 1.3 and ACES 2.0 cubes, baked from Blender's OCIO config by
`tools/bake-tonemap-luts.py`.

When adding a shader, put it in the matching folder and add the extension to
the wildcard entry in `LibRender2.csproj`. Keep `#include` paths relative to
the manifest name (e.g. `#include "common_ao.glsl"`, not `common/common_ao.glsl`).
