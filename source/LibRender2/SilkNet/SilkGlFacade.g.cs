// Generated compatibility facade. OpenTK call sites keep their enum names; GL work goes through Silk.NET.
using System;
namespace LibRender2.SilkNet
{
	public static partial class SilkGlFacade
	{
		private static float[] ToFloats(double[] value)
		{
			if (value == null) return null;
			float[] result = new float[value.Length];
			for (int i = 0; i < value.Length; i++) result[i] = (float)value[i];
			return result;
		}

		public static void ActiveTexture(OpenTK.Graphics.OpenGL.TextureUnit texture)
		{
			SilkGl.Context.ActiveTexture((Silk.NET.OpenGL.GLEnum)(int)texture);
		}

		public static void AttachShader(System.Int32 program, System.Int32 shader)
		{
			SilkGl.Context.AttachShader((uint)program, (uint)shader);
		}

		public static void Begin(OpenTK.Graphics.OpenGL.BeginMode mode)
		{
			SilkGl.LegacyContext.Begin((Silk.NET.OpenGL.Legacy.GLEnum)(int)mode);
		}

		public static void BindBuffer(OpenTK.Graphics.OpenGL.BufferTarget target, System.Int32 buffer)
		{
			SilkGl.Context.BindBuffer((Silk.NET.OpenGL.GLEnum)(int)target, (uint)buffer);
		}

		public static void BindBufferBase(OpenTK.Graphics.OpenGL.BufferRangeTarget target, System.Int32 index, System.Int32 buffer)
		{
			SilkGl.Context.BindBufferBase((Silk.NET.OpenGL.GLEnum)(int)target, (uint)index, (uint)buffer);
		}

		public static void BindFragDataLocation(System.Int32 program, System.Int32 color, System.String name)
		{
			SilkGl.Context.BindFragDataLocation((uint)program, (uint)color, name);
		}

		public static void BindFramebuffer(OpenTK.Graphics.OpenGL.FramebufferTarget target, System.Int32 framebuffer)
		{
			SilkGl.Context.BindFramebuffer((Silk.NET.OpenGL.GLEnum)(int)target, (uint)framebuffer);
		}

		public static void BindRenderbuffer(OpenTK.Graphics.OpenGL.RenderbufferTarget target, System.Int32 renderbuffer)
		{
			SilkGl.Context.BindRenderbuffer((Silk.NET.OpenGL.GLEnum)(int)target, (uint)renderbuffer);
		}

		public static void BindTexture(OpenTK.Graphics.OpenGL.TextureTarget target, System.Int32 texture)
		{
			SilkGl.Context.BindTexture((Silk.NET.OpenGL.GLEnum)(int)target, (uint)texture);
		}

		public static void BindVertexArray(System.Int32 array)
		{
			SilkGl.Context.BindVertexArray((uint)array);
		}

		public static void BlendFunc(OpenTK.Graphics.OpenGL.BlendingFactor sfactor, OpenTK.Graphics.OpenGL.BlendingFactor dfactor)
		{
			SilkGl.Context.BlendFunc((Silk.NET.OpenGL.GLEnum)(int)sfactor, (Silk.NET.OpenGL.GLEnum)(int)dfactor);
		}

		public static OpenTK.Graphics.OpenGL.FramebufferErrorCode CheckFramebufferStatus(OpenTK.Graphics.OpenGL.FramebufferTarget target)
		{
			return (OpenTK.Graphics.OpenGL.FramebufferErrorCode)SilkGl.Context.CheckFramebufferStatus((Silk.NET.OpenGL.GLEnum)(int)target);
		}

		public static void Clear(OpenTK.Graphics.OpenGL.ClearBufferMask mask)
		{
			SilkGl.Context.Clear((uint)(int)mask);
		}

		public static void ClearColor(System.Single red, System.Single green, System.Single blue, System.Single alpha)
		{
			SilkGl.Context.ClearColor(red, green, blue, alpha);
		}

		public static void Color4(System.SByte red, System.SByte green, System.SByte blue, System.SByte alpha)
		{
			SilkGl.LegacyContext.Color4(red, green, blue, alpha);
		}

		public static void CompileShader(System.Int32 shader)
		{
			SilkGl.Context.CompileShader((uint)shader);
		}

		public static void CopyTexImage2D(OpenTK.Graphics.OpenGL.TextureTarget target, System.Int32 level, OpenTK.Graphics.OpenGL.InternalFormat internalformat, System.Int32 x, System.Int32 y, System.Int32 width, System.Int32 height, System.Int32 border)
		{
			SilkGl.Context.CopyTexImage2D((Silk.NET.OpenGL.GLEnum)(int)target, level, (Silk.NET.OpenGL.GLEnum)(int)internalformat, x, y, (uint)width, (uint)height, border);
		}

		public static System.Int32 CreateProgram()
		{
			return (System.Int32)SilkGl.Context.CreateProgram();
		}

		public static System.Int32 CreateShader(OpenTK.Graphics.OpenGL.ShaderType type)
		{
			return (System.Int32)SilkGl.Context.CreateShader((Silk.NET.OpenGL.GLEnum)(int)type);
		}

		public static void CullFace(OpenTK.Graphics.OpenGL.CullFaceMode mode)
		{
			SilkGl.Context.CullFace((Silk.NET.OpenGL.GLEnum)(int)mode);
		}

		public static void DeleteBuffer(System.Int32 buffers)
		{
			SilkGl.Context.DeleteBuffer((uint)buffers);
		}

		public static void DeleteFramebuffer(System.Int32 framebuffers)
		{
			SilkGl.Context.DeleteFramebuffer((uint)framebuffers);
		}

		public static void DeleteProgram(System.Int32 program)
		{
			SilkGl.Context.DeleteProgram((uint)program);
		}

		public static void DeleteRenderbuffer(System.Int32 renderbuffers)
		{
			SilkGl.Context.DeleteRenderbuffer((uint)renderbuffers);
		}

		public static void DeleteShader(System.Int32 shader)
		{
			SilkGl.Context.DeleteShader((uint)shader);
		}

		public static void DeleteTexture(System.Int32 textures)
		{
			SilkGl.Context.DeleteTexture((uint)textures);
		}

		public static void DeleteVertexArray(System.Int32 arrays)
		{
			SilkGl.Context.DeleteVertexArray((uint)arrays);
		}

		public static void DepthFunc(OpenTK.Graphics.OpenGL.DepthFunction func)
		{
			SilkGl.Context.DepthFunc((Silk.NET.OpenGL.GLEnum)(int)func);
		}

		public static void DepthMask(System.Boolean flag)
		{
			SilkGl.Context.DepthMask(flag);
		}

		public static void Disable(OpenTK.Graphics.OpenGL.EnableCap cap)
		{
			SilkGl.Context.Disable((Silk.NET.OpenGL.GLEnum)(int)cap);
		}

		public static void DisableVertexAttribArray(System.Int32 index)
		{
			SilkGl.Context.DisableVertexAttribArray((uint)index);
		}

		public static void DrawArrays(OpenTK.Graphics.OpenGL.BeginMode mode, System.Int32 first, System.Int32 count)
		{
			SilkGl.Context.DrawArrays((Silk.NET.OpenGL.GLEnum)(int)mode, first, (uint)count);
		}

		public static void DrawArraysInstanced(OpenTK.Graphics.OpenGL.BeginMode mode, System.Int32 first, System.Int32 count, System.Int32 instancecount)
		{
			SilkGl.Context.DrawArraysInstanced((Silk.NET.OpenGL.GLEnum)(int)mode, first, (uint)count, (uint)instancecount);
		}

		public static void DrawBuffer(OpenTK.Graphics.OpenGL.DrawBufferMode buf)
		{
			SilkGl.Context.DrawBuffer((Silk.NET.OpenGL.GLEnum)(int)buf);
		}

		public static void Enable(OpenTK.Graphics.OpenGL.EnableCap cap)
		{
			SilkGl.Context.Enable((Silk.NET.OpenGL.GLEnum)(int)cap);
		}

		public static void EnableVertexAttribArray(System.Int32 index)
		{
			SilkGl.Context.EnableVertexAttribArray((uint)index);
		}

		public static void End()
		{
			SilkGl.LegacyContext.End();
		}

		public static void FramebufferRenderbuffer(OpenTK.Graphics.OpenGL.FramebufferTarget target, OpenTK.Graphics.OpenGL.FramebufferAttachment attachment, OpenTK.Graphics.OpenGL.RenderbufferTarget renderbuffertarget, System.Int32 renderbuffer)
		{
			SilkGl.Context.FramebufferRenderbuffer((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)attachment, (Silk.NET.OpenGL.GLEnum)(int)renderbuffertarget, (uint)renderbuffer);
		}

		public static void FramebufferTexture2D(OpenTK.Graphics.OpenGL.FramebufferTarget target, OpenTK.Graphics.OpenGL.FramebufferAttachment attachment, OpenTK.Graphics.OpenGL.TextureTarget textarget, System.Int32 texture, System.Int32 level)
		{
			SilkGl.Context.FramebufferTexture2D((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)attachment, (Silk.NET.OpenGL.GLEnum)(int)textarget, (uint)texture, level);
		}

		public static System.Int32 GenBuffer()
		{
			return (System.Int32)SilkGl.Context.GenBuffer();
		}

		public static void GenerateMipmap(OpenTK.Graphics.OpenGL.GenerateMipmapTarget target)
		{
			SilkGl.Context.GenerateMipmap((Silk.NET.OpenGL.GLEnum)(int)target);
		}

		public static System.Int32 GenFramebuffer()
		{
			return (System.Int32)SilkGl.Context.GenFramebuffer();
		}

		public static System.Int32 GenTexture()
		{
			return (System.Int32)SilkGl.Context.GenTexture();
		}

		public static System.Int32 GetAttribLocation(System.Int32 program, System.String name)
		{
			return (System.Int32)SilkGl.Context.GetAttribLocation((uint)program, name);
		}

		public static OpenTK.Graphics.OpenGL.ErrorCode GetError()
		{
			return (OpenTK.Graphics.OpenGL.ErrorCode)SilkGl.Context.GetError();
		}

		public static System.String GetString(OpenTK.Graphics.OpenGL.StringName name)
		{
			return SilkGl.Context.GetStringS((Silk.NET.OpenGL.GLEnum)(int)name);
		}

		public static System.Int32 GetUniformBlockIndex(System.Int32 program, System.String uniformBlockName)
		{
			return (System.Int32)SilkGl.Context.GetUniformBlockIndex((uint)program, uniformBlockName);
		}

		public static System.Int32 GetUniformLocation(System.Int32 program, System.String name)
		{
			return (System.Int32)SilkGl.Context.GetUniformLocation((uint)program, name);
		}

		public static void Hint(OpenTK.Graphics.OpenGL.HintTarget target, OpenTK.Graphics.OpenGL.HintMode mode)
		{
			SilkGl.Context.Hint((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)mode);
		}

		public static void LineWidth(System.Single width)
		{
			SilkGl.LegacyContext.LineWidth(width);
		}

		public static void LinkProgram(System.Int32 program)
		{
			SilkGl.Context.LinkProgram((uint)program);
		}

		public static void LoadIdentity()
		{
			SilkGl.LegacyContext.LoadIdentity();
		}

		public static void MatrixMode(OpenTK.Graphics.OpenGL.MatrixMode mode)
		{
			SilkGl.LegacyContext.MatrixMode((Silk.NET.OpenGL.Legacy.GLEnum)(int)mode);
		}

		public static void Ortho(System.Double left, System.Double right, System.Double bottom, System.Double top, System.Double zNear, System.Double zFar)
		{
			SilkGl.LegacyContext.Ortho(left, right, bottom, top, zNear, zFar);
		}

		public static void PixelStore(OpenTK.Graphics.OpenGL.PixelStoreParameter pname, System.Single param)
		{
			SilkGl.Context.PixelStore((Silk.NET.OpenGL.GLEnum)(int)pname, param);
		}

		public static void PointSize(System.Single size)
		{
			SilkGl.LegacyContext.PointSize(size);
		}

		public static void PolygonMode(OpenTK.Graphics.OpenGL.MaterialFace face, OpenTK.Graphics.OpenGL.PolygonMode mode)
		{
			SilkGl.Context.PolygonMode((Silk.NET.OpenGL.GLEnum)(int)face, (Silk.NET.OpenGL.GLEnum)(int)mode);
		}

		public static void PopMatrix()
		{
			SilkGl.LegacyContext.PopMatrix();
		}

		public static void ProgramUniform1(System.Int32 program, System.Int32 location, System.Double v0)
		{
			SilkGl.Context.ProgramUniform1((uint)program, location, (float)v0);
		}

		public static void ProgramUniform2(System.Int32 program, System.Int32 location, System.Double v0, System.Double v1)
		{
			SilkGl.Context.ProgramUniform2((uint)program, location, (float)v0, (float)v1);
		}

		public static void ProgramUniform3(System.Int32 program, System.Int32 location, System.Double v0, System.Double v1, System.Double v2)
		{
			SilkGl.Context.ProgramUniform3((uint)program, location, (float)v0, (float)v1, (float)v2);
		}

		public static void ProgramUniform4(System.Int32 program, System.Int32 location, System.Double v0, System.Double v1, System.Double v2, System.Double v3)
		{
			SilkGl.Context.ProgramUniform4((uint)program, location, (float)v0, (float)v1, (float)v2, (float)v3);
		}

		public static void PushMatrix()
		{
			SilkGl.LegacyContext.PushMatrix();
		}

		public static void ReadBuffer(OpenTK.Graphics.OpenGL.ReadBufferMode src)
		{
			SilkGl.Context.ReadBuffer((Silk.NET.OpenGL.GLEnum)(int)src);
		}

		public static void RenderbufferStorage(OpenTK.Graphics.OpenGL.RenderbufferTarget target, OpenTK.Graphics.OpenGL.RenderbufferStorage internalformat, System.Int32 width, System.Int32 height)
		{
			SilkGl.Context.RenderbufferStorage((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)internalformat, (uint)width, (uint)height);
		}

		public static void TexCoord2(System.Double s, System.Double t)
		{
			SilkGl.LegacyContext.TexCoord2(s, t);
		}

		public static void TexParameter(OpenTK.Graphics.OpenGL.TextureTarget target, OpenTK.Graphics.OpenGL.TextureParameterName pname, System.Single param)
		{
			SilkGl.Context.TexParameter((Silk.NET.OpenGL.GLEnum)(int)target, (Silk.NET.OpenGL.GLEnum)(int)pname, param);
		}

		public static void Uniform1(System.Int32 location, System.Double x)
		{
			SilkGl.Context.Uniform1(location, x);
		}

		public static void UniformBlockBinding(System.Int32 program, System.Int32 uniformBlockIndex, System.Int32 uniformBlockBinding)
		{
			SilkGl.Context.UniformBlockBinding((uint)program, (uint)uniformBlockIndex, (uint)uniformBlockBinding);
		}

		public static void UseProgram(System.Int32 program)
		{
			SilkGl.Context.UseProgram((uint)program);
		}

		public static void Vertex2(System.Double x, System.Double y)
		{
			SilkGl.LegacyContext.Vertex2(x, y);
		}

		public static void VertexAttribIPointer(System.Int32 index, System.Int32 size, OpenTK.Graphics.OpenGL.VertexAttribIntegerType type, System.Int32 stride, System.IntPtr pointer)
		{
			SilkGl.Context.VertexAttribIPointer((uint)index, size, (Silk.NET.OpenGL.GLEnum)(int)type, (uint)stride, pointer);
		}

		public static void VertexAttribPointer(System.Int32 index, System.Int32 size, OpenTK.Graphics.OpenGL.VertexAttribPointerType type, System.Boolean normalized, System.Int32 stride, System.IntPtr pointer)
		{
			SilkGl.Context.VertexAttribPointer((uint)index, size, (Silk.NET.OpenGL.GLEnum)(int)type, normalized, (uint)stride, pointer);
		}

		public static void Viewport(System.Int32 x, System.Int32 y, System.Int32 width, System.Int32 height)
		{
			SilkGl.Context.Viewport(x, y, (uint)width, (uint)height);
		}

	}
}
