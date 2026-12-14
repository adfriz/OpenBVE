//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2025, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//2. Redistributions in binary form must reproduce the above copyright notice,
//   this list of conditions and the following disclaimer in the documentation
//   and/or other materials provided with the distribution.
//
//THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
//ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
//WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
//DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
//ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
//(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
//LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
//ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using LibRender2.PostProcessing;
using LibRender2.SilkNet;
using OpenBveApi;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using Silk.NET.OpenGL;
using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace LibRender2.Upscaling
{
        /// <summary>
        /// Spatial upscaler framework (AMD FSR 1.0 fused EASU+RCAS / Qualcomm SGSR v1).
        ///
        /// Pipeline (when active):
        ///   1. BeginScene(): the 3D world is rendered into a low-resolution framebuffer
        ///      object (color texture RGBA8 + depth/stencil renderbuffer at scene size).
        ///      If the window context has MSAA samples, multisampled renderbuffers are
        ///      used and resolved into the scene texture via glBlitFramebuffer.
        ///   2. EndScene(): the low-res scene texture is upscaled + sharpened to the
        ///      default framebuffer at native window resolution by a single-pass
        ///      fragment shader driven by a fullscreen triangle. No intermediate
        ///      textures, no per-resize recompilation (uniform updates only).
        ///   3. HUD / overlays / menus are drawn afterwards at native resolution,
        ///      never through the upscaler.
        ///
        /// When the selected mode is Off, the class is fully dormant (no GL state
        /// changes, zero overhead) and the world renders straight to the window as before.
        /// </summary>
        public class Upscaler : IDisposable
        {
                /// <summary>Holds a reference to the base renderer</summary>
                private readonly BaseRenderer renderer;
                /// <summary>Cached Silk binding (null when unavailable; every GL site then no-ops, matching the other migrated leaves).</summary>
                private readonly Silk.NET.OpenGL.GL gl;

                // --- GL objects ---
                private int programHandle;
                private int sceneTexture;
                private int sceneFbo;
                private int sceneDepthTexture;
                private int msaaFbo;
                private int msaaColorRbo;
                private int msaaDepthRbo;
                // Full-resolution image used when high-frequency post effects must run after upscaling.
                private RenderTarget afterTarget;

                // --- uniform locations (cached once per program) ---
                private int uSrcLoc;
                private int uEasuCon0Loc;
                private int uInputSizeLoc;
                private int uTexelStepLoc;
                private int uDstResInvLoc;
                private int uSharpnessLoc;
                private int uEdgeSharpnessLoc;

                // --- current configuration state ---
                private UpscalerMode configuredMode = UpscalerMode.Off;
                private bool configuredDenoise;
                private int configuredSceneW;
                private int configuredSceneH;
                private int configuredWindowW;
                private int configuredWindowH;
                private bool configured;

                /// <summary>Whether the upscaler was initialized successfully for the current context</summary>
                public bool Available { get; private set; }
                /// <summary>Whether shader compilation or framebuffer creation failed at runtime; the upscaler disables itself</summary>
                public bool Failed { get; private set; }

                /// <summary>The currently selected upscaler mode</summary>
                public UpscalerMode Mode => renderer.currentOptions.UpscalerMode;

                /// <summary>
                /// Temporarily bypasses the upscaler (scene renders straight to the window).
                /// Used when there is no real scene to upscale, e.g. an empty RouteViewer.
                /// </summary>
                public bool Suppressed { get; set; }

                /// <summary>Whether the upscaler will process the world this frame</summary>
                public bool Active => !Suppressed && Mode != UpscalerMode.Off && Available && !Failed;

                /// <summary>Width of the low-resolution scene render target</summary>
                public int SceneWidth => configuredSceneW;

                /// <summary>Height of the low-resolution scene render target</summary>
                public int SceneHeight => configuredSceneH;

                /// <summary>Whether rendering is currently taking place inside the low-resolution scene phase</summary>
                internal bool ScenePhaseActive { get; private set; }

                /// <summary>MSAA samples of the window; dropped to zero if the multisample target cannot be created</summary>
                private int msaaSamples;

                /// <summary>
                /// Sampleable depth of the low-resolution scene. Exposed so the compositor's AO pass can
                /// run with upscaling enabled (AO runs before the upscale in the recommended pipeline).
                /// </summary>
                public int SceneDepthTexture => sceneDepthTexture;

                // Framebuffer and viewport of the pass which rendered before us. Normally the
                // default framebuffer, but the compositor's offscreen target when post FX is on.
                private int previousFramebuffer;
                private readonly int[] previousViewport = new int[4];
                private bool havePreviousTarget;

                // Uniforms only depend on these values, so identical frames skip every write.
                private struct UniformConfig : IEquatable<UniformConfig>
                {
                        public UpscalerMode Mode;
                        public int SceneWidth;
                        public int SceneHeight;
                        public int WindowWidth;
                        public int WindowHeight;
                        public float Sharpness;

                        public bool Equals(UniformConfig other)
                        {
                                return Mode == other.Mode && SceneWidth == other.SceneWidth && SceneHeight == other.SceneHeight &&
                                       WindowWidth == other.WindowWidth && WindowHeight == other.WindowHeight && Sharpness == other.Sharpness;
                        }

                        public override bool Equals(object obj)
                        {
                                return obj is UniformConfig && Equals((UniformConfig)obj);
                        }

                        public override int GetHashCode()
                        {
                                return Mode.GetHashCode() ^ SceneWidth ^ (SceneHeight << 11) ^ (WindowWidth << 22) ^ WindowHeight ^ Sharpness.GetHashCode();
                        }
                }

                // Mode Off is never configured, so the default value never matches a real frame.
                private UniformConfig uploadedUniforms;

                public Upscaler(BaseRenderer renderer)
                {
                        this.renderer = renderer;
                        gl = SilkGl.Context;
                        // No framebuffer objects means no low-resolution scene target; leave
                        // Available false so the renderers keep drawing straight to the window.
                        if (renderer.Capabilities == null || !renderer.Capabilities.IsAtLeast(3, 0))
                        {
                                renderer.currentHost?.AddMessage(MessageType.Warning, false, "Spatial upscaling needs OpenGL 3.0; using native resolution.");
                                return;
                        }
                        Available = true;
                        try
                        {
                                msaaSamples = renderer.SilkWindow != null ? Math.Max(0, renderer.SilkWindow.Samples ?? 0) : 0;
                        }
                        catch
                        {
                                msaaSamples = 0;
                        }
                }

                /// <summary>The internal render scale for the selected quality preset</summary>
                private double GetEffectiveScale()
                {
                        UpscalerQuality quality = UpscalerPresets.SnapToMode(Mode, renderer.currentOptions.UpscalerQuality);
                        return UpscalerPresets.GetRenderScale(quality);
                }

                /// <summary>
                /// Computes the low-resolution scene size for the given window size from the
                /// current options. Pure math - safe to call outside the render thread / without
                /// touching any GL objects.
                /// </summary>
                public void ComputeSceneSize(int windowWidth, int windowHeight, out int sceneWidth, out int sceneHeight)
                {
                        double scale = GetEffectiveScale();
                        sceneWidth = Math.Max(1, (int)Math.Round(windowWidth * scale));
                        sceneHeight = Math.Max(1, (int)Math.Round(windowHeight * scale));
                }

                /// <summary>
                /// Binds the low-resolution scene framebuffer and switches the viewport.
                /// Call immediately before the world rendering (and before the scene clear).
                /// </summary>
                public void BeginScene()
                {
                        int windowW = renderer.Screen.Width;
                        int windowH = renderer.Screen.Height;

                        // Save the caller's target. When post processing is enabled this is the
                        // compositor's offscreen texture, and the upscaled scene must go there.
                        havePreviousTarget = true;
                        if (gl != null)
                        {
                                // GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding member.
                                gl.GetInteger(GetPName.DrawFramebufferBinding, out previousFramebuffer);
                                unsafe
                                {
                                        fixed (int* pin = previousViewport)
                                        {
                                                gl.GetInteger(GetPName.Viewport, pin);
                                        }
                                }
                        }

                        ComputeSceneSize(windowW, windowH, out int sceneW, out int sceneH);

                        UpscalerMode mode = Mode;
                        bool denoise = renderer.currentOptions.UpscalerDenoise;

                        bool reconfigure = !configured ||
                                configuredMode != mode ||
                                configuredDenoise != denoise ||
                                configuredSceneW != sceneW ||
                                configuredSceneH != sceneH ||
                                configuredWindowW != windowW ||
                                configuredWindowH != windowH;

                        if (reconfigure)
                        {
                                // Rebuild everything (cheap: happens only on setting changes / resizes)
                                DisposeGlObjects();
                                configuredMode = mode;
                                configuredDenoise = denoise;
                                configuredSceneW = sceneW;
                                configuredSceneH = sceneH;
                                configuredWindowW = windowW;
                                configuredWindowH = windowH;
                                configured = true;

                                try
                                {
                                        CreateProgram(mode, denoise);
                                        CreateSceneTargets(sceneW, sceneH);
                                        Failed = false;
                                }
                                catch (Exception ex)
                                {
                                        renderer.currentHost.AddMessage(MessageType.Error, false, "The upscaler failed to initialize and has been disabled: " + ex.Message);
                                        Failed = true;
                                        gl?.GetError();
                                        DisposeGlObjects();
                                        RestoreCallerTarget(windowW, windowH);
                                        return;
                                }
                        }

                        ScenePhaseActive = true;

                        if (msaaSamples > 1)
                        {
                                gl?.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)msaaFbo);
                        }
                        else
                        {
                                gl?.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)sceneFbo);
                        }

                        gl?.Viewport(0, 0, (uint)sceneW, (uint)sceneH);
                }

                /// <summary>
                /// Re-binds the low-resolution scene framebuffer after another subsystem
                /// (e.g. the cascaded shadow pass) has bound its own framebuffer and reset
                /// the binding to the default framebuffer. No-op outside the scene phase.
                /// </summary>
                internal void RebindTarget()
                {
                        if (!ScenePhaseActive)
                        {
                                return;
                        }

                        if (msaaSamples > 1)
                        {
                                gl?.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)msaaFbo);
                        }
                        else
                        {
                                gl?.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)sceneFbo);
                        }

                        gl?.Viewport(0, 0, (uint)configuredSceneW, (uint)configuredSceneH);
                }

                /// <summary>Restores the framebuffer and viewport which were active before the low-resolution pass</summary>
                private void RestoreCallerTarget(int windowW, int windowH)
                {
                        gl?.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)(havePreviousTarget ? previousFramebuffer : 0));
                        if (havePreviousTarget && previousViewport[2] > 0 && previousViewport[3] > 0)
                        {
                                gl?.Viewport(previousViewport[0], previousViewport[1], (uint)previousViewport[2], (uint)previousViewport[3]);
                        }
                        else
                        {
                                gl?.Viewport(0, 0, (uint)windowW, (uint)windowH);
                        }
                        havePreviousTarget = false;
                }

                /// <summary>
                /// Resolves and upscales the low-resolution scene to the target of the previous pass,
                /// then restores the native viewport. Call after the world rendering, before
                /// any HUD / overlay / menu rendering.
                /// </summary>
                public void EndScene()
                {
                        if (!ScenePhaseActive)
                        {
                                return;
                        }

                        ScenePhaseActive = false;

                        int windowW = configuredWindowW;
                        int windowH = configuredWindowH;

                        // 1. Resolve MSAA scene into the scene texture
                        if (msaaSamples > 1 && gl != null)
                        {
                                gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, (uint)msaaFbo);
                                gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, (uint)sceneFbo);
                                // Resolve depth as well so the AO pass can sample the same surfaces the
                                // upscaler used, instead of seeing an empty depth buffer.
                                gl.BlitFramebuffer(0, 0, configuredSceneW, configuredSceneH, 0, 0, configuredSceneW, configuredSceneH,
                                        ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit, BlitFramebufferFilter.Nearest);
                        }

                        int sourceTexture = sceneTexture;
                        Compositor compositor = renderer.Compositor;
                        if (compositor != null)
                        {
                                // AO is prepared here only when it has to run after the upscale.
                                // When it sits ahead of a low-resolution pass it runs inside
                                // ProcessBeforeUpscale instead, preserving the configured order.
                                compositor.PrepareAfterUpscale(renderer, sceneDepthTexture, windowW, windowH,
                                        configuredSceneW, configuredSceneH);
                                sourceTexture = compositor.ProcessBeforeUpscale(renderer, sourceTexture,
                                        sceneDepthTexture, configuredSceneW, configuredSceneH);
                        }

                        // 2. Upscale + sharpen into an offscreen target for full-res effects.
                        bool afterPasses = compositor != null && compositor.HasFullResolutionPasses;
                        if (afterPasses)
                        {
                                if (afterTarget == null || afterTarget.Width != windowW || afterTarget.Height != windowH)
                                {
                                        afterTarget?.Dispose();
                                        afterTarget = new RenderTarget(windowW, windowH, false, RenderTargetFormat.Sdr);
                                }
                                afterTarget.Bind();
                        }
                        else
                        {
                                RestoreCallerTarget(windowW, windowH);
                        }

                        // Save blend factors and set clean raster state for the fullscreen pass
                        Silk.NET.OpenGL.BlendingFactor srcFactor = renderer.GetBlendSrcFactor();
                        Silk.NET.OpenGL.BlendingFactor dstFactor = renderer.GetBlendDestFactor();
                        bool blendWasEnabled = renderer.IsBlendEnabled();

                        gl?.Disable(EnableCap.DepthTest);
                        gl?.DepthMask(false);
                        gl?.Disable(EnableCap.CullFace);
                        gl?.Disable(EnableCap.ScissorTest);
                        gl?.Disable((GLEnum)0x0BC0); // GL_ALPHA_TEST - no Silk EnableCap member
                        gl?.Disable(EnableCap.Blend);
                        gl?.ColorMask(true, true, true, true);

                        // Program switching must go through the renderer's current shader tracking.
                        // The active shader stays referenced (mirrors AbstractShader.Deactivate()):
                        // it is only flagged inactive so the next Activate() call rebinds its
                        // program. Nulling CurrentShader would crash the SetAlphaFunc() /
                        // SetBlendFunc() callers in the overlay pass.
                        if (renderer.CurrentShader != null)
                        {
                                renderer.CurrentShader.IsActive = false;
                        }
                        gl?.UseProgram((uint)programHandle);

                        renderer.dummyVao.Bind();

                        // GL 4.5+ binds straight to a texture unit; older contexts fall back to
                        // ActiveTexture + BindTexture.
                        TextureBinder.Bind(0, sourceTexture);

                        // Every uniform below depends only on these values. Re-sending the same
                        // values each frame is pure driver overhead, so upload them on change.
                        float sharpness;
                        switch (configuredMode)
                        {
                                case UpscalerMode.Fsr1:
                                        sharpness = (float)Math.Min(1.0, Math.Max(0.0, renderer.currentOptions.UpscalerSharpnessFsr));
                                        break;
                                default:
                                        sharpness = (float)Math.Min(1.0, Math.Max(0.0, renderer.currentOptions.UpscalerSharpnessSgsr));
                                        break;
                        }

                        UniformConfig config = new UniformConfig
                        {
                                Mode = configuredMode,
                                SceneWidth = configuredSceneW,
                                SceneHeight = configuredSceneH,
                                WindowWidth = windowW,
                                WindowHeight = windowH,
                                Sharpness = sharpness
                        };
                        if (!uploadedUniforms.Equals(config))
                        {
                                uploadedUniforms = config;
                                float scaleX = (float)(configuredSceneW / (double)windowW);
                                float scaleY = (float)(configuredSceneH / (double)windowH);

                                if (configuredMode == UpscalerMode.Fsr1)
                                {
                                        gl?.ProgramUniform1((uint)programHandle, uSrcLoc, 0);
                                        gl?.ProgramUniform4((uint)programHandle, uEasuCon0Loc, scaleX, scaleY, 0.5f * scaleX - 0.5f, 0.5f * scaleY - 0.5f);
                                        gl?.ProgramUniform2((uint)programHandle, uTexelStepLoc, 1.0f / configuredSceneW, 1.0f / configuredSceneH);
                                        gl?.ProgramUniform2((uint)programHandle, uDstResInvLoc, 1.0f / windowW, 1.0f / windowH);
                                        gl?.ProgramUniform1((uint)programHandle, uSharpnessLoc, sharpness);
                                }
                                else
                                {
                                        // Qualcomm SGSR v1 (mobile + edge direction variant)
                                        gl?.ProgramUniform1((uint)programHandle, uSrcLoc, 0);
                                        gl?.ProgramUniform2((uint)programHandle, uInputSizeLoc, (float)configuredSceneW, (float)configuredSceneH);
                                        gl?.ProgramUniform2((uint)programHandle, uTexelStepLoc, 1.0f / configuredSceneW, 1.0f / configuredSceneH);
                                        gl?.ProgramUniform1((uint)programHandle, uEdgeSharpnessLoc, 1.0f + sharpness);
                                }
                        }

                        gl?.DrawArrays(PrimitiveType.Triangles, 0, 3);

                        // 3. Restore state for the native-resolution overlay pass
                        TextureBinder.Bind(0, 0);
                        TextureBinder.ResetActiveUnit();
                        gl?.UseProgram(0);
                        renderer.LastBoundTexture = null;
                        renderer.lastVAO = -1;

                        if (blendWasEnabled)
                        {
                                gl?.Enable(EnableCap.Blend);
                                // BaseRenderer still speaks OpenTK blending factors until its own leaf.
                                gl?.BlendFunc((BlendingFactor)(int)srcFactor, (BlendingFactor)(int)dstFactor);
                        }

                        if (afterPasses)
                        {
                                RestoreCallerTarget(windowW, windowH);
                                // Every remaining effect - including AO and TAA - runs in the
                                // configured order; the compositor presents the last active one.
                                compositor.ProcessAfterUpscale(renderer, afterTarget.ColorTexture, windowW, windowH,
                                        configuredSceneW, configuredSceneH);
                        }
                }

                /// <summary>Compiles the shader program for the given mode. The GLSL sources
                /// live in assets/Shaders/core and assets/Shaders/upscale and are compiled into LibRender2
                /// as embedded resources (same mechanism as AbstractShader).</summary>
                private void CreateProgram(UpscalerMode mode, bool denoise)
                {
                        string fragmentSource;
                        if (mode == UpscalerMode.Fsr1)
                        {
                                fragmentSource = LoadShaderResource("fsr1.frag");
                                if (denoise)
                                {
                                        // Insert the RCAS denoiser define right after the #version
                                        // line (all preprocessor directives except #version, and
                                        // any amount of comments, must precede nothing else - a
                                        // #define before #version is illegal GLSL).
                                        int versionStart = fragmentSource.IndexOf("#version", StringComparison.Ordinal);
                                        if (versionStart >= 0)
                                        {
                                                int lineEnd = fragmentSource.IndexOf('\n', versionStart);
                                                if (lineEnd >= 0)
                                                {
                                                        fragmentSource = fragmentSource.Substring(0, lineEnd + 1)
                                                                + "// RCAS denoiser enabled via options\n#define FSR_RCAS_DENOISE 1\n"
                                                                + fragmentSource.Substring(lineEnd + 1);
                                                }
                                        }
                                }
                        }
                        else
                        {
                                fragmentSource = LoadShaderResource("sgsr1.frag");
                        }

                        string vertexSource = LoadShaderResource("fullscreen.vert");

                        if (mode == UpscalerMode.Sgsr1 && renderer.Capabilities != null && renderer.Capabilities.IsAtLeast(4, 0))
                        {
                                // GL 4.0+ gathers four texels per instruction. The same shader
                                // keeps its twelve plain fetches for older contexts, and a
                                // failed compile here falls back to that portable variant.
                                string gatherSource = fragmentSource.Replace("#version 330 core",
                                        "#version 460 core\n#define SGSR_GATHER_PATH 1");
                                string gatherVertex = vertexSource.Replace("#version 330 core", "#version 460 core");
                                try
                                {
                                        programHandle = BuildProgram(gatherVertex, gatherSource);
                                        CacheUniformLocations();
                                        return;
                                }
                                catch (Exception ex)
                                {
                                        renderer.currentHost?.AddMessage(MessageType.Warning, false,
                                                "SGSR gather path unavailable, using the portable shader: " + ex.Message);
                                        gl?.GetError();
                                }
                        }

                        programHandle = BuildProgram(vertexSource, fragmentSource);
                        CacheUniformLocations();
                }

                /// <summary>Compiles and links a shader pair into a new program</summary>
                private int BuildProgram(string vertexSource, string fragmentSource)
                {
                        if (gl == null)
                        {
                                throw new InvalidOperationException("Silk.NET.OpenGL unavailable - cannot build upscaler program");
                        }
                        int program = (int)gl.CreateProgram();
                        int vertexShader = 0;
                        int fragmentShader = 0;
                        try
                        {
                                vertexShader = CompileShader(ShaderType.VertexShader, vertexSource);
                                fragmentShader = CompileShader(ShaderType.FragmentShader, fragmentSource);
                                gl.AttachShader((uint)program, (uint)vertexShader);
                                gl.AttachShader((uint)program, (uint)fragmentShader);
                                gl.BindFragDataLocation((uint)program, 0, "fragColor");
                                gl.LinkProgram((uint)program);
                                gl.GetProgram((uint)program, ProgramPropertyARB.LinkStatus, out int success);
                                if (success == 0)
                                {
                                        throw new Exception("Shader link error: " + gl.GetProgramInfoLog((uint)program));
                                }
                                return program;
                        }
                        catch
                        {
                                gl.DeleteProgram((uint)program);
                                throw;
                        }
                        finally
                        {
                                if (vertexShader != 0)
                                {
                                        gl.DeleteShader((uint)vertexShader);
                                }
                                if (fragmentShader != 0)
                                {
                                        gl.DeleteShader((uint)fragmentShader);
                                }
                        }
                }

                /// <summary>Caches the locations of the uniforms used by the active upscaler program</summary>
                private void CacheUniformLocations()
                {
                        // Uniforms that do not exist in the active program return -1,
                        // which GL.ProgramUniform* silently ignores.
                        uSrcLoc = gl != null ? gl.GetUniformLocation((uint)programHandle, "uSrc") : -1;
                        uEasuCon0Loc = gl != null ? gl.GetUniformLocation((uint)programHandle, "uEasuCon0") : -1;
                        uInputSizeLoc = gl != null ? gl.GetUniformLocation((uint)programHandle, "uInputSize") : -1;
                        uTexelStepLoc = gl != null ? gl.GetUniformLocation((uint)programHandle, "uTexelStep") : -1;
                        uDstResInvLoc = gl != null ? gl.GetUniformLocation((uint)programHandle, "uDstResInv") : -1;
                        uSharpnessLoc = gl != null ? gl.GetUniformLocation((uint)programHandle, "uSharpness") : -1;
                        uEdgeSharpnessLoc = gl != null ? gl.GetUniformLocation((uint)programHandle, "uEdgeSharpness") : -1;
                }

                /// <summary>Opens an embedded resource of the LibRender2 assembly</summary>
                private static Stream OpenShaderResource(string name)
                {
                        Stream stream = typeof(Upscaler).Assembly.GetManifestResourceStream("LibRender2." + name);
                        if (stream == null)
                        {
                                throw new Exception("Missing embedded resource: LibRender2." + name);
                        }
                        return stream;
                }

                /// <summary>Reads an embedded shader source file (UTF-8) into a string</summary>
                private static string LoadShaderResource(string name)
                {
                        using (Stream stream = OpenShaderResource(name))
                        {
                                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                                {
                                        return reader.ReadToEnd();
                                }
                        }
                }

                /// <summary>Compiles an individual shader object</summary>
                private int CompileShader(ShaderType type, string source)
                {
                        if (gl == null)
                        {
                                throw new InvalidOperationException("Silk.NET.OpenGL unavailable - cannot compile upscaler shaders");
                        }
                        int shader = (int)gl.CreateShader(type);
                        gl.ShaderSource((uint)shader, source);
                        gl.CompileShader((uint)shader);
                        gl.GetShader((uint)shader, ShaderParameterName.CompileStatus, out int status);
                        if (status == 0)
                        {
                                string infoLog = gl.GetShaderInfoLog((uint)shader);
                                gl.DeleteShader((uint)shader);
                                throw new Exception(type + " compile error: " + infoLog);
                        }
                        return shader;
                }

                /// <summary>Creates the low-resolution scene texture and framebuffers</summary>
                private void CreateSceneTargets(int width, int height)
                {
                        if (gl == null)
                        {
                                throw new InvalidOperationException("Silk.NET.OpenGL unavailable - cannot create upscaler targets");
                        }
                        sceneTexture = (int)gl.GenTexture();
                        gl.BindTexture(TextureTarget.Texture2D, (uint)sceneTexture);
                        unsafe
                        {
                                gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)width, (uint)height, 0,
                                        PixelFormat.Rgba, PixelType.UnsignedByte, (void*)IntPtr.Zero);
                        }
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, 0);

                        sceneFbo = (int)gl.GenFramebuffer();
                        gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)sceneFbo);
                        gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, (uint)sceneTexture, 0);
                        // A depth *texture* instead of a renderbuffer: post-processing passes
                        // (notably AO) need to sample the scene depth after this pass has run.
                        sceneDepthTexture = (int)gl.GenTexture();
                        gl.BindTexture(TextureTarget.Texture2D, (uint)sceneDepthTexture);
                        unsafe
                        {
                                gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Depth24Stencil8, (uint)width, (uint)height, 0,
                                        PixelFormat.DepthStencil, PixelType.UnsignedInt248, (void*)IntPtr.Zero);
                        }
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
                        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode, (int)TextureCompareMode.None);
                        gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment,
                                TextureTarget.Texture2D, (uint)sceneDepthTexture, 0);

                        // GL_FRAMEBUFFER_COMPLETE (0x8CD5).
                        if ((int)gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != 0x8CD5)
                        {
                                throw new Exception("Low-resolution scene framebuffer is incomplete: " + gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
                        }

                        if (msaaSamples > 1)
                        {
                                msaaFbo = (int)gl.GenFramebuffer();
                                gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)msaaFbo);
                                msaaColorRbo = (int)gl.GenRenderbuffer();
                                gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, (uint)msaaColorRbo);
                                gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, (uint)msaaSamples, InternalFormat.Rgba8, (uint)width, (uint)height);
                                gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, (uint)msaaColorRbo);
                                msaaDepthRbo = (int)gl.GenRenderbuffer();
                                gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, (uint)msaaDepthRbo);
                                gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, (uint)msaaSamples, InternalFormat.Depth24Stencil8, (uint)width, (uint)height);
                                gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, (uint)msaaDepthRbo);

                                if ((int)gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != 0x8CD5)
                                {
                                        // Some drivers refuse multisampled depth/stencil renderbuffers.
                                        // Lose MSAA for this upscaler rather than losing upscaling.
                                        DeleteMsaaTargets();
                                        msaaSamples = 0;
                                        gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)sceneFbo);
                                        renderer.currentHost?.AddMessage(MessageType.Warning, false,
                                                "Multisampled upscaler target unavailable; using the non-MSAA path.");
                                }
                        }

                        gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
                }

                /// <summary>Deletes only the multisampled scene targets</summary>
                private void DeleteMsaaTargets()
                {
                        if (msaaFbo != 0)
                        {
                                gl?.DeleteFramebuffer((uint)msaaFbo);
                                msaaFbo = 0;
                        }
                        if (msaaColorRbo != 0)
                        {
                                gl?.DeleteRenderbuffer((uint)msaaColorRbo);
                                msaaColorRbo = 0;
                        }
                        if (msaaDepthRbo != 0)
                        {
                                gl?.DeleteRenderbuffer((uint)msaaDepthRbo);
                                msaaDepthRbo = 0;
                        }
                }

                /// <summary>Deletes all GL objects owned by this upscaler</summary>
                private void DisposeGlObjects()
                {
                        if (programHandle != 0)
                        {
                                gl?.DeleteProgram((uint)programHandle);
                                programHandle = 0;
                        }
                        if (sceneFbo != 0)
                        {
                                gl?.DeleteFramebuffer((uint)sceneFbo);
                                sceneFbo = 0;
                        }
                        if (sceneDepthTexture != 0)
                        {
                                gl?.DeleteTexture((uint)sceneDepthTexture);
                                sceneDepthTexture = 0;
                        }
                        DeleteMsaaTargets();
                        if (sceneTexture != 0)
                        {
                                gl?.DeleteTexture((uint)sceneTexture);
                                sceneTexture = 0;
                        }
                        afterTarget?.Dispose();
                        afterTarget = null;
                        uploadedUniforms = default(UniformConfig);
                        havePreviousTarget = false;
                }

                /// <summary>Releases all GL resources</summary>
                public void Dispose()
                {
                        DisposeGlObjects();
                        ScenePhaseActive = false;
                        GC.SuppressFinalize(this);
                }
        }
}


