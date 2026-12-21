using System;
using System.Runtime.InteropServices;
using OpenTK;
using OpenTK.Graphics.OpenGL;
using GLEnum = Silk.NET.OpenGL.GLEnum;

namespace LibRender2.SilkNet
{
	/// <summary>
	/// Hand-written overloads for GL entry points whose OpenTK signature uses out/ref,
	/// int handles in arrays, pointer-sized counts, or matrix structs. Generated simple
	/// forwards live in SilkGlFacade.g.cs. All calls go through Silk.NET.OpenGL.
	/// </summary>
	public static partial class SilkGlFacade
	{
		public static unsafe void LoadMatrix(double[] m)
		{
			fixed (double* p = m)
			{
				SilkGl.LegacyContext.LoadMatrix(p);
			}
		}

		public static unsafe void ProgramUniformMatrix4(int program, int location, bool transpose, ref Matrix4 matrix)
		{
			Matrix4 copy = matrix;
			float* p = &copy.Row0.X;
			SilkGl.Context.ProgramUniformMatrix4((uint)program, location, 1, transpose, p);
		}

		public static unsafe void UniformMatrix4(int location, bool transpose, ref Matrix4 matrix)
		{
			Matrix4 copy = matrix;
			float* p = &copy.Row0.X;
			SilkGl.Context.UniformMatrix4(location, 1, transpose, p);
		}

		public static unsafe void ProgramUniformMatrix4(int program, int location, int count, bool transpose, double[] value)
		{
			fixed (double* p = value)
			{
				SilkGl.Context.ProgramUniformMatrix4((uint)program, location, (uint)count, transpose, p);
			}
		}

		public static unsafe void UniformMatrix4(int location, int count, bool transpose, double[] value)
		{
			fixed (double* p = value)
			{
				SilkGl.Context.UniformMatrix4(location, (uint)count, transpose, p);
			}
		}

		public static unsafe void BufferData(BufferTarget target, int size, IntPtr data, BufferUsageHint usage)
		{
			SilkGl.Context.BufferData((GLEnum)(int)target, new UIntPtr((uint)size), (void*)data, (GLEnum)(int)usage);
		}

		public static unsafe void BufferData(BufferTarget target, IntPtr size, IntPtr data, BufferUsageHint usage)
		{
			SilkGl.Context.BufferData((GLEnum)(int)target, new UIntPtr((ulong)size.ToInt64()), (void*)data, (GLEnum)(int)usage);
		}

		public static unsafe void BufferSubData(BufferTarget target, IntPtr offset, int size, IntPtr data)
		{
			SilkGl.Context.BufferSubData((GLEnum)(int)target, offset, new UIntPtr((uint)size), (void*)data);
		}

		public static unsafe void BufferSubData(BufferTarget target, IntPtr offset, IntPtr size, IntPtr data)
		{
			SilkGl.Context.BufferSubData((GLEnum)(int)target, offset, new UIntPtr((ulong)size.ToInt64()), (void*)data);
		}

		public static unsafe void TexImage2D(TextureTarget target, int level, PixelInternalFormat internalformat, int width, int height, int border, PixelFormat format, PixelType type, IntPtr pixels)
		{
			SilkGl.Context.TexImage2D((GLEnum)(int)target, level, (int)internalformat, (uint)width, (uint)height, border, (GLEnum)(int)format, (GLEnum)(int)type, (void*)pixels);
		}

		public static unsafe void TexSubImage2D(TextureTarget target, int level, int xoffset, int yoffset, int width, int height, PixelFormat format, PixelType type, IntPtr pixels)
		{
			SilkGl.Context.TexSubImage2D((GLEnum)(int)target, level, xoffset, yoffset, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)pixels);
		}

		public static unsafe void ReadPixels(int x, int y, int width, int height, PixelFormat format, PixelType type, IntPtr pixels)
		{
			SilkGl.Context.ReadPixels(x, y, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)pixels);
		}

		public static unsafe void ReadPixels(int x, int y, int width, int height, PixelFormat format, PixelType type, byte[] pixels)
		{
			fixed (byte* p = pixels)
			{
				SilkGl.Context.ReadPixels(x, y, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void ReadPixels(int x, int y, int width, int height, PixelFormat format, PixelType type, float[] pixels)
		{
			fixed (float* p = pixels)
			{
				SilkGl.Context.ReadPixels(x, y, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void ReadPixels(int x, int y, int width, int height, PixelFormat format, PixelType type, float[,] pixels)
		{
			fixed (float* p = pixels)
			{
				SilkGl.Context.ReadPixels(x, y, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void DrawElements(BeginMode mode, int count, DrawElementsType type, int indices)
		{
			SilkGl.Context.DrawElements((GLEnum)(int)mode, (uint)count, (GLEnum)(int)type, (void*)indices);
		}

		public static unsafe void DrawElementsInstanced(BeginMode mode, int count, DrawElementsType type, IntPtr indices, int instancecount)
		{
			SilkGl.Context.DrawElementsInstanced((GLEnum)(int)mode, (uint)count, (GLEnum)(int)type, (void*)indices, (uint)instancecount);
		}

		public static unsafe void DrawBuffers(int n, DrawBuffersEnum[] targets)
		{
			GLEnum[] values = new GLEnum[targets.Length];
			for (int i = 0; i < targets.Length; i++) values[i] = (GLEnum)(int)targets[i];
			fixed (GLEnum* p = values)
			{
				SilkGl.Context.DrawBuffers((uint)n, p);
			}
		}

		public static unsafe void ShaderSource(int shader, int count, string[] strings, int[] length)
		{
			if (length == null)
			{
				SilkGl.Context.ShaderSource((uint)shader, string.Join("\n", strings));
				return;
			}
			fixed (int* p = length)
			{
				SilkGl.Context.ShaderSource((uint)shader, (uint)count, strings, p);
			}
		}

		public static void GetShaderInfoLog(int shader, int bufSize, out int length, out string infoLog)
		{
			infoLog = SilkGl.Context.GetShaderInfoLog((uint)shader);
			length = infoLog == null ? 0 : infoLog.Length;
		}

		public static void GetProgramInfoLog(int program, int bufSize, out int length, out string infoLog)
		{
			infoLog = SilkGl.Context.GetProgramInfoLog((uint)program);
			length = infoLog == null ? 0 : infoLog.Length;
		}

		public static void GetShader(int shader, ShaderParameter pname, int[] parameters)
		{
			parameters[0] = SilkGl.Context.GetShader((uint)shader, (GLEnum)(int)pname);
		}

		public static void GetProgram(int program, GetProgramParameterName pname, int[] parameters)
		{
			parameters[0] = SilkGl.Context.GetProgram((uint)program, (GLEnum)(int)pname);
		}

		public static void GetInteger(GetIndexedPName target, int index, int[] data)
		{
			data[0] = SilkGl.Context.GetInteger((GLEnum)(int)target, (uint)index);
		}

		public static unsafe void GetFloat(GetIndexedPName target, int index, float[] data)
		{
			fixed (float* p = data)
			{
				SilkGl.Context.GetFloat((GLEnum)(int)target, (uint)index, p);
			}
		}

		public static void GenTextures(int n, int[] textures)
		{
			for (int i = 0; i < n; i++) textures[i] = (int)SilkGl.Context.GenTexture();
		}

		public static void GenTextures(int n, out int texture)
		{
			texture = (int)SilkGl.Context.GenTexture();
		}

		public static unsafe void DeleteTextures(int n, int[] textures)
		{
			uint[] values = new uint[n];
			for (int i = 0; i < n; i++) values[i] = (uint)textures[i];
			fixed (uint* p = values)
			{
				SilkGl.Context.DeleteTextures((uint)n, p);
			}
		}

		public static void GenBuffers(int n, int[] buffers)
		{
			for (int i = 0; i < n; i++) buffers[i] = (int)SilkGl.Context.GenBuffer();
		}

		public static void GenBuffers(int n, out int buffer)
		{
			buffer = (int)SilkGl.Context.GenBuffer();
		}

		public static void GenVertexArrays(int n, int[] arrays)
		{
			for (int i = 0; i < n; i++) arrays[i] = (int)SilkGl.Context.GenVertexArray();
		}

		public static void GenVertexArrays(int n, out int array)
		{
			array = (int)SilkGl.Context.GenVertexArray();
		}

		public static void GenRenderbuffers(int n, int[] renderbuffers)
		{
			for (int i = 0; i < n; i++) renderbuffers[i] = (int)SilkGl.Context.GenRenderbuffer();
		}

		public static void GenRenderbuffers(int n, out int renderbuffer)
		{
			renderbuffer = (int)SilkGl.Context.GenRenderbuffer();
		}

		public static void GenFramebuffers(int n, int[] framebuffers)
		{
			for (int i = 0; i < n; i++) framebuffers[i] = (int)SilkGl.Context.GenFramebuffer();
		}

		public static void GenFramebuffers(int n, out int framebuffer)
		{
			framebuffer = (int)SilkGl.Context.GenFramebuffer();
		}

		public static void Begin(PrimitiveType mode)
		{
			Begin((BeginMode)(int)mode);
		}

		public static void DrawElements(PrimitiveType mode, int count, DrawElementsType type, int indices)
		{
			DrawElements((BeginMode)(int)mode, count, type, indices);
		}

		public static void DrawElementsInstanced(PrimitiveType mode, int count, DrawElementsType type, IntPtr indices, int instancecount)
		{
			DrawElementsInstanced((BeginMode)(int)mode, count, type, indices, instancecount);
		}

		public static void DrawArrays(PrimitiveType mode, int first, int count)
		{
			DrawArrays((BeginMode)(int)mode, first, count);
		}

		public static void DrawArraysInstanced(PrimitiveType mode, int first, int count, int instancecount)
		{
			DrawArraysInstanced((BeginMode)(int)mode, first, count, instancecount);
		}

		public static void Color4(float r, float g, float b, float a)
		{
			SilkGl.LegacyContext.Color4((byte)(r * 255), (byte)(g * 255), (byte)(b * 255), (byte)(a * 255));
		}

		public static void Color4(double r, double g, double b, double a)
		{
			Color4((float)r, (float)g, (float)b, (float)a);
		}

		public static void Color4(System.Drawing.Color color)
		{
			Color4(color.R / 255.0f, color.G / 255.0f, color.B / 255.0f, color.A / 255.0f);
		}

		public static void ClearColor(System.Drawing.Color color)
		{
			ClearColor(color.R / 255.0f, color.G / 255.0f, color.B / 255.0f, color.A / 255.0f);
		}

		public static unsafe void TexImage2D(TextureTarget target, int level, PixelInternalFormat internalformat, int width, int height, int border, PixelFormat format, PixelType type, byte[] pixels)
		{
			fixed (byte* p = pixels)
			{
				SilkGl.Context.TexImage2D((GLEnum)(int)target, level, (int)internalformat, (uint)width, (uint)height, border, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void TexSubImage2D(TextureTarget target, int level, int xoffset, int yoffset, int width, int height, PixelFormat format, PixelType type, byte[] pixels)
		{
			fixed (byte* p = pixels)
			{
				SilkGl.Context.TexSubImage2D((GLEnum)(int)target, level, xoffset, yoffset, (uint)width, (uint)height, (GLEnum)(int)format, (GLEnum)(int)type, (void*)p);
			}
		}

		public static unsafe void TexParameter(TextureTarget target, TextureParameterName pname, int[] parameters)
		{
			fixed (int* p = parameters)
			{
				SilkGl.Context.TexParameter((GLEnum)(int)target, (GLEnum)(int)pname, p);
			}
		}

		public static unsafe void TexParameter(TextureTarget target, TextureParameterName pname, float[] parameters)
		{
			fixed (float* p = parameters)
			{
				SilkGl.Context.TexParameter((GLEnum)(int)target, (GLEnum)(int)pname, p);
			}
		}

		public static void BindBufferBase(BufferTarget target, int index, int buffer)
		{
			SilkGl.Context.BindBufferBase((GLEnum)(int)target, (uint)index, (uint)buffer);
		}

		public static unsafe void VertexAttribPointer(int index, int size, VertexAttribPointerType type, bool normalized, int stride, int offset)
		{
			SilkGl.Context.VertexAttribPointer((uint)index, size, (GLEnum)(int)type, normalized, (uint)stride, (void*)offset);
		}

		public static void BufferData<T>(BufferTarget target, int size, T[] data, BufferUsageHint usage) where T : struct
		{
			GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				BufferData(target, size, handle.AddrOfPinnedObject(), usage);
			}
			finally
			{
				handle.Free();
			}
		}

		public static void BufferData<T>(BufferTarget target, IntPtr size, T[] data, BufferUsageHint usage) where T : struct
		{
			GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				BufferData(target, size, handle.AddrOfPinnedObject(), usage);
			}
			finally
			{
				handle.Free();
			}
		}

		public static void BufferSubData<T>(BufferTarget target, IntPtr offset, int size, T[] data) where T : struct
		{
			GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				BufferSubData(target, offset, size, handle.AddrOfPinnedObject());
			}
			finally
			{
				handle.Free();
			}
		}

		public static void BufferSubData<T>(BufferTarget target, IntPtr offset, IntPtr size, T[] data) where T : struct
		{
			GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
			try
			{
				BufferSubData(target, offset, size, handle.AddrOfPinnedObject());
			}
			finally
			{
				handle.Free();
			}
		}

		public static void ShaderSource(int shader, string source)
		{
			SilkGl.Context.ShaderSource((uint)shader, source);
		}

		public static void GetProgram(int program, GetProgramParameterName pname, out int value)
		{
			value = SilkGl.Context.GetProgram((uint)program, (GLEnum)(int)pname);
		}

		public static void GetShader(int shader, ShaderParameter pname, out int value)
		{
			value = SilkGl.Context.GetShader((uint)shader, (GLEnum)(int)pname);
		}

		public static string GetProgramInfoLog(int program)
		{
			return SilkGl.Context.GetProgramInfoLog((uint)program);
		}

		public static string GetShaderInfoLog(int shader)
		{
			return SilkGl.Context.GetShaderInfoLog((uint)shader);
		}

		public static float GetFloat(GetPName pname)
		{
			return SilkGl.Context.GetFloat((GLEnum)(int)pname);
		}

		public static int GetInteger(GetPName pname)
		{
			return SilkGl.Context.GetInteger((GLEnum)(int)pname);
		}

		public static unsafe void LoadMatrix(double* m)
		{
			SilkGl.LegacyContext.LoadMatrix(m);
		}
	}
}
