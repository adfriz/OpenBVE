//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2024, Aditiya Afrizal, The OpenBVE Project
//
//Redistribution and use in source and binary forms, with or without
//modification, are permitted provided that the following conditions are met:
//
//1. Redistributions of source code must retain the above copyright notice, this
//   list of conditions and the following disclaimer.
//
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
//ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
//(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
//SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

using System;
using System.Runtime.InteropServices;
using LibRender2.SilkNet;
using OpenBveApi.Objects;
using Silk.NET.Maths;

namespace LibRender2.Shaders
{
	/// <summary>Shader program used for the shadow map depth pass.</summary>
	/// <remarks>
	/// Migrated to Silk.NET.OpenGL (Phase 1) along with the rest of the shader core.
	/// The cached binding is taken in the constructor body - the base constructor has
	/// already thrown if it was unavailable (see AbstractShader.LoadShader).
	/// </remarks>
	public class ShadowDepthShader : AbstractShader
	{
		private readonly Silk.NET.OpenGL.GL gl;
		private readonly int uLightSpaceMatrix;
		private readonly int uModelMatrix;
		private readonly int uTexture;
		private readonly int uHasTexture;
		private readonly int uAlphaCutoff;
		private readonly int uMaterialAlpha; // Uniform location for material color alpha
		private readonly int uMaterialFlags;
		private readonly int uTextureMatrix;
		private readonly int uInstanced;

		public ShadowDepthShader(BaseRenderer Renderer,  string vertexShaderName, string fragmentShaderName, bool isFromStream = false) : base(Renderer, vertexShaderName, fragmentShaderName, isFromStream, false)
		{
			gl = SilkGl.Context;
			// Explicitly bind the uniform block for matrices to binding point 0
			// This matches BindBufferBase(..., 0, ...) in the rendering pass.
			int matrixBlockIndex = UniformBlockIndex("matrices");
			if (matrixBlockIndex != -1)
			{
				gl?.UniformBlockBinding((uint)Handle, (uint)matrixBlockIndex, 0);
			}

			// Bind the per-instance matrix block to binding point 1, matching BaseRenderer's instance buffer.
			int instanceMatrixBlockIndex = UniformBlockIndex("uInstanceMatricies");
			if (instanceMatrixBlockIndex != -1)
			{
				gl?.UniformBlockBinding((uint)Handle, (uint)instanceMatrixBlockIndex, 1);
			}

			// Cache uniform locations
			uLightSpaceMatrix = UniformLocation("uLightSpaceMatrix");
			uModelMatrix = UniformLocation("uModelMatrix");
			uTexture = UniformLocation("uTexture");
			uHasTexture = UniformLocation("uHasTexture");
			uAlphaCutoff = UniformLocation("uAlphaCutoff");
			uMaterialAlpha = UniformLocation("uMaterialAlpha"); // Cache the material alpha location
			uMaterialFlags = UniformLocation("uMaterialFlags");
			uTextureMatrix = UniformLocation("uTextureMatrix");
			uInstanced = UniformLocation("uInstanced");
		}

		private int UniformLocation(string name)
		{
			return gl != null ? gl.GetUniformLocation((uint)Handle, name) : -1;
		}

		private int UniformBlockIndex(string name)
		{
			return gl != null ? (int)gl.GetUniformBlockIndex((uint)Handle, name) : -1;
		}

		private void UploadMatrix4(int location, OpenBveApi.Math.Matrix4D mat)
		{
			if (gl == null)
			{
				return;
			}
			Matrix4X4<float> matrix = SilkMathConversions.ToSilk(mat);
			// GCHandle pin: C# 7.3 rejects pointers to constructed unmanaged types.
			GCHandle pin = GCHandle.Alloc(matrix, GCHandleType.Pinned);
			try
			{
				unsafe
				{
					gl.ProgramUniformMatrix4((uint)Handle, location, false,
						new Span<float>((void*)pin.AddrOfPinnedObject().ToPointer(), 16));
				}
			}
			finally
			{
				pin.Free();
			}
		}

		public void SetLightSpaceMatrix(OpenBveApi.Math.Matrix4D m)
		{
			UploadMatrix4(uLightSpaceMatrix, m);
		}

		public void SetModelMatrix(OpenBveApi.Math.Matrix4D m)
		{
			UploadMatrix4(uModelMatrix, m);
		}

		public void SetTextureMatrix(OpenBveApi.Math.Matrix4D m)
		{
			UploadMatrix4(uTextureMatrix, m);
		}

		/// <summary>Selects whether the vertex shader should read the per-instance matrix block (via gl_InstanceID) instead of the uniform model matrix.</summary>
		public void SetInstanced(bool enabled)
		{
			if (uInstanced != -1)
			{
				gl?.Uniform1(uInstanced, enabled ? 1 : 0);
			}
		}

		public void SetTexture(int unit)
		{
			gl?.ProgramUniform1((uint)Handle,uTexture, unit);
		}

		public void SetHasTexture(bool hasTexture)
		{
			gl?.ProgramUniform1((uint)Handle,uHasTexture, hasTexture ? 1 : 0);
		}

		public void SetAlphaCutoff(float cutoff)
		{
			gl?.ProgramUniform1((uint)Handle,uAlphaCutoff, cutoff);
		}

		/// <summary>Sets the material color alpha (0.0–1.0) for semi-transparent shadow discard</summary>
		public void SetMaterialAlpha(float alpha)
		{
			gl?.ProgramUniform1((uint)Handle,uMaterialAlpha, alpha);
		}

		/// <summary>Sets the material flags for shadow discard</summary>
		public void SetMaterialFlags(MaterialFlags flags)
		{
			gl?.ProgramUniform1((uint)Handle,uMaterialFlags, (int)flags);
		}

		public void SetCurrentAnimationMatricies(ObjectState objectState)
		{
			// Plain BufferSubData (no persistent mapping / fence rotation) keeps the core
			// UBO path without the client-wait stalls on animated routes.
			UniformBufferStore.Upload(Renderer, objectState, objectState.Matricies);
		}
	}
}
