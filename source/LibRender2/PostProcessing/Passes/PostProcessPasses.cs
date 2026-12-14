using System;
using System.Collections.Generic;
using LibRender2.SilkNet;
using OpenBveApi.Graphics;

namespace LibRender2.PostProcessing.Passes
{
	/// <summary>
	/// Maps the internal HDR (16-bit float) scene to displayable SDR values. This is NOT HDR
	/// output: the destination of this pass is always a regular 8-bit target / the window.
	/// </summary>
	public sealed class ToneMapPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float exposure = 1.0f;

		private int lutTexture;
		private ToneMappingOperator cachedOperator = (ToneMappingOperator)(-1);
		private ToneMappingLook cachedLook = (ToneMappingLook)(-1);
		private bool lutValid;

		public override string Name => "ToneMap";

		public float Exposure
		{
			get { return exposure; }
			set { exposure = Math.Max(0.01f, value); }
		}

		/// <summary>
		/// Re-uploads the display cube when the operator or look changes. The cubes are
		/// 33^3 RGB16, about 210 KB each, so this is cheap enough to do on selection
		/// rather than keeping one texture per combination resident.
		/// </summary>
		private void EnsureLut(BaseRenderer renderer)
		{
			ToneMappingOperator op = renderer.currentOptions.ToneMapOperator;
			ToneMappingLook look = ToneMapping.SanitizeLook(op, renderer.currentOptions.ToneMapLook);
			if (op == cachedOperator && look == cachedLook)
			{
				return;
			}
			cachedOperator = op;
			cachedLook = look;
			lutValid = false;

			if (!ToneMapping.UsesBakedLut(op))
			{
				return;
			}

			string folder = renderer.fileSystem == null ? null : renderer.fileSystem.GetDataFolder("Environments");
			if (!ToneMapLuts.EnsureLoaded(folder, message => renderer.fileSystem?.AppendToLogFile(message)))
			{
				return;
			}

			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl != null && lutTexture == 0)
			{
				lutTexture = (int)gl.GenTexture();
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture3D, (uint)lutTexture);
				ToneMapLuts.Allocate();
			}
			else
			{
				gl?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture3D, (uint)lutTexture);
			}
			lutValid = ToneMapLuts.UploadSelection(op, look);
			TextureBinder.ResetActiveUnit();
		}

		private void BindLut(int unit)
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			if (TextureBinder.DirectStateAccess)
			{
				gl.BindTextureUnit((uint)unit, (uint)lutTexture);
			}
			else
			{
				gl.ActiveTexture((Silk.NET.OpenGL.TextureUnit)((int)Silk.NET.OpenGL.TextureUnit.Texture0 + unit));
				gl.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture3D, (uint)lutTexture);
				TextureBinder.ResetActiveUnit();
			}
		}

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_tonemap");
				quad = new FullScreenTriangle();
			}
			EnsureLut(renderer);
			material.Activate(source.ColorTexture, 0.0f, exposure);
			material.SetInt("uToneMapOperator", (int)renderer.currentOptions.ToneMapOperator);
			material.SetInt("uToneMapUseLut", lutValid ? 1 : 0);
			material.SetInt("uToneMapLut", 1);
			if (lutValid)
			{
				BindLut(1);
			}
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
			if (lutTexture != 0)
			{
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl != null)
				{
					gl.DeleteTexture((uint)lutTexture);
				}
				lutTexture = 0;
			}
		}
	}

	/// <summary>Identity pass. Also used by the compositor for the final blit to the screen.</summary>
	public sealed class CopyPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		/// <summary>Encodes the final SDR image to display space. Only the final blit sets this.</summary>
		internal bool EncodeGamma;

		public override string Name => "Copy";

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_copy");
				quad = new FullScreenTriangle();
			}
			material.SetFloat("uEncodeGamma", EncodeGamma ? 1.0f : 0.0f);
			material.Activate(source.ColorTexture, 0.0f);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>
	/// Ready-made pass for any single full-screen shader. A new effect needs only a fragment shader
	/// using the shared post.vert conventions (uniform sampler2D uSource, uniform float uStrength,
	/// in vec2 vUv, out vec4 fragColor) and one registration line in Compositor.Initialize().
	/// Override Execute() for effects that need extra uniforms or multiple draw calls.
	/// </summary>
	public class SimpleShaderPass : PostProcessPass, IDisposable
	{
		private readonly string shaderName;
		private PostMaterial material;
		private FullScreenTriangle quad;

		public override string Name { get; }

		/// <summary>Value sent to the shader's uStrength uniform.</summary>
		public float Strength { get; set; }

		public override bool IsNoOp => Strength <= 0.0f;

		public SimpleShaderPass(string name, string shaderName, float strength = 0.0f, bool enabled = true)
		{
			Name = name;
			this.shaderName = shaderName;
			Strength = strength;
			Enabled = enabled;
		}

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, shaderName);
				quad = new FullScreenTriangle();
			}
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Sample budget. Auto picks the count from CoC; the others fix it outright.</summary>
	public enum DofQuality
	{
		Auto,
		Low,
		Medium,
		High
	}

	/// <summary>
	/// Depth of field with a golden-angle bokeh disk. The expensive gather runs at half
	/// resolution and is composited over the full-resolution source; alpha carries coverage
	/// so in-focus pixels keep their original detail. All parameters are exposed as tunings.
	/// </summary>
	public sealed class DofPass : PostProcessPass
	{
		private PostMaterial material;
		private PostMaterial compositeMaterial;
		private PostMaterial copyMaterial;
		private FullScreenTriangle quad;
		private RenderTarget halfTarget;
		private int halfWidth;
		private int halfHeight;
		private bool halfHdr;
		private float focusDistance = 50.0f;
		private float focusRange = 120.0f;
		private float aperture = 1.0f;
		private float maxBlur = 8.0f;
		private float strength = 1.0f;
		private bool halfResolution = true;
		private DofQuality quality = DofQuality.Auto;

		public override string Name => "DepthOfField";
		public override string DisplayName => "Depth of Field";

		public float FocusDistance
		{
			get { return focusDistance; }
			set { focusDistance = Math.Max(0.1f, value); }
		}
		public float FocusRange
		{
			get { return focusRange; }
			set { focusRange = Math.Max(0.1f, value); }
		}
		public float Aperture
		{
			get { return aperture; }
			set { aperture = Math.Max(0.0f, value); }
		}
		public float MaxBlur
		{
			get { return maxBlur; }
			set { maxBlur = Math.Max(0.0f, value); }
		}
		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}

		/// <summary>Runs the gather at half resolution and composites back. Faster, slightly softer.</summary>
		public bool HalfResolution
		{
			get { return halfResolution; }
			set { halfResolution = value; }
		}

		/// <summary>Fixed tap budget or distance-driven selection (Auto).</summary>
		public DofQuality Quality
		{
			get { return quality; }
			set { quality = value; }
		}

		public DofPass()
		{
			Enabled = false;
		}

		public override bool LowResolutionSuitable => true;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Focus distance", 0.5f, 500.0f, () => FocusDistance, v => FocusDistance = v),
			new PostProcessTuning("Focus range", 1.0f, 500.0f, () => FocusRange, v => FocusRange = v),
			new PostProcessTuning("Aperture", 0.0f, 4.0f, () => Aperture, v => Aperture = v),
			new PostProcessTuning("Max blur (px)", 0.0f, 16.0f, () => MaxBlur, v => MaxBlur = v),
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Strength, v => Strength = v),
			new PostProcessTuning("Quality", new[] { "Auto", "Low (12 taps)", "Medium (24 taps)", "High (48 taps)" },
				() => (int)Quality, v => Quality = (DofQuality)(int)v),
			new PostProcessTuning("Half resolution", () => HalfResolution, v => HalfResolution = v)
		};

		private void EnsureHalfTarget(RenderTarget source)
		{
			int w = Math.Max(1, source.Width / 2);
			int h = Math.Max(1, source.Height / 2);
			if (halfTarget == null || halfWidth != w || halfHeight != h || halfHdr != source.Hdr)
			{
				halfTarget?.Dispose();
				halfTarget = new RenderTarget(w, h, false, source.Hdr);
				halfWidth = w;
				halfHeight = h;
				halfHdr = source.Hdr;
			}
		}

		/// <summary>
		/// Copies the full-resolution scene into a pooled mipmapped target and builds its chain
		/// through the compositor (single-pass compute on GL 4.3, glGenerateMipmap on 4.1).
		/// The compositor already bound this pass's destination, so it is saved and restored.
		/// </summary>
		private RenderTarget PrepareMipSource(BaseRenderer renderer, RenderTarget source)
		{
			Compositor compositor = renderer.Compositor;
			if (compositor == null || copyMaterial == null)
			{
				return null;
			}
			RenderTarget target = compositor.AcquireTarget(new PostTargetDesc("DOF mip source",
				RenderTargetFormat.Sdr, PostTargetScale.Full, mipmaps: true));
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return null;
			}
			int destinationFbo;
			// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding member.
			gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out destinationFbo);
			int[] viewport = new int[4];
			unsafe
			{
				fixed (int* pin = viewport)
				{
					gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
				}
			}
			target.Bind();
			copyMaterial.Activate(source.ColorTexture, 0.0f);
			quad.Draw();
			gl.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, (uint)destinationFbo);
			gl.Viewport(viewport[0], viewport[1], (uint)viewport[2], (uint)viewport[3]);
			compositor.GenerateMipmaps(target);
			return target;
		}

		private void SetUniforms(PostMaterial mat, BaseRenderer renderer, RenderTarget source, int mipTexture)
		{
			mat.SetInt("uDepth", 1);
			mat.SetInt("uSourceMip", 2);
			mat.SetInt("uQuality", (int)Quality);
			TextureBinder.Bind(2, mipTexture);
			mat.SetFloat("uFocus", FocusDistance);
			mat.SetFloat("uFocusRange", FocusRange);
			mat.SetFloat("uAperture", Aperture);
			mat.SetFloat("uMaxBlur", MaxBlur);
			mat.SetFloat("uNear", renderer.SceneNear);
			mat.SetFloat("uFar", renderer.SceneFar);
			mat.SetFloat("uTexelX", 1.0f / Math.Max(1, source.Width));
			mat.SetFloat("uTexelY", 1.0f / Math.Max(1, source.Height));
		}

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_dof");
				compositeMaterial = new PostMaterial(renderer, "post_dof_composite");
				copyMaterial = new PostMaterial(renderer, "post_copy");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			int depthTexture = renderer.Compositor == null ? 0 : renderer.Compositor.SceneDepthTexture;
			if (depthTexture == 0)
			{
				return;
			}
			RenderTarget mipSource = PrepareMipSource(renderer, source);
			int mipTexture = mipSource == null ? source.ColorTexture : mipSource.ColorTexture;

			if (!HalfResolution)
			{
				// Full resolution: one draw, shader mixes sharp and blurred itself.
				material.Activate(source.ColorTexture, Strength);
				TextureBinder.Bind(1, depthTexture);
				material.SetFloat("uOutputCoc", 0.0f);
				SetUniforms(material, renderer, source, mipTexture);
				quad.Draw();
				return;
			}

			EnsureHalfTarget(source);

			// The compositor already bound this pass's destination. Remember it, and its
			// viewport, so the composite writes back to exactly the same place.
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			int destinationFbo = 0;
			int[] viewport = new int[4];
			if (gl != null)
			{
				// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding member.
				gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out destinationFbo);
				unsafe
				{
					fixed (int* pin = viewport)
					{
						gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
					}
				}
			}

			// 1) Half-resolution bokeh gather. Texel size stays full-resolution so CoC
			//    radii are still measured in screen pixels; alpha carries coverage.
			halfTarget.Bind();
			material.Activate(source.ColorTexture, Strength);
			TextureBinder.Bind(1, depthTexture);

			material.SetFloat("uOutputCoc", 1.0f);
			SetUniforms(material, renderer, source, mipTexture);
			quad.Draw();

			// 2) Upsample + composite at the destination's full resolution.
			gl?.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, (uint)destinationFbo);
			gl?.Viewport(viewport[0], viewport[1], (uint)viewport[2], (uint)viewport[3]);
			compositeMaterial.Activate(source.ColorTexture, Strength);
			TextureBinder.Bind(1, halfTarget.ColorTexture);
			compositeMaterial.SetInt("uBlur", 1);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			compositeMaterial?.Dispose();
			compositeMaterial = null;
			copyMaterial?.Dispose();
			copyMaterial = null;
			halfTarget?.Dispose();
			halfTarget = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>
	/// Single-pass FXAA. The compositor draws the scene into a plain texture, so window MSAA
	/// no longer smooths post-processed frames; this restores edge anti-aliasing without any
	/// extra render targets or depth input. Off by default, like the other optional effects.
	/// </summary>
	public sealed class FxaaPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 0.75f;
		private float edgeThreshold = 0.1f;
		private float edgeThresholdMin = 0.02f;

		public override string Name => "FXAA";
		public override string DisplayName => "FXAA (Anti-Aliasing)";

		/// <summary>How much of the filtered edge result replaces the original pixel.</summary>
		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}

		/// <summary>Relative luminance range that marks a pixel as an edge.</summary>
		public float EdgeThreshold
		{
			get { return edgeThreshold; }
			set { edgeThreshold = Math.Min(0.5f, Math.Max(0.01f, value)); }
		}

		/// <summary>Absolute luminance floor, so flat textures are not treated as edges.</summary>
		public float EdgeThresholdMin
		{
			get { return edgeThresholdMin; }
			set { edgeThresholdMin = Math.Min(0.2f, Math.Max(0.005f, value)); }
		}

		public FxaaPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => Strength <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Strength, v => Strength = v),
			new PostProcessTuning("Edge threshold", 0.01f, 0.5f, () => EdgeThreshold, v => EdgeThreshold = v),
			new PostProcessTuning("Noise threshold", 0.005f, 0.2f, () => EdgeThresholdMin, v => EdgeThresholdMin = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_fxaa");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetVec2("uTexel", new Silk.NET.Maths.Vector2D<float>(1.0f / Math.Max(1, source.Width), 1.0f / Math.Max(1, source.Height)));
			material.SetFloat("uEdgeThreshold", EdgeThreshold);
			material.SetFloat("uEdgeThresholdMin", EdgeThresholdMin);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Brightness / contrast / saturation in a single texture fetch.</summary>
	public sealed class ColorGradePass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 1.0f;
		private float brightness;
		private float contrast = 1.0f;
		private float saturation = 1.0f;

		public override string Name => "ColorGrade";
		public override string DisplayName => "Color Grading";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Brightness
		{
			get { return brightness; }
			set { brightness = Math.Min(0.25f, Math.Max(-0.25f, value)); }
		}
		public float Contrast
		{
			get { return contrast; }
			set { contrast = Math.Min(2.0f, Math.Max(0.0f, value)); }
		}
		public float Saturation
		{
			get { return saturation; }
			set { saturation = Math.Min(2.0f, Math.Max(0.0f, value)); }
		}

		public ColorGradePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => Strength <= 0.0f
			|| (Brightness == 0.0f && Contrast == 1.0f && Saturation == 1.0f);

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Strength, v => Strength = v),
			new PostProcessTuning("Brightness", -0.25f, 0.25f, () => Brightness, v => Brightness = v),
			new PostProcessTuning("Contrast", 0.0f, 2.0f, () => Contrast, v => Contrast = v),
			new PostProcessTuning("Saturation", 0.0f, 2.0f, () => Saturation, v => Saturation = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_grade");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetFloat("uBrightness", Brightness);
			material.SetFloat("uContrast", Contrast);
			material.SetFloat("uSaturation", Saturation);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Cheap four-neighbour unsharp mask with a halo-suppressing threshold.</summary>
	public sealed class SharpenPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 0.6f;
		private float threshold = 0.02f;

		public override string Name => "Sharpen";
		public override string DisplayName => "Sharpen";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(2.0f, Math.Max(0.0f, value)); }
		}
		public float Threshold
		{
			get { return threshold; }
			set { threshold = Math.Min(0.2f, Math.Max(0.0f, value)); }
		}

		public SharpenPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => Strength <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 2.0f, () => Strength, v => Strength = v),
			new PostProcessTuning("Threshold", 0.0f, 0.2f, () => Threshold, v => Threshold = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_sharpen");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetVec2("uTexel", new Silk.NET.Maths.Vector2D<float>(1.0f / Math.Max(1, source.Width), 1.0f / Math.Max(1, source.Height)));
			material.SetFloat("uThreshold", Threshold);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Animated film grain from a per-pixel hash; no history buffer needed.</summary>
	public sealed class FilmGrainPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 0.03f;
		private float scale = 1.5f;

		public override string Name => "FilmGrain";
		public override string DisplayName => "Film Grain";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(0.15f, Math.Max(0.0f, value)); }
		}
		public float GrainSize
		{
			get { return scale; }
			set { scale = Math.Min(4.0f, Math.Max(1.0f, value)); }
		}

		public FilmGrainPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => Strength <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 0.15f, () => Strength, v => Strength = v),
			new PostProcessTuning("Grain size", 1.0f, 4.0f, () => GrainSize, v => GrainSize = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_grain");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetFloat("uFrame", renderer.Compositor == null ? 0 : renderer.Compositor.FrameNumber);
			material.SetFloat("uScale", GrainSize);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Radial red/blue separation that grows toward the frame edges.</summary>
	public sealed class ChromaticAberrationPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 0.004f;
		private float radius = 0.2f;

		public override string Name => "ChromaticAberration";
		public override string DisplayName => "Chromatic Aberration";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(0.02f, Math.Max(0.0f, value)); }
		}
		public float InnerRadius
		{
			get { return radius; }
			set { radius = Math.Min(0.5f, Math.Max(0.0f, value)); }
		}

		public ChromaticAberrationPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => Strength <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 0.02f, () => Strength, v => Strength = v),
			new PostProcessTuning("Inner radius", 0.0f, 0.5f, () => InnerRadius, v => InnerRadius = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_chroma");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetFloat("uRadius", InnerRadius);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Barrel / pincushion lens distortion with optional zoom to hide the border.</summary>
	public sealed class LensDistortionPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = -0.12f;
		private float scale = 1.0f;

		public override string Name => "LensDistortion";
		public override string DisplayName => "Lens Distortion";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(0.5f, Math.Max(-0.5f, value)); }
		}
		public float Scale
		{
			get { return scale; }
			set { scale = Math.Min(1.5f, Math.Max(0.5f, value)); }
		}

		public LensDistortionPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => Math.Abs(Strength) < 0.0001f && Math.Abs(Scale - 1.0f) < 0.0001f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Distortion", -0.5f, 0.5f, () => Strength, v => Strength = v),
			new PostProcessTuning("Zoom", 0.5f, 1.5f, () => Scale, v => Scale = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_lens");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetFloat("uScale", Scale);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Fixed-cost kernel bloom: bright pixels gathered on two rings, no extra targets.</summary>
	public sealed class BloomPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 0.8f;
		private float threshold = 0.7f;
		private float radius = 6.0f;

		public override string Name => "Bloom";
		public override string DisplayName => "Bloom";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(2.0f, Math.Max(0.0f, value)); }
		}
		public float Threshold
		{
			get { return threshold; }
			set { threshold = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Radius
		{
			get { return radius; }
			set { radius = Math.Min(16.0f, Math.Max(1.0f, value)); }
		}

		public BloomPass()
		{
			Enabled = false;
		}

		public override bool LowResolutionSuitable => true;
		public override bool IsNoOp => Strength <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 2.0f, () => Strength, v => Strength = v),
			new PostProcessTuning("Threshold", 0.0f, 1.0f, () => Threshold, v => Threshold = v),
			new PostProcessTuning("Radius (px)", 1.0f, 16.0f, () => Radius, v => Radius = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_bloom");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetVec2("uTexel", new Silk.NET.Maths.Vector2D<float>(1.0f / Math.Max(1, source.Width), 1.0f / Math.Max(1, source.Height)));
			material.SetFloat("uThreshold", Threshold);
			material.SetFloat("uRadius", Radius);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>CRT scanline shading in one fetch plus a sine.</summary>
	public sealed class ScanlinePass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 0.15f;
		private float lines = 600.0f;

		public override string Name => "Scanline";
		public override string DisplayName => "CRT Scanlines";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Lines
		{
			get { return lines; }
			set { lines = Math.Min(2000.0f, Math.Max(100.0f, value)); }
		}

		public ScanlinePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => Strength <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Strength, v => Strength = v),
			new PostProcessTuning("Lines", 100.0f, 2000.0f, () => Lines, v => Lines = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_scanline");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetFloat("uLines", Lines);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Nine-tap gaussian blur blended over the source in a single pass.</summary>
	public sealed class SoftFocusPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 0.5f;
		private float radius = 2.0f;

		public override string Name => "SoftFocus";
		public override string DisplayName => "Soft Focus";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Radius
		{
			get { return radius; }
			set { radius = Math.Min(8.0f, Math.Max(0.5f, value)); }
		}

		public SoftFocusPass()
		{
			Enabled = false;
		}

		public override bool LowResolutionSuitable => true;
		public override bool IsNoOp => Strength <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Strength, v => Strength = v),
			new PostProcessTuning("Radius (px)", 0.5f, 8.0f, () => Radius, v => Radius = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_softfocus");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetVec2("uTexel", new Silk.NET.Maths.Vector2D<float>(1.0f / Math.Max(1, source.Width), 1.0f / Math.Max(1, source.Height)));
			material.SetFloat("uRadius", Radius);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Block pixelation by snapping the sample UV to a cell centre.</summary>
	public sealed class PixelatePass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float blockSize = 4.0f;

		public override string Name => "Pixelate";
		public override string DisplayName => "Pixelate";

		public float BlockSize
		{
			get { return blockSize; }
			set { blockSize = Math.Min(16.0f, Math.Max(1.0f, value)); }
		}

		public PixelatePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => BlockSize <= 1.01f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Block size", 1.0f, 16.0f, () => BlockSize, v => BlockSize = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_pixelate");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			material.SetVec2("uResolution", new Silk.NET.Maths.Vector2D<float>(source.Width, source.Height));
			material.Activate(source.ColorTexture, BlockSize);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Animated horizontal wave distortion driven by the compositor frame counter.</summary>
	public sealed class WaveDistortionPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;
		private float strength = 0.004f;
		private float frequency = 6.0f;
		private float speed = 1.0f;

		public override string Name => "WaveDistortion";
		public override string DisplayName => "Wave Distortion";

		public float Strength
		{
			get { return strength; }
			set { strength = Math.Min(0.02f, Math.Max(0.0f, value)); }
		}
		public float Frequency
		{
			get { return frequency; }
			set { frequency = Math.Min(20.0f, Math.Max(1.0f, value)); }
		}
		public float Speed
		{
			get { return speed; }
			set { speed = Math.Min(5.0f, Math.Max(0.0f, value)); }
		}

		public WaveDistortionPass()
		{
			Enabled = false;
		}

		public override bool LowResolutionSuitable => true;
		public override bool IsNoOp => Strength <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 0.02f, () => Strength, v => Strength = v),
			new PostProcessTuning("Frequency", 1.0f, 20.0f, () => Frequency, v => Frequency = v),
			new PostProcessTuning("Speed", 0.0f, 5.0f, () => Speed, v => Speed = v)
		};

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, "post_wave");
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			int frame = renderer.Compositor == null ? 0 : renderer.Compositor.FrameNumber;
			material.SetFloat("uFrequency", Frequency);
			material.SetFloat("uSpeed", Speed);
			material.SetFloat("uTime", frame / 60.0f);
			material.Activate(source.ColorTexture, Strength);
			quad.Draw();
		}

		public override void Dispose()
		{
			material?.Dispose();
			material = null;
			quad?.Dispose();
			quad = null;
		}
	}

	/// <summary>Example effect pass, disabled by default. Demonstrates how effects chain.</summary>
	public sealed class VignettePass : SimpleShaderPass
	{
		public VignettePass() : base("Vignette", "post_vignette", 0.45f, false)
		{
		}
	}
}
