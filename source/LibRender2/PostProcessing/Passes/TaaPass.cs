using System;
using System.Collections.Generic;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Math;

namespace LibRender2.PostProcessing.Passes
{
	/// <summary>One temporal resolve shared by the whole frame. Exposes its history for a future FSR2 pass.</summary>
	public sealed class TaaPass : PostProcessPass, IDisposable
	{
		private readonly BaseRenderer renderer;
		private readonly int historyUnit;
		private readonly int depthUnit;
		private PostMaterial material;
		private PostMaterial copyMaterial;
		private FullScreenTriangle quad;
		private readonly RenderTarget[] history = new RenderTarget[2];
		private int current;
		private int width;
		private int height;
		private bool hasHistory;
		private Matrix4D prevView = Matrix4D.Identity;
		private Matrix4D prevProj = Matrix4D.Identity;

		/// <summary>How much of the reprojected history is kept each frame.</summary>
		public float Blend { get; set; } = 0.10f;

		public override string Name => "TemporalAA";
		public override string DisplayName => "Temporal AA (shared)";

		public TaaPass(BaseRenderer renderer)
		{
			this.renderer = renderer;
			historyUnit = renderer.Compositor.ReserveTextureUnits(1);
			depthUnit = renderer.Compositor.ReserveTextureUnits(1);
			Enabled = false;
		}

		public int HistoryTexture => history[current] == null ? 0 : history[current].ColorTexture;
		public Matrix4D PreviousViewProjection => prevProj * prevView;

		public bool HasHistory => hasHistory;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("History blend", 0.0f, 0.5f, () => Blend, v => Blend = v)
		};

		private void EnsureTargets(int wantedWidth, int wantedHeight)
		{
			if (history[0] != null && history[1] != null && width == wantedWidth && height == wantedHeight)
			{
				return;
			}
			for (int i = 0; i < history.Length; i++)
			{
				renderer.Compositor.ReleaseTarget(history[i]);
				history[i] = null;
			}
			width = wantedWidth;
			height = wantedHeight;
			history[0] = renderer.Compositor.CreateTarget(1.0f, 1.0f, RenderTargetFormat.Hdr);
			history[1] = renderer.Compositor.CreateTarget(1.0f, 1.0f, RenderTargetFormat.Hdr);
			Reset();
		}

		public void Reset()
		{
			hasHistory = false;
			current = 0;
		}

		private static Matrix4D InvertSafe(Matrix4D value)
		{
			try
			{
				return Matrix4D.Invert(value);
			}
			catch
			{
				return Matrix4D.Identity;
			}
		}

		// A large camera translation invalidates the reprojected history.
		private bool CameraCut(Matrix4D view)
		{
			if (!hasHistory)
			{
				return false;
			}
			return Math.Abs(prevView.Row3.X - view.Row3.X) + Math.Abs(prevView.Row3.Y - view.Row3.Y)
				+ Math.Abs(prevView.Row3.Z - view.Row3.Z) > 2.0;
		}

		/// <summary>Resolves into this pass's own history and returns its texture.</summary>
		private int ResolveToHistory(int sourceTexture, int depthTexture, int wantedWidth, int wantedHeight)
		{
			if (!Enabled || sourceTexture == 0 || depthTexture == 0 || wantedWidth < 1 || wantedHeight < 1)
			{
				return sourceTexture;
			}
			EnsureTargets(wantedWidth, wantedHeight);
			Matrix4D view = renderer.CurrentViewMatrix;
			Matrix4D proj = renderer.CurrentProjectionMatrix;
			if (CameraCut(view))
			{
				Reset();
			}
			int previous = current;
			int write = 1 - current;
			bool validHistory = hasHistory && history[previous] != null;

			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return sourceTexture;
			}
			// GL_FRAMEBUFFER_BINDING (0x8CA6) - Silk's GetPName has no FramebufferBinding
			// member; DrawFramebufferBinding is the same constant.
			gl.GetInteger(Silk.NET.OpenGL.GetPName.DrawFramebufferBinding, out int savedFbo);
			int[] savedViewport = new int[4];
			unsafe
			{
				fixed (int* pin = savedViewport)
				{
					gl.GetInteger(Silk.NET.OpenGL.GetPName.Viewport, pin);
				}
			}
			bool depthTest = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.DepthTest);
			bool cullFace = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.CullFace);
			bool blend = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.Blend);
			bool scissor = gl.IsEnabled(Silk.NET.OpenGL.EnableCap.ScissorTest);
			try
			{
				gl.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				gl.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				gl.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				gl.Disable(Silk.NET.OpenGL.EnableCap.ScissorTest);
				history[write].Bind();
				if (material == null)
				{
					material = new PostMaterial(renderer, "post_temporal");
					quad = new FullScreenTriangle();
				}
				material.Activate(sourceTexture, 0.0f);
				TextureBinder.Bind(historyUnit, validHistory ? history[previous].ColorTexture : 0);
				TextureBinder.Bind(depthUnit, depthTexture);
				material.SetInt("uHistory", historyUnit);
				material.SetInt("uDepth", depthUnit);
				material.SetInt("uHasHistory", validHistory ? 1 : 0);
				material.SetVec2("uResolution", new Silk.NET.Maths.Vector2D<float>(wantedWidth, wantedHeight));
				material.SetVec2("uNearFar", new Silk.NET.Maths.Vector2D<float>(
					(float)Math.Max(0.01, renderer.currentOptions.NearClipScenery),
					(float)Math.Max(renderer.currentOptions.NearClipScenery + 1.0, renderer.currentOptions.ViewingDistance)));
				material.SetFloat("uBlend", Blend);
				material.SetMatrix4("uCurrInvProj", SilkMathConversions.ToSilk(InvertSafe(proj)));
				material.SetMatrix4("uPrevViewProj", SilkMathConversions.ToSilk(prevProj * prevView * InvertSafe(view)));
				quad.Draw();
			}
			finally
			{
				gl.BindFramebuffer(Silk.NET.OpenGL.FramebufferTarget.Framebuffer, (uint)savedFbo);
				gl.Viewport(savedViewport[0], savedViewport[1], (uint)savedViewport[2], (uint)savedViewport[3]);
				if (depthTest) gl.Enable(Silk.NET.OpenGL.EnableCap.DepthTest); else gl.Disable(Silk.NET.OpenGL.EnableCap.DepthTest);
				if (cullFace) gl.Enable(Silk.NET.OpenGL.EnableCap.CullFace); else gl.Disable(Silk.NET.OpenGL.EnableCap.CullFace);
				if (blend) gl.Enable(Silk.NET.OpenGL.EnableCap.Blend); else gl.Disable(Silk.NET.OpenGL.EnableCap.Blend);
				if (scissor) gl.Enable(Silk.NET.OpenGL.EnableCap.ScissorTest); else gl.Disable(Silk.NET.OpenGL.EnableCap.ScissorTest);
				TextureBinder.ResetActiveUnit();
			}
			current = write;
			hasHistory = true;
			prevView = view;
			prevProj = proj;
			return history[current].ColorTexture;
		}

		public int ResolveUpscaled(int sourceTexture, int depthTexture, int width, int height)
		{
			return ResolveToHistory(sourceTexture, depthTexture, width, height);
		}

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			int resolved = ResolveToHistory(source.ColorTexture,
				renderer.Compositor.SceneDepthTexture, source.Width, source.Height);
			if (copyMaterial == null)
			{
				copyMaterial = new PostMaterial(renderer, "post_copy");
			}
			copyMaterial.Activate(resolved, 0.0f);
			quad.Draw();
		}

		public override void Resize(int width, int height)
		{
			Reset();
		}

		public override void Dispose()
		{
			material?.Dispose();
			copyMaterial?.Dispose();
			quad?.Dispose();
			material = null;
			copyMaterial = null;
			quad = null;
			for (int i = 0; i < history.Length; i++)
			{
				renderer.Compositor.ReleaseTarget(history[i]);
				history[i] = null;
			}
		}
	}
}
