using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using LibRender2.Shaders;
using LibRender2.SilkNet;
using Silk.NET.Maths;

namespace LibRender2.PostProcessing
{
	/// <summary>
	/// Base class for one full-screen post-processing step. Passes read the compositor's current
	/// source texture and write to the framebuffer the compositor has bound for them. Adding a new
	/// effect means adding one of these - the compositor and the render hooks do not change.
	/// </summary>
	public abstract class PostProcessPass : IDisposable
	{
		public abstract string Name { get; }

		/// <summary>Friendly label shown in options UI. Override for a nicer name than the shader id.</summary>
		public virtual string DisplayName => Name;

		public bool Enabled { get; set; } = true;

		/// <summary>
		/// True when every tuning sits at its neutral value and the draw would not change the
		/// image. The compositor skips these passes entirely, so enabling many effects at their
		/// defaults costs nothing.
		/// </summary>
		public virtual bool IsNoOp => false;

		/// <summary>
		/// True for low-frequency / blur-like effects that can run at render resolution before
		/// upscaling without visible loss. High-frequency detail (AA, sharpen, grain, channel
		/// separation, scanlines) should stay false so it runs at full resolution after upscaling.
		/// </summary>
		public virtual bool LowResolutionSuitable => false;

		public abstract void Execute(BaseRenderer renderer, RenderTarget source);
		public virtual void Resize(int width, int height)
		{
		}
		public virtual void Dispose()
		{
		}

		private IList<PostProcessTuning> tunings;

		/// <summary>
		/// User-tuneable parameters exposed by this pass in the options UI. The instances are
		/// created once and reused: passes build fresh tuning objects on every call, and caching
		/// them keeps each <see cref="PostProcessTuning.Default"/> stable so change detection and
		/// reset actually work.
		/// </summary>
		public IList<PostProcessTuning> Tunings => tunings ?? (tunings = CreateTunings() ?? new PostProcessTuning[0]);

		/// <summary>Creates this pass's tuning objects; called once by <see cref="Tunings"/>.</summary>
		protected virtual IList<PostProcessTuning> CreateTunings()
		{
			return null;
		}

		/// <summary>True when at least one tuning differs from its creation-time default.</summary>
		public bool IsModified
		{
			get
			{
				IList<PostProcessTuning> tunings = Tunings;
				if (tunings == null) return false;
				for (int i = 0; i < tunings.Count; i++)
				{
					PostProcessTuning tuning = tunings[i];
					if (System.Math.Abs(tuning.Get() - tuning.Default) > 0.0001f) return true;
				}
				return false;
			}
		}

		/// <summary>Restores every exposed tuning to the value it had when the pass was created.</summary>
		public void ResetToDefaults()
		{
			IList<PostProcessTuning> tunings = Tunings;
			if (tunings == null)
			{
				return;
			}
			for (int i = 0; i < tunings.Count; i++)
			{
				tunings[i].Reset();
			}
		}
	}

	/// <summary>One user-tuneable parameter of a post-processing pass.</summary>
	public sealed class PostProcessTuning
	{
		public string Name { get; }
		public float Min { get; }
		public float Max { get; }
		public Func<float> Get { get; }
		public Action<float> Set { get; }
		/// <summary>True when the UI should show a checkbox instead of a numeric slider.</summary>
		public bool IsBoolean { get; }
		/// <summary>When set, the UI shows a dropdown of these names instead of a numeric slider.</summary>
		public string[] Options { get; }
		/// <summary>Value captured when the tuning was created, used by the per-pass reset button.</summary>
		public float Default { get; }

		/// <summary>Restores this tuning to its creation-time value.</summary>
		public void Reset()
		{
			Set(Default);
		}

		public PostProcessTuning(string name, float min, float max, Func<float> get, Action<float> set)
			: this(name, min, max, get, set, false, null)
		{
		}

		public PostProcessTuning(string name, Func<bool> get, Action<bool> set)
			: this(name, 0.0f, 1.0f, () => get() ? 1.0f : 0.0f, v => set(v > 0.5f), true, null)
		{
		}

		public PostProcessTuning(string name, string[] options, Func<float> get, Action<float> set)
			: this(name, 0.0f, Math.Max(0, options.Length - 1), get, set, false, options)
		{
		}

		private PostProcessTuning(string name, float min, float max, Func<float> get, Action<float> set,
			bool isBoolean, string[] options)
		{
			Name = name;
			Min = min;
			Max = max;
			Get = get;
			Set = set;
			IsBoolean = isBoolean;
			Options = options;
			Default = get != null ? get() : 0.0f;
		}
	}

	/// <summary>A single post-processing program using the shared full-screen vertex shader.</summary>
	internal sealed class PostMaterial : IDisposable
	{
		private readonly AbstractShader shader;
		private readonly Dictionary<string, int> extraLocations = new Dictionary<string, int>();
		// Most pass parameters are static tunings. Skipping unchanged ProgramUniform calls
		// matters when a long chain is enabled, as every pass writes the same values each frame.
		private readonly Dictionary<int, float> lastScalars = new Dictionary<int, float>();
		private readonly Dictionary<int, int> lastIntegers = new Dictionary<int, int>();
		private readonly Dictionary<int, Vector4D<float>> lastVectors = new Dictionary<int, Vector4D<float>>();
		private int sourceLocation = -1;
		private int strengthLocation = -1;
		private int exposureLocation = -1;
		private bool disposed;

		private int Location(string name)
		{
			if (!extraLocations.TryGetValue(name, out int location))
			{
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				location = gl != null ? gl.GetUniformLocation((uint)shader.Handle, name) : -1;
				extraLocations.Add(name, location);
			}
			return location;
		}

		/// <summary>Sets an extra float uniform on the material's program.</summary>
		internal void SetFloat(string name, float value)
		{
			int location = Location(name);
			if (location == -1)
			{
				return;
			}
			if (lastScalars.TryGetValue(location, out float previous) && previous == value)
			{
				return;
			}
			SilkGl.Context?.ProgramUniform1((uint)shader.Handle, location, value);
			lastScalars[location] = value;
		}

		/// <summary>
		/// Sets an extra integer uniform on the material's program. Samplers and int flags must
		/// use the integer ProgramUniform overload - sending them through SetFloat() would call
		/// ProgramUniform1f, which silently leaves samplers bound to the wrong texture unit.
		/// </summary>
		internal void SetInt(string name, int value)
		{
			int location = Location(name);
			if (location == -1)
			{
				return;
			}
			if (lastIntegers.TryGetValue(location, out int previous) && previous == value)
			{
				return;
			}
			SilkGl.Context?.ProgramUniform1((uint)shader.Handle, location, value);
			lastIntegers[location] = value;
		}

		internal unsafe void SetFloatArray(string name, float[] values)
		{
			int location = Location(name);
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl != null && location != -1 && values != null && values.Length > 0)
			{
				fixed (float* pin = values)
				{
					gl.ProgramUniform1((uint)shader.Handle, location, (uint)values.Length, pin);
				}
			}
		}

		private void SetVec(string name, int components, float x, float y, float z, float w)
		{
			int location = Location(name);
			if (location == -1)
			{
				return;
			}
			Vector4D<float> value = new Vector4D<float>(x, y, z, w);
			if (lastVectors.TryGetValue(location, out Vector4D<float> previous) && previous == value)
			{
				return;
			}
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			switch (components)
			{
				case 2: gl.ProgramUniform2((uint)shader.Handle, location, x, y); break;
				case 3: gl.ProgramUniform3((uint)shader.Handle, location, x, y, z); break;
				default: gl.ProgramUniform4((uint)shader.Handle, location, x, y, z, w); break;
			}
			lastVectors[location] = value;
		}

		internal void SetVec2(string name, Vector2D<float> value)
		{
			SetVec(name, 2, value.X, value.Y, 0.0f, 0.0f);
		}

		internal void SetVec3(string name, Vector3D<float> value)
		{
			SetVec(name, 3, value.X, value.Y, value.Z, 0.0f);
		}

		internal void SetVec4(string name, Vector4D<float> value)
		{
			SetVec(name, 4, value.X, value.Y, value.Z, value.W);
		}

		/// <summary>Sets a mat4 uniform, e.g. a previous-frame view-projection for temporal effects.</summary>
		internal void SetMatrix4(string name, Matrix4X4<float> value)
		{
			int location = Location(name);
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl != null && location != -1)
			{
				// GCHandle pin: C# 7.3 rejects pointers to constructed unmanaged types.
				GCHandle pin = GCHandle.Alloc(value, GCHandleType.Pinned);
				try
				{
					unsafe
					{
						gl.ProgramUniformMatrix4((uint)shader.Handle, location, false,
							new Span<float>((void*)pin.AddrOfPinnedObject().ToPointer(), 16));
					}
				}
				finally
				{
					pin.Free();
				}
			}
		}

		internal PostMaterial(BaseRenderer renderer, string fragmentName)
		{
			shader = new AbstractShader(renderer, "post", fragmentName, true, true);
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			sourceLocation = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uSource") : -1;
			strengthLocation = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uStrength") : -1;
			exposureLocation = gl != null ? gl.GetUniformLocation((uint)shader.Handle, "uExposure") : -1;
		}

		internal void Activate(int sourceTexture, float strength, float exposure = 1.0f)
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.UseProgram((uint)shader.Handle);
			TextureBinder.Bind(0, sourceTexture);
			if (sourceLocation != -1)
			{
				gl.Uniform1(sourceLocation, 0);
			}
			if (strengthLocation != -1)
			{
				gl.Uniform1(strengthLocation, strength);
			}
			if (exposureLocation != -1)
			{
				gl.Uniform1(exposureLocation, exposure);
			}
		}

		public void Dispose()
		{
			if (!disposed)
			{
				shader.Dispose();
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}
	}

	/// <summary>
	/// Base for single-pass effects that need uniforms beyond uSource/uStrength. It owns the
	/// lazy program/triangle creation, the draw call and disposal, so a new effect only defines
	/// its shader name, its extra uniform writes and its tunings.
	/// </summary>
	internal abstract class UniformPass : PostProcessPass
	{
		private PostMaterial material;
		private FullScreenTriangle quad;

		/// <summary>Name of the fragment shader under assets/Shaders.</summary>
		protected abstract string ShaderName { get; }

		/// <summary>Value sent to the shader's uStrength uniform.</summary>
		protected virtual float Strength => 0.0f;

		/// <summary>Writes any extra uniforms. ProgramUniform* does not need the program bound.</summary>
		protected virtual void SetUniforms(PostMaterial material, BaseRenderer renderer, RenderTarget source)
		{
		}

		public override void Execute(BaseRenderer renderer, RenderTarget source)
		{
			if (material == null)
			{
				material = new PostMaterial(renderer, ShaderName);
				quad = new FullScreenTriangle();
			}
			if (source == null)
			{
				return;
			}
			SetUniforms(material, renderer, source);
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

	/// <summary>A buffer-free full-screen triangle generated from gl_VertexID.</summary>
	internal sealed class FullScreenTriangle : IDisposable
	{
		private int vao;
		private bool disposed;

		internal FullScreenTriangle()
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			vao = gl != null ? (int)gl.GenVertexArray() : 0;
		}

		internal void Draw()
		{
			Silk.NET.OpenGL.GL gl = SilkGl.Context;
			if (gl != null)
			{
				gl.BindVertexArray((uint)vao);
				gl.DrawArrays(Silk.NET.OpenGL.PrimitiveType.Triangles, 0, 3);
			}
		}

		public void Dispose()
		{
			if (!disposed)
			{
				Silk.NET.OpenGL.GL gl = SilkGl.Context;
				if (gl != null && vao != 0)
				{
					uint handle = (uint)vao;
					gl.DeleteVertexArrays(1, ref handle);
					vao = 0;
				}
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}
	}
}
