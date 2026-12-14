using System;
using System.Collections.Generic;


namespace LibRender2.PostProcessing.Passes
{
	/// <summary>White balance: temperature (blue/amber) and tint (green/magenta).</summary>
	internal sealed class WhiteBalancePass : UniformPass
	{
		private float temperature;
		private float tint;

		public override string Name => "WhiteBalance";
		public override string DisplayName => "White Balance";
		protected override string ShaderName => "post_whitebalance";

		public float Temperature
		{
			get { return temperature; }
			set { temperature = Math.Min(1.0f, Math.Max(-1.0f, value)); }
		}
		public float Tint
		{
			get { return tint; }
			set { tint = Math.Min(1.0f, Math.Max(-1.0f, value)); }
		}

		public WhiteBalancePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => temperature == 0.0f && tint == 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Temperature", -1.0f, 1.0f, () => Temperature, v => Temperature = v),
			new PostProcessTuning("Tint", -1.0f, 1.0f, () => Tint, v => Tint = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uTemperature", Temperature);
			material.SetFloat("uTint", Tint);
		}
	}

	/// <summary>Classic black point / white point / gamma levels.</summary>
	internal sealed class LevelsPass : UniformPass
	{
		private float black;
		private float white = 1.0f;
		private float gamma = 1.0f;

		public override string Name => "Levels";
		public override string DisplayName => "Levels";
		protected override string ShaderName => "post_levels";

		public float Black
		{
			get { return black; }
			set { black = Math.Min(0.5f, Math.Max(0.0f, value)); }
		}
		public float White
		{
			get { return white; }
			set { white = Math.Min(1.5f, Math.Max(0.5f, value)); }
		}
		public float Gamma
		{
			get { return gamma; }
			set { gamma = Math.Min(3.0f, Math.Max(0.2f, value)); }
		}

		public LevelsPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => black == 0.0f && white == 1.0f && gamma == 1.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Black point", 0.0f, 0.5f, () => Black, v => Black = v),
			new PostProcessTuning("White point", 0.5f, 1.5f, () => White, v => White = v),
			new PostProcessTuning("Gamma", 0.2f, 3.0f, () => Gamma, v => Gamma = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uBlack", Black);
			material.SetFloat("uWhite", White);
			material.SetFloat("uGamma", Gamma);
		}
	}

	/// <summary>Targeted highlight and shadow recovery.</summary>
	internal sealed class HighlightsShadowsPass : UniformPass
	{
		private float highlights;
		private float shadows;

		public override string Name => "HighlightsShadows";
		public override string DisplayName => "Highlights & Shadows";
		protected override string ShaderName => "post_highlights";

		public float Highlights
		{
			get { return highlights; }
			set { highlights = Math.Min(1.0f, Math.Max(-1.0f, value)); }
		}
		public float Shadows
		{
			get { return shadows; }
			set { shadows = Math.Min(1.0f, Math.Max(-1.0f, value)); }
		}

		public HighlightsShadowsPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => highlights == 0.0f && shadows == 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Highlights", -1.0f, 1.0f, () => Highlights, v => Highlights = v),
			new PostProcessTuning("Shadows", -1.0f, 1.0f, () => Shadows, v => Shadows = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uHighlights", Highlights);
			material.SetFloat("uShadows", Shadows);
		}
	}

	/// <summary>ReShade-style vibrance: boost unsaturated colours without blowing skin tones.</summary>
	internal sealed class VibrancePass : UniformPass
	{
		private float amount = 0.4f;

		public override string Name => "Vibrance";
		public override string DisplayName => "Vibrance";
		protected override string ShaderName => "post_vibrance";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(-1.0f, value)); }
		}

		public VibrancePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount == 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Amount", -1.0f, 1.0f, () => Amount, v => Amount = v)
		};
	}

	/// <summary>Teal shadows / warm highlights cinematic split toning.</summary>
	internal sealed class SplitTonePass : UniformPass
	{
		private float amount = 0.3f;

		public override string Name => "SplitTone";
		public override string DisplayName => "Split Toning";
		protected override string ShaderName => "post_splittone";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}

		public SplitTonePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount == 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Amount", 0.0f, 1.0f, () => Amount, v => Amount = v)
		};
	}

	/// <summary>Hue rotation about the grey axis.</summary>
	internal sealed class HueShiftPass : UniformPass
	{
		private float angle;

		public override string Name => "HueShift";
		public override string DisplayName => "Hue Shift";
		protected override string ShaderName => "post_hue";

		public float Angle
		{
			get { return angle; }
			set { angle = Math.Min(180.0f, Math.Max(-180.0f, value)); }
		}

		public HueShiftPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => angle == 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Angle (deg)", -180.0f, 180.0f, () => Angle, v => Angle = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uAngle", Angle * (float)Math.PI / 180.0f);
		}
	}

	/// <summary>Black and white with adjustable panchromatic channel weights.</summary>
	internal sealed class MonochromePass : UniformPass
	{
		private float amount = 1.0f;
		private float red = 0.2126f;
		private float green = 0.7152f;
		private float blue = 0.0722f;

		public override string Name => "Monochrome";
		public override string DisplayName => "Monochrome";
		protected override string ShaderName => "post_monochrome";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Red
		{
			get { return red; }
			set { red = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Green
		{
			get { return green; }
			set { green = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Blue
		{
			get { return blue; }
			set { blue = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}

		public MonochromePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount == 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Amount, v => Amount = v),
			new PostProcessTuning("Red weight", 0.0f, 1.0f, () => Red, v => Red = v),
			new PostProcessTuning("Green weight", 0.0f, 1.0f, () => Green, v => Green = v),
			new PostProcessTuning("Blue weight", 0.0f, 1.0f, () => Blue, v => Blue = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetVec3("uWeights", new Silk.NET.Maths.Vector3D<float>(red, green, blue));
		}
	}

	/// <summary>Warm sepia film look.</summary>
	internal sealed class SepiaPass : UniformPass
	{
		private float amount = 0.5f;

		public override string Name => "Sepia";
		public override string DisplayName => "Sepia";
		protected override string ShaderName => "post_sepia";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}

		public SepiaPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount == 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Amount", 0.0f, 1.0f, () => Amount, v => Amount = v)
		};
	}

	/// <summary>Cinematic letterbox bars.</summary>
	internal sealed class LetterboxPass : UniformPass
	{
		private float height = 1.0f;

		public override string Name => "Letterbox";
		public override string DisplayName => "Letterbox";
		protected override string ShaderName => "post_letterbox";

		public float Height
		{
			get { return height; }
			set { height = Math.Min(1.0f, Math.Max(0.4f, value)); }
		}

		public LetterboxPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => height >= 1.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Visible height", 0.4f, 1.0f, () => Height, v => Height = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uHeight", Height);
		}
	}

	/// <summary>Zoom blur / cheap light-ray streaks toward an adjustable centre.</summary>
	internal sealed class RadialBlurPass : UniformPass
	{
		private float amount = 0.02f;
		private float centreX = 0.5f;
		private float centreY = 0.5f;

		public override string Name => "RadialBlur";
		public override string DisplayName => "Radial Blur / God Rays";
		protected override string ShaderName => "post_radial";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(0.1f, Math.Max(0.0f, value)); }
		}
		public float CentreX
		{
			get { return centreX; }
			set { centreX = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float CentreY
		{
			get { return centreY; }
			set { centreY = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}

		public RadialBlurPass()
		{
			Enabled = false;
		}

		public override bool LowResolutionSuitable => true;
		public override bool IsNoOp => amount <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 0.1f, () => Amount, v => Amount = v),
			new PostProcessTuning("Centre X", 0.0f, 1.0f, () => CentreX, v => CentreX = v),
			new PostProcessTuning("Centre Y", 0.0f, 1.0f, () => CentreY, v => CentreY = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetVec2("uCentre", new Silk.NET.Maths.Vector2D<float>(centreX, centreY));
		}
	}

	/// <summary>Posterize each channel to a small number of steps.</summary>
	internal sealed class PosterizePass : UniformPass
	{
		private float levels = 6.0f;

		public override string Name => "Posterize";
		public override string DisplayName => "Posterize";
		protected override string ShaderName => "post_posterize";

		public float Levels
		{
			get { return levels; }
			set { levels = Math.Min(16.0f, Math.Max(2.0f, value)); }
		}

		public PosterizePass()
		{
			Enabled = false;
		}

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Levels", 2.0f, 16.0f, () => Levels, v => Levels = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uLevels", Levels);
		}
	}

	/// <summary>Halftone dot pattern driven by local luminance.</summary>
	internal sealed class HalftonePass : UniformPass
	{
		private float amount = 0.5f;
		private float scale = 6.0f;

		public override string Name => "Halftone";
		public override string DisplayName => "Halftone";
		protected override string ShaderName => "post_halftone";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Scale
		{
			get { return scale; }
			set { scale = Math.Min(16.0f, Math.Max(2.0f, value)); }
		}

		public HalftonePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Amount, v => Amount = v),
			new PostProcessTuning("Dot size", 2.0f, 16.0f, () => Scale, v => Scale = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uScale", Scale);
			material.SetVec2("uResolution", new Silk.NET.Maths.Vector2D<float>(source.Width, source.Height));
		}
	}

	/// <summary>Laplacian edge outline overlay.</summary>
	internal sealed class EdgeOutlinePass : UniformPass
	{
		private float amount = 0.5f;
		private float threshold = 0.1f;

		public override string Name => "EdgeOutline";
		public override string DisplayName => "Edge Outline";
		protected override string ShaderName => "post_edge";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Threshold
		{
			get { return threshold; }
			set { threshold = Math.Min(0.5f, Math.Max(0.0f, value)); }
		}

		public EdgeOutlinePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Amount, v => Amount = v),
			new PostProcessTuning("Threshold", 0.0f, 0.5f, () => Threshold, v => Threshold = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uThreshold", Threshold);
			material.SetVec2("uTexel", new Silk.NET.Maths.Vector2D<float>(1.0f / Math.Max(1, source.Width), 1.0f / Math.Max(1, source.Height)));
		}
	}

	/// <summary>Radial mirror kaleidoscope.</summary>
	internal sealed class KaleidoscopePass : UniformPass
	{
		private float amount = 1.0f;
		private float segments = 6.0f;

		public override string Name => "Kaleidoscope";
		public override string DisplayName => "Kaleidoscope";
		protected override string ShaderName => "post_kaleido";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}
		public float Segments
		{
			get { return segments; }
			set { segments = Math.Min(16.0f, Math.Max(2.0f, value)); }
		}

		public KaleidoscopePass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Strength", 0.0f, 1.0f, () => Amount, v => Amount = v),
			new PostProcessTuning("Segments", 2.0f, 16.0f, () => Segments, v => Segments = v)
		};

		protected override void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
			material.SetFloat("uSegments", Segments);
		}
	}

	/// <summary>Cineon DPX film look, inspired by the ReShade DPX shader.</summary>
	internal sealed class DpxPass : UniformPass
	{
		private float amount = 0.5f;

		public override string Name => "DPX";
		public override string DisplayName => "DPX Film Look";
		protected override string ShaderName => "post_dpx";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}

		public DpxPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Amount", 0.0f, 1.0f, () => Amount, v => Amount = v)
		};
	}

	/// <summary>Three-strip Technicolor film look.</summary>
	internal sealed class TechnicolorPass : UniformPass
	{
		private float amount = 0.5f;

		public override string Name => "Technicolor";
		public override string DisplayName => "Technicolor";
		protected override string ShaderName => "post_technicolor";
		protected override float Strength => amount;

		public float Amount
		{
			get { return amount; }
			set { amount = Math.Min(1.0f, Math.Max(0.0f, value)); }
		}

		public TechnicolorPass()
		{
			Enabled = false;
		}

		public override bool IsNoOp => amount <= 0.0f;

		protected override IList<PostProcessTuning> CreateTunings() => new[]
		{
			new PostProcessTuning("Amount", 0.0f, 1.0f, () => Amount, v => Amount = v)
		};
	}
}

