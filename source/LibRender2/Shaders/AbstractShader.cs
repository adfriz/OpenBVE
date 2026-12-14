//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2024, Christopher Lees, S520, Aditiya Afrizal, The OpenBVE Project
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

using LibRender2.Fogs;
using LibRender2.SilkNet;
using Silk.NET.OpenGL;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace LibRender2.Shaders
{
	public class AbstractShader : IDisposable
	{
		// GL_COMPLETION_STATUS_ARB from GL_ARB_parallel_shader_compile. A raw value avoids
		// depending on the OpenTK enum name across versions.
		private const int CompletionStatusArb = 0x91B1;
		private static bool parallelCompile;
		private static readonly List<AbstractShader> pendingLinks = new List<AbstractShader>();
		private bool linkChecked;
		private string linkError;

		/// <summary>The OpenGL handle to the complete shader</summary>
		internal readonly int Handle;
		/// <summary>The OpenGL handle to the vertex shader component</summary>
		internal int VertexShader;
		/// <summary>The OpenGL handle to the fragment shader component</summary>
		internal int FragmentShader;
		/// <summary>Holds a reference to the base renderer</summary>
		internal readonly BaseRenderer Renderer;

		internal bool IsActive;
		public AbstractShader(BaseRenderer renderer, string vertexShaderName, string fragmentShaderName, bool isFromStream, bool fragColor, bool useGlsl430 = false, bool deferLink = false)
		{
			GL gl = SilkGl.Context;
			Handle = gl != null ? (int)gl.CreateProgram() : 0;
			Renderer = renderer;
			if (isFromStream)
			{
				Assembly thisAssembly = Assembly.GetExecutingAssembly();
				using (Stream stream = thisAssembly.GetManifestResourceStream($"LibRender2.{vertexShaderName}.vert"))
				{
					if (stream != null)
					{
						using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
						{
							LoadShader(ApplyVersion(ResolveIncludes(reader.ReadToEnd(), null), useGlsl430, Renderer == null ? null : Renderer.Capabilities), ShaderType.VertexShader);
						}
					}
				}
				using (Stream stream = thisAssembly.GetManifestResourceStream($"LibRender2.{fragmentShaderName}.frag"))
				{
					if (stream != null)
					{
						using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
						{
							LoadShader(ApplyVersion(ResolveIncludes(reader.ReadToEnd(), null), useGlsl430, Renderer == null ? null : Renderer.Capabilities), ShaderType.FragmentShader);
						}
					}
				}
			}
			else
			{
			LoadShader(ApplyVersion(ResolveIncludes(File.ReadAllText(vertexShaderName, Encoding.UTF8), Path.GetDirectoryName(vertexShaderName)), useGlsl430, Renderer == null ? null : Renderer.Capabilities), ShaderType.VertexShader);
			LoadShader(ApplyVersion(ResolveIncludes(File.ReadAllText(fragmentShaderName, Encoding.UTF8), Path.GetDirectoryName(fragmentShaderName)), useGlsl430, Renderer == null ? null : Renderer.Capabilities), ShaderType.FragmentShader);
			}
			if (gl != null)
			{
				gl.AttachShader((uint)Handle, (uint)VertexShader);
				gl.AttachShader((uint)Handle, (uint)FragmentShader);

				gl.DeleteShader((uint)VertexShader);
				gl.DeleteShader((uint)FragmentShader);
				if (fragColor)
				{
					gl.BindFragDataLocation((uint)Handle, 0, "fragColor");
				}
				gl.LinkProgram((uint)Handle);
			}

			if (deferLink && parallelCompile)
			{
				// Driver compiles in the background. The first frame that needs this shader
				// waits on FlushPendingLinks instead of stalling the constructor here.
				lock (pendingLinks)
				{
					pendingLinks.Add(this);
				}
			}
			else
			{
				CheckLink(true);
			}
		}

		/// <summary>Enables non-blocking link checks when the driver supports them.</summary>
		internal static void ConfigureParallelCompile(GlCapabilities capabilities)
		{
			parallelCompile = capabilities != null && capabilities.SupportsParallelShaderCompile;
		}

		/// <summary>True once a deferred program has finished linking successfully.</summary>
		internal bool LinkReady => linkChecked && linkError == null;

		/// <summary>Blocks only if the program has not finished linking yet.</summary>
		internal void EnsureLinked()
		{
			// A forced check owns the link result now. Removing it stops FlushPendingLinks
			// from touching the same program again after this call.
			lock (pendingLinks)
			{
				pendingLinks.Remove(this);
			}
			if (!linkChecked)
			{
				CheckLink(true);
			}
			else if (linkError != null)
			{
				throw new Exception(linkError);
			}
		}

		/// <summary>Polls deferred programs. Called once per frame before drawing.</summary>
		internal static void FlushPendingLinks()
		{
			if (pendingLinks.Count == 0)
			{
				return;
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			lock (pendingLinks)
			{
				for (int i = pendingLinks.Count - 1; i >= 0; i--)
				{
					AbstractShader shader = pendingLinks[i];
					gl.GetProgram((uint)shader.Handle, (GLEnum)CompletionStatusArb, out var complete);
					if (complete == 0)
					{
						continue;
					}
					pendingLinks.RemoveAt(i);
					shader.CheckLink(false);
				}
			}
		}

		private void CheckLink(bool throwOnError)
		{
			if (linkChecked)
			{
				if (throwOnError && linkError != null)
				{
					throw new Exception(linkError);
				}
				return;
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				linkError = "Shader Link error: Silk.NET.OpenGL unavailable";
				Renderer?.fileSystem?.AppendToLogFile("[Shader] " + linkError);
				linkChecked = true;
				if (throwOnError)
				{
					throw new Exception(linkError);
				}
				return;
			}
			gl.GetProgram((uint)Handle, ProgramPropertyARB.LinkStatus, out var success);
			if (success == 0)
			{
				linkError = "Shader Link error: " + gl.GetProgramInfoLog((uint)Handle);
				Renderer?.fileSystem?.AppendToLogFile("[Shader] " + linkError);
			}
			linkChecked = true;
			if (throwOnError && linkError != null)
			{
				throw new Exception(linkError);
			}
		}

		/// <summary>
		/// Expands `#include "file"` directives, which OpenGL GLSL has no preprocessor for.
		/// An include is resolved either as a file next to the parent shader (when
		/// <paramref name="baseDirectory"/> is given) or as an embedded resource in this assembly
		/// under the name LibRender2.[.sub.]file, so the same source works in both the
		/// packaged and the file-based paths.
		/// </summary>
		/// <param name="source">Shader source code, possibly containing include directives</param>
		/// <param name="baseDirectory">Directory the parent shader lives in, or null for embedded resources</param>
		/// <returns>The source with all includes expanded in place</returns>
		/// <summary>
		/// Upgrades a GLSL 410 source to the context's GLSL version when requested. The old
		/// implementation only matched a header at byte zero, so shaders with a licence banner
		/// (including default.frag) never reached their SSBO path. 150/330/430 headers are left
		/// alone: those shaders are intentionally written for an exact feature set.
		/// </summary>
		private static string ApplyVersion(string source, bool upgrade, GlCapabilities capabilities)
		{
			if (!upgrade || capabilities == null || !capabilities.SupportsShaderStorageBuffers)
			{
				return source;
			}
			Match match = Regex.Match(source, @"(?m)^#version\s+410(?:\s+core)?\s*$");
			if (!match.Success)
			{
				return source;
			}
			int target = capabilities.TargetGlslVersion;
			if (target < 430 || target > 460)
			{
				target = 430;
			}
			return source.Substring(0, match.Index) + "#version " + target + " core" +
				source.Substring(match.Index + match.Length);
		}

		internal static string ResolveIncludes(string source, string baseDirectory)
		{
			return ResolveIncludes(source, baseDirectory, 0);
		}

		private static string ResolveIncludes(string source, string baseDirectory, int depth)
		{
			if (depth > 8)
			{
				throw new ApplicationException("Shader includes nested too deeply, or form a cycle");
			}
			const string directive = "#include";
			int index = 0;
			while (true)
			{
				index = source.IndexOf(directive, index, StringComparison.Ordinal);
				if (index < 0)
				{
					return source;
				}
				int start = source.IndexOf('"', index);
				if (start < 0)
				{
					return source;
				}
				int end = source.IndexOf('"', start + 1);
				if (end < 0)
				{
					return source;
				}
				// Anything trailing on the line after the path is dropped
				int lineEnd = source.IndexOf('\n', end);
				string fileName = source.Substring(start + 1, end - start - 1);
				string included = ReadInclude(fileName, baseDirectory);
				source = source.Substring(0, index) + included +
					(lineEnd < 0 ? string.Empty : source.Substring(lineEnd));
				// Keep scanning past the text just inserted; depth guards against a cycle
				index += included.Length;
			}
		}

		/// <summary>Reads a single include, from disk or from the embedded resources</summary>
		private static string ReadInclude(string fileName, string baseDirectory)
		{
			if (baseDirectory != null && File.Exists(Path.Combine(baseDirectory, fileName.Replace('/', Path.DirectorySeparatorChar))))
			{
				return File.ReadAllText(Path.Combine(baseDirectory, fileName.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
			}
			Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"LibRender2.{fileName.Replace('\\', '.').Replace('/', '.')}");
			if (stream == null)
			{
				throw new ApplicationException($"Shader include not found: {fileName}");
			}
			using (stream)
			{
				using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
				{
					return reader.ReadToEnd();
				}
			}
		}

		/// <summary>Loads the shader source and compiles the shader</summary>
		/// <param name="shaderSource">Shader source code string</param>
		/// <param name="shaderType">type of shader VertexShader or FragmentShader</param>
		internal void LoadShader(string shaderSource, ShaderType shaderType)
		{
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				throw new InvalidOperationException("Silk.NET.OpenGL unavailable - cannot compile shaders");
			}
			int status;

			switch (shaderType)
			{
				case ShaderType.VertexShader:
					VertexShader = (int)gl.CreateShader(shaderType);
					gl.ShaderSource((uint)VertexShader, shaderSource);
					gl.CompileShader((uint)VertexShader);
					gl.GetShader((uint)VertexShader, ShaderParameterName.CompileStatus, out status);
					if (status == 0)
					{
						throw new ApplicationException(gl.GetShaderInfoLog((uint)VertexShader));
					}
					break;
				case ShaderType.FragmentShader:

					FragmentShader = (int)gl.CreateShader(shaderType);
					gl.ShaderSource((uint)FragmentShader, shaderSource);
					gl.CompileShader((uint)FragmentShader);
					gl.GetShader((uint)FragmentShader, ShaderParameterName.CompileStatus, out status);

					if (status == 0)
					{
						throw new ApplicationException(gl.GetShaderInfoLog((uint)FragmentShader));
					}
					break;
				default:
					throw new InvalidOperationException("Attempted to load an unknown shader type");
			}
		}


		/// <summary>Activates the shader program for use</summary>
		public virtual void Activate()
		{
			if (IsActive)
			{
				return;
			}

			if (Renderer.CurrentShader != null)
			{
				Renderer.CurrentShader.IsActive = false;
			}
			GL gl = SilkGl.Context;
			if (gl == null)
			{
				return;
			}
			gl.UseProgram((uint)Handle);
			IsActive = true;
			Renderer.lastVAO = -1;
			Renderer.CurrentShader = this;
			Renderer.RestoreAlphaFunc();
		}

		/// <summary>Deactivates the shader</summary>
		public void Deactivate()
		{
			if (!IsActive)
			{
				return;
			}
			IsActive = false;
			SilkGl.Context?.UseProgram(0);
			Renderer.lastVAO = -1;
		}

		/// <summary>Specifies the OpenGL alpha function to perform</summary>
		/// <param name="alphaFunction">The comparison to use</param>
		/// <param name="alphaComparison">The value to compare</param>
		public virtual void SetAlphaFunction(Silk.NET.OpenGL.AlphaFunction alphaFunction, float alphaComparison)
		{

		}

		/// <summary>Sets whether AlphaTesting is enabled</summary>
		public virtual void SetAlphaTest(bool enabled)
		{

		}

		/// <summary>Sets whether alpha-to-coverage sharpening is applied to the fragment alpha</summary>
		public virtual void SetAlphaToCoverage(bool enabled)
		{

		}

		/// <summary>Sets whether Fog is enabled</summary>
		public virtual void SetFog(bool enabled)
		{
		}

		/// <summary>Sets the current fog</summary>
		public virtual void SetFog(Fog Fog)
		{
		}

		private bool disposed;

		/// <summary>Cleans up, releasing the underlying openTK/OpenGL shader program</summary>
		public void Dispose()
		{
			if (!disposed)
			{
				lock (pendingLinks)
				{
					pendingLinks.Remove(this);
				}
				GL gl = SilkGl.Context;
				if (gl != null && Handle != 0)
				{
					gl.DeleteProgram((uint)Handle);
				}
				GC.SuppressFinalize(this);
				disposed = true;
			}
		}
	}
}
