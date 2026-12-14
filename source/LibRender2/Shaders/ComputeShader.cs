//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2026, The OpenBVE Project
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

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Runtime.InteropServices;
using LibRender2.SilkNet;
using OpenBveApi.Math;
using Silk.NET.Maths;

namespace LibRender2.Shaders
{
	/// <summary>
	/// Standalone GL 4.3 compute program. Kept separate from AbstractShader so the existing
	/// vertex/fragment shader path is untouched.
	/// </summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1). Construction throws when the binding is
	/// unavailable, exactly as it threw on compile/link failure under OpenTK; uniform
	/// setters then no-op defensively on a null binding.
	/// </remarks>
	public class ComputeShader : IDisposable
	{
		private readonly Silk.NET.OpenGL.GL gl;
		private readonly int handle;
		private readonly Dictionary<string, int> uniformLocations = new Dictionary<string, int>();
		private bool disposed;

		/// <summary>The linked program handle (0 is never exposed: construction throws on failure).</summary>
		public int Handle => handle;

		/// <summary>
		/// Compiles an embedded compute kernel. Defines are inserted after #version so
		/// optional code paths can be compiled out.
		/// </summary>
		public ComputeShader(string shaderName, string defines = null)
		{
			gl = SilkGl.Context;
			if (gl == null)
			{
				throw new InvalidOperationException("Silk.NET.OpenGL unavailable - cannot compile compute shaders");
			}
			handle = (int)gl.CreateProgram();
			int shader = (int)gl.CreateShader(Silk.NET.OpenGL.ShaderType.ComputeShader);
			try
			{
				Assembly assembly = Assembly.GetExecutingAssembly();
				string source;
				using (Stream stream = assembly.GetManifestResourceStream("LibRender2." + shaderName + ".comp"))
				{
					if (stream == null)
					{
						throw new FileNotFoundException("Embedded compute shader not found: " + shaderName);
					}
					using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
					{
						source = reader.ReadToEnd();
					}
				}
				if (!string.IsNullOrEmpty(defines))
				{
					int versionEnd = source.IndexOf('\n');
					if (versionEnd >= 0)
					{
						source = source.Substring(0, versionEnd + 1) + defines + Environment.NewLine + source.Substring(versionEnd + 1);
					}
				}
				// Compute kernels may use the same #include chunks as the fragment shaders.
				gl.ShaderSource((uint)shader, AbstractShader.ResolveIncludes(source, null));
				gl.CompileShader((uint)shader);
				int status;
				gl.GetShader((uint)shader, Silk.NET.OpenGL.ShaderParameterName.CompileStatus, out status);
				if (status == 0)
				{
					throw new ApplicationException("Compute shader compile error: " + gl.GetShaderInfoLog((uint)shader));
				}
				gl.AttachShader((uint)handle, (uint)shader);
				gl.LinkProgram((uint)handle);
				gl.GetProgram((uint)handle, Silk.NET.OpenGL.ProgramPropertyARB.LinkStatus, out status);
				if (status == 0)
				{
					throw new ApplicationException("Compute shader link error: " + gl.GetProgramInfoLog((uint)handle));
				}
			}
			catch
			{
				gl.DeleteShader((uint)shader);
				gl.DeleteProgram((uint)handle);
				throw;
			}
			gl.DeleteShader((uint)shader);
		}

		private int Location(string name)
		{
			int location;
			if (!uniformLocations.TryGetValue(name, out location))
			{
				location = gl != null ? gl.GetUniformLocation((uint)handle, name) : -1;
				uniformLocations.Add(name, location);
			}
			return location;
		}

		public void Activate()
		{
			gl?.UseProgram((uint)handle);
		}

		public static void Deactivate()
		{
			SilkGl.Context?.UseProgram(0);
		}

		public void SetInt(string name, int value)
		{
			int location = Location(name);
			if (location >= 0)
			{
				gl?.ProgramUniform1((uint)handle, location, value);
			}
		}

		public void SetFloat(string name, float value)
		{
			int location = Location(name);
			if (location >= 0)
			{
				gl?.ProgramUniform1((uint)handle, location, value);
			}
		}

		/// <summary>Uploads an unsigned integer uniform without changing the current program.</summary>
		public void SetUint(string name, uint value)
		{
			int location = Location(name);
			if (location >= 0)
			{
				gl?.ProgramUniform1((uint)handle, location, value);
			}
		}

		/// <summary>Uploads an unsigned integer array uniform.</summary>
		public unsafe void SetUintArray(string name, uint[] values)
		{
			int location = Location(name);
			if (location < 0 || values == null || values.Length == 0)
			{
				return;
			}
			if (gl == null)
			{
				return;
			}
			fixed (uint* pin = values)
			{
				// Silk's array overload takes the bit pattern as int* with an int count.
				gl.ProgramUniform1((uint)handle, location, (uint)values.Length, (int*)pin);
			}
		}

		/// <summary>Uploads a vec4 uniform without changing the current program.</summary>
		public void SetVector4(string name, float x, float y, float z, float w)
		{
			int location = Location(name);
			if (location >= 0)
			{
				gl?.ProgramUniform4((uint)handle, location, x, y, z, w);
			}
		}

		/// <summary>Uploads an ivec2 uniform without changing the current program.</summary>
		public void SetIntVector2(string name, int x, int y)
		{
			int location = Location(name);
			if (location >= 0)
			{
				gl?.ProgramUniform2((uint)handle, location, x, y);
			}
		}

		/// <summary>Uploads an ivec3 uniform without changing the current program.</summary>
		public void SetIntVector3(string name, int x, int y, int z)
		{
			int location = Location(name);
			if (location >= 0)
			{
				gl?.ProgramUniform3((uint)handle, location, x, y, z);
			}
		}

		/// <summary>Uploads a vec2 uniform without changing the current program.</summary>
		public void SetVector2(string name, float x, float y)
		{
			int location = Location(name);
			if (location >= 0)
			{
				gl?.ProgramUniform2((uint)handle, location, x, y);
			}
		}

		/// <summary>Uploads a vec3 uniform without changing the current program.</summary>
		public void SetVector3(string name, float x, float y, float z)
		{
			int location = Location(name);
			if (location >= 0)
			{
				gl?.ProgramUniform3((uint)handle, location, x, y, z);
			}
		}

		/// <summary>Uploads a mat4 uniform from the renderer's double-precision matrix.</summary>
		public void SetMatrix4(string name, Matrix4D value)
		{
			int location = Location(name);
			if (location < 0)
			{
				return;
			}
			if (gl == null)
			{
				return;
			}
			Matrix4X4<float> matrix = SilkMathConversions.ToSilk(value);
			// GCHandle pin: C# 7.3 rejects pointers to constructed unmanaged types.
			GCHandle pin = GCHandle.Alloc(matrix, GCHandleType.Pinned);
			try
			{
				unsafe
				{
					gl.ProgramUniformMatrix4((uint)handle, location, false,
						new Span<float>((void*)pin.AddrOfPinnedObject().ToPointer(), 16));
				}
			}
			finally
			{
				pin.Free();
			}
		}

		public void Dispatch(int groupsX, int groupsY, int groupsZ)
		{
			gl?.DispatchCompute((uint)groupsX, (uint)groupsY, (uint)groupsZ);
		}

		/// <summary>
		/// GL 4.3 indirect dispatch. The buffer must be bound to GL_DISPATCH_INDIRECT_BUFFER
		/// and contain three uint group counts; no CPU readback is required.
		/// </summary>
		public void DispatchIndirect(IndirectCommandBuffer commands, long offsetBytes = 0)
		{
			if (commands == null)
			{
				throw new ArgumentNullException(nameof(commands));
			}
			commands.DispatchComputeIndirect(offsetBytes);
		}

		/// <summary>Returns the kernel's declared local_size, useful for indirect dispatch sizing.</summary>
		public int[] GetWorkgroupSize()
		{
			int[] size = new int[3];
			if (gl != null)
			{
				// GL_MAX_COMPUTE_WORK_GROUP_SIZE (0x91BB) - no Silk GetProgramParameterName enum.
				unsafe
				{
					fixed (int* pin = size)
					{
						gl.GetProgram((uint)handle, (Silk.NET.OpenGL.GLEnum)0x91BB, pin);
					}
				}
			}
			return size;
		}

		public void Dispose()
		{
			if (!disposed)
			{
				gl?.DeleteProgram((uint)handle);
				disposed = true;
				GC.SuppressFinalize(this);
			}
		}
	}
}
