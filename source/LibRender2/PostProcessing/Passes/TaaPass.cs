using System;
using System.Collections.Generic;
using LibRender2.Shaders;
using OpenBveApi.Math;
using OpenTK;
using OpenTK.Graphics.OpenGL;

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

		private static Matrix4 ToFloat(Matrix4D value)
		{
			return new Matrix4(
				(float)value.Row0.X, (float)value.Row0.Y, (float)value.Row0.Z, (float)value.Row0.W,
				(float)value.Row1.X, (float)value.Row1.Y, (float)value.Row1.Z, (float)value.Row1.W,
				(float)value.Row2.X, (float)value.Row2.Y, (float)value.Row2.Z, (float)value.Row2.W,
				(float)value.Row3.X, (float)value.Row3.Y, (float)value.Row3.Z, (float)value.Row3.W);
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

			GL.GetInteger(GetPName.FramebufferBinding, out int savedFbo);
			int[] savedViewport = new int[4];
			GL.GetInteger(GetPName.Viewport, savedViewport);
			bool depthTest = GL.IsEnabled(EnableCap.DepthTest);
			bool cullFace = GL.IsEnabled(EnableCap.CullFace);
			bool blend = GL.IsEnabled(EnableCap.Blend);
			bool scissor = GL.IsEnabled(EnableCap.ScissorTest);
			try
			{
				GL.Disable(EnableCap.DepthTest);
				GL.Disable(EnableCap.CullFace);
				GL.Disable(EnableCap.Blend);
				GL.Disable(EnableCap.ScissorTest);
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
				material.SetVec2("uResolution", new OpenTK.Vector2(wantedWidth, wantedHeight));
				material.SetVec2("uNearFar", new OpenTK.Vector2(
					(float)Math.Max(0.01, renderer.currentOptions.NearClipScenery),
					(float)Math.Max(renderer.currentOptions.NearClipScenery + 1.0, renderer.currentOptions.ViewingDistance)));
				material.SetFloat("uBlend", Blend);
				Matrix4 invProj = ToFloat(InvertSafe(proj));
				Matrix4 prevViewProj = ToFloat(prevProj * prevView * InvertSafe(view));
				material.SetMatrix4("uCurrInvProj", ref invProj);
				material.SetMatrix4("uPrevViewProj", ref prevViewProj);
				quad.Draw();
			}
			finally
			{
				GL.BindFramebuffer(FramebufferTarget.Framebuffer, savedFbo);
				GL.Viewport(savedViewport[0], savedViewport[1], savedViewport[2], savedViewport[3]);
				if (depthTest) GL.Enable(EnableCap.DepthTest); else GL.Disable(EnableCap.DepthTest);
				if (cullFace) GL.Enable(EnableCap.CullFace); else GL.Disable(EnableCap.CullFace);
				if (blend) GL.Enable(EnableCap.Blend); else GL.Disable(EnableCap.Blend);
				if (scissor) GL.Enable(EnableCap.ScissorTest); else GL.Disable(EnableCap.ScissorTest);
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
