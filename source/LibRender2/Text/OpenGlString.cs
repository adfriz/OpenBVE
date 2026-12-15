using System;
using LibRender2.Shaders;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using LibRender2.SilkNet;
using OpenBveApi.Textures;
using Shader = LibRender2.Shaders.Shader;
using Silk.NET.OpenGL;
using Texture = OpenBveApi.Textures.Texture;

// Silk marks all GL 1.x immediate-mode entry points obsolete (on both bindings);
// the fallback string rendering below deliberately uses them via the Legacy
// binding on compatibility contexts, so CS0618 is noise in this file.
#pragma warning disable CS0618

namespace LibRender2.Text
{
	public class OpenGlString
	{
		private readonly BaseRenderer renderer;

		private readonly Shader Shader;

		/// <summary>
		/// GLUI draw state (Godot CanvasItem modulate + transform), mirroring
		/// Rectangle.UiModulate: set by GLContainer around each child's Draw, white /
		/// identity outside GLUI draws. The text program shares rectangle.vert, so the
		/// same pivot/rotation/scale uniforms transform glyph quads with their control.
		/// </summary>
		public Color128 UiModulate = Color128.White;
		public Vector2 UiRotate = new Vector2(1.0, 0.0);
		public Vector2 UiPivot;
		public Vector2 UiScale = Vector2.One;
		/// <summary>The exact accumulated CanvasItem affine (matrix columns + translation), mirroring Rectangle.UiMatCol0.</summary>
		public Vector2 UiMatCol0 = new Vector2(1.0, 0.0);
		public Vector2 UiMatCol1 = new Vector2(0.0, 1.0);
		public Vector2 UiOffset;

		/// <summary>Multiplies a colour by the current GLUI modulate.</summary>
		public Color128 ApplyUiModulate(Color128 color)
		{
			return new Color128(color.R * UiModulate.R, color.G * UiModulate.G, color.B * UiModulate.B, color.A * UiModulate.A);
		}

		/// <summary>Sets the GLUI text transform: rotation (radians, clockwise on screen) and scale around a global pixel pivot. Also sets the equivalent single-level affine.</summary>
		public void SetUiTransform(Vector2 pivot, float rotationRadians, Vector2 scale)
		{
			UiPivot = pivot;
			UiScale = scale;
			double cos = System.Math.Cos(rotationRadians), sin = System.Math.Sin(rotationRadians);
			UiRotate = new Vector2(cos, sin);
			var mat0 = new Vector2(cos * scale.X, sin * scale.X);
			var mat1 = new Vector2(-sin * scale.Y, cos * scale.Y);
			UiMatCol0 = mat0;
			UiMatCol1 = mat1;
			UiOffset = new Vector2(pivot.X - (mat0.X * pivot.X + mat1.X * pivot.Y), pivot.Y - (mat0.Y * pivot.X + mat1.Y * pivot.Y));
		}

		/// <summary>Sets the exact GLUI affine text transform (2x2 columns + translation, pixel space).</summary>
		public void SetUiAffine(Vector2 matCol0, Vector2 matCol1, Vector2 offset)
		{
			UiMatCol0 = matCol0;
			UiMatCol1 = matCol1;
			UiOffset = offset;
		}

		/// <summary>Restores identity GLUI draw state.</summary>
		public void ResetUiTransform()
		{
			UiModulate = Color128.White;
			UiRotate = new Vector2(1.0, 0.0);
			UiPivot = new Vector2(0.0, 0.0);
			UiScale = Vector2.One;
			UiMatCol0 = new Vector2(1.0, 0.0);
			UiMatCol1 = new Vector2(0.0, 1.0);
			UiOffset = new Vector2(0.0, 0.0);
		}

		internal OpenGlString(BaseRenderer renderer)
		{
			this.renderer = renderer;
			try
			{
				Shader = new Shader(renderer, "text", "rectangle", true);
			}
			catch (Exception e)
			{
				/*
				 * Previously this catch was empty, which left Shader null and turned the very
				 * next line into a NullReferenceException from deep inside renderer startup,
				 * hiding the actual cause. Report it and carry on without a text shader- the
				 * overlay is non-essential, so degrading is better than taking the renderer down.
				 * NOTE: renderer / currentHost may themselves be partially constructed here,
				 * so never dereference them blindly from inside the handler.
				 */
				try
				{
					renderer?.currentHost?.AddMessage(MessageType.Error, false,
						$"Initializing the text shader failed, on-screen text will be unavailable: {e.Message}");
				}
				catch
				{
					// Reporting must never take the renderer down
				}
				return;
			}

			if (renderer?.Screen == null)
			{
				return;
			}
			Matrix4D.CreateOrthographicOffCenter(0.0f, renderer.Screen.Width, renderer.Screen.Height, 0.0f, -1.0f, 1.0f, out Matrix4D ProjectionMatrix);
			if (Shader == null)
			{
				return;
			}
			Shader.Activate();
			Shader.SetCurrentProjectionMatrix(ProjectionMatrix);
			Shader.SetCurrentModelViewMatrix(Matrix4D.Identity);
		}

		public void Update()
		{
			if (Shader == null || renderer?.Screen == null)
			{
				return;
			}
			Update(new Vector2(renderer.Screen.Width, renderer.Screen.Height));
		}

		/// <summary>Rebuilds the shader projection for an explicit ortho size (hosts whose layout
		/// coordinates do not start at the Screen origin/size still point shaders at Screen).</summary>
		public void Update(Vector2 size)
		{
			if (Shader == null)
			{
				return;
			}
			Matrix4D.CreateOrthographicOffCenter(0.0f, (float)size.X, (float)size.Y, 0.0f, -1.0f, 1.0f, out Matrix4D ProjectionMatrix);
			Shader.Activate();
			Shader.SetCurrentProjectionMatrix(ProjectionMatrix);
		}


		/// <summary>Renders a string to the screen.</summary>
		/// <param name="font">The font to use.</param>
		/// <param name="text">The string to render.</param>
		/// <param name="location">The location.</param>
		/// <param name="alignment">The alignment.</param>
		/// <param name="color">The color.</param>
		/// <remarks>This function sets the OpenGL blend function to glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA).</remarks>
		public void Draw(OpenGlFont font, string text, Vector2 location, TextAlignment alignment, Color128 color)
		{
			if (text == null || font == null)
			{
				return;
			}
			color = ApplyUiModulate(color);
			/*
			 * Prepare the top-left coordinates for rendering, incorporating the
			 * orientation of the string in relation to the specified location.
			 * */
			double left;

			if ((alignment & TextAlignment.Left) == 0)
			{
				double width = 0;

				for (int i = 0; i < text.Length; i++)
				{
					i += font.GetCharacterData(text, i, out _, out OpenGlFontChar data) - 1;
					width += data.TypographicSize.X;
				}

				if ((alignment & TextAlignment.Right) != 0)
				{
					left = location.X - width;
				}
				else
				{
					left = location.X - width / 2;
				}
			}
			else
			{
				left = location.X;
			}

			double top;

			if ((alignment & TextAlignment.Top) == 0)
			{
				double height = 0;

				for (int i = 0; i < text.Length; i++)
				{
					i += font.GetCharacterData(text, i, out _, out OpenGlFontChar data) - 1;

					if (data.TypographicSize.Y > height)
					{
						height = data.TypographicSize.Y;
					}
				}

				if ((alignment & TextAlignment.Bottom) != 0)
				{
					top = location.Y - height;
				}
				else
				{
					top = location.Y - height / 2;
				}
			}
			else
			{
				top = location.Y;
			}

			if (Shader != null && renderer.currentHost.Application != HostApplication.TrainEditor2)
			{
				DrawWithShader(text, font, left, top, color);
			}
			else
			{
				DrawImmediate(text, font, left, top, color);
			}

		}

		private void DrawImmediate(string text, OpenGlFont font, double left, double top, Color128 color)
		{
			/*
			 * Render the string.
			 * Immediate mode (matrix stack, glBegin/glEnd, glColor) is legacy-only:
			 * Silk.NET.OpenGL.Legacy drives it over the same context (Phase 1).
			 * */
			GL coreGl = SilkGl.Context;
			Silk.NET.OpenGL.Legacy.GL gl = SilkGl.LegacyContext;
			if (coreGl == null || gl == null)
			{
				return;
			}
			coreGl.Enable(EnableCap.Texture2D);

			gl.MatrixMode(Silk.NET.OpenGL.Legacy.MatrixMode.Projection);
			gl.PushMatrix();
			unsafe
			{
				fixed (double* matrixPointer = &renderer.CurrentProjectionMatrix.Row0.X)
				{
					gl.LoadMatrix(matrixPointer);
				}
				gl.MatrixMode(Silk.NET.OpenGL.Legacy.MatrixMode.Modelview);
				gl.PushMatrix();
				fixed (double* matrixPointer = &renderer.CurrentViewMatrix.Row0.X)
				{
					gl.LoadMatrix(matrixPointer);
				}
			}
			

			for (int i = 0; i < text.Length; i++)
			{
				i += font.GetCharacterData(text, i, out Texture texture, out OpenGlFontChar data) - 1;

				if (renderer.currentHost.LoadTexture(ref texture, OpenGlTextureWrapMode.ClampClamp))
				{
					coreGl.BindTexture(TextureTarget.Texture2D, (uint)texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);

					double x = System.Math.Round(left - (data.PhysicalSize.X - data.TypographicSize.X) / 2);
					double y = System.Math.Round(top - (data.PhysicalSize.Y - data.TypographicSize.Y) / 2);

					/*
					 * In the first pass, mask off the background with pure black.
					 * */
					coreGl.BlendFunc(BlendingFactor.Zero, BlendingFactor.OneMinusSrcColor);
					gl.Begin(Silk.NET.OpenGL.Legacy.PrimitiveType.Quads);
					gl.Color4(color.A, color.A, color.A, 1.0f);
					gl.TexCoord2(data.TextureCoordinates.X, data.TextureCoordinates.Y);
					gl.Vertex2(x, y);
					gl.TexCoord2(data.TextureCoordinates.X + data.TextureCoordinates.Z, data.TextureCoordinates.Y);
					gl.Vertex2(x + data.PhysicalSize.X, y);
					gl.TexCoord2(data.TextureCoordinates.X + data.TextureCoordinates.Z, data.TextureCoordinates.Y + data.TextureCoordinates.W);
					gl.Vertex2(x + data.PhysicalSize.X, y + data.PhysicalSize.Y);
					gl.TexCoord2(data.TextureCoordinates.X, data.TextureCoordinates.Y + data.TextureCoordinates.W);
					gl.Vertex2(x, y + data.PhysicalSize.Y);
					gl.End();

					/*
					 * In the second pass, add the character onto the background.
					 * */
					coreGl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
					gl.Begin(Silk.NET.OpenGL.Legacy.PrimitiveType.Quads);
					gl.Color4(color.R, color.G, color.B, color.A);
					gl.TexCoord2(data.TextureCoordinates.X, data.TextureCoordinates.Y);
					gl.Vertex2(x, y);
					gl.TexCoord2(data.TextureCoordinates.X + data.TextureCoordinates.Z, data.TextureCoordinates.Y);
					gl.Vertex2(x + data.PhysicalSize.X, y);
					gl.TexCoord2(data.TextureCoordinates.X + data.TextureCoordinates.Z, data.TextureCoordinates.Y + data.TextureCoordinates.W);
					gl.Vertex2(x + data.PhysicalSize.X, y + data.PhysicalSize.Y);
					gl.TexCoord2(data.TextureCoordinates.X, data.TextureCoordinates.Y + data.TextureCoordinates.W);
					gl.Vertex2(x, y + data.PhysicalSize.Y);
					gl.End();
				}

				left += data.TypographicSize.X;
			}

			renderer.RestoreBlendFunc();
			coreGl.Disable(EnableCap.Texture2D);

			gl.PopMatrix();

			gl.MatrixMode(Silk.NET.OpenGL.Legacy.MatrixMode.Projection);
			gl.PopMatrix();
		}

		private void DrawWithShader(string text, OpenGlFont font, double left, double top, Color128 color)
		{
			Shader.Activate();
			renderer.CurrentShader = Shader;
			// The text program shares rectangle.frag, so the texture window must be reset
			// to the full glyph atlas; its uniform default is (0,0), which hides all text.
			Shader.SetTextureWindow(new Vector2(0f, 0f), new Vector2(1f, 1f));
			Shader.SetTransformAffine(UiMatCol0, UiMatCol1, UiOffset);

			/*
			 * In order to call GL.DrawArrays with procedural data within the shader,
			 * we first need to bind a dummy VAO
			 * If this is not done, it will generate an InvalidOperation error code
			 */
			renderer.dummyVao.Bind();

			for (int i = 0; i < text.Length; i++)
			{
				i += font.GetCharacterData(text, i, out Texture texture, out OpenGlFontChar data) - 1;
				if (renderer.currentHost.LoadTexture(ref texture, OpenGlTextureWrapMode.ClampClamp))
				{
					if (renderer.LastBoundTexture != texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp])
					{
						SilkGl.Context?.BindTexture(TextureTarget.Texture2D, (uint)texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp].Name);
						renderer.LastBoundTexture = texture.OpenGlTextures[(int)OpenGlTextureWrapMode.ClampClamp];
					}
					
					Shader.SetAtlasLocation(data.TextureCoordinates);
					double x = System.Math.Round(left - (data.PhysicalSize.X - data.TypographicSize.X) / 2);
					double y = System.Math.Round(top - (data.PhysicalSize.Y - data.TypographicSize.Y) / 2);

					/*
					 * In the first pass, mask off the background with pure black.
					 */
					SilkGl.Context?.BlendFunc(BlendingFactor.Zero, BlendingFactor.OneMinusSrcColor);
					Shader.SetColor(new Color128(color.A, color.A, color.A, 1.0f));
					Shader.SetPoint(new Vector2(x, y));
					Shader.SetSize(data.PhysicalSize);
					
					SilkGl.Context?.DrawArrays(PrimitiveType.TriangleStrip, 0, 6);
					SilkGl.Context?.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
					Shader.SetColor(color);
					SilkGl.Context?.DrawArrays(PrimitiveType.TriangleStrip, 0, 6);
				}
				left += data.TypographicSize.X;
			}
			renderer.RestoreBlendFunc();
		}

		/// <summary>Renders a string to the screen.</summary>
		/// <param name="font">The font to use.</param>
		/// <param name="text">The string to render.</param>
		/// <param name="location">The location.</param>
		/// <param name="alignment">The alignment.</param>
		/// <param name="color">The color.</param>
		/// <param name="shadow">Whether to draw a shadow.</param>
		/// <remarks>This function sets the OpenGL blend function to glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA).</remarks>
		public void Draw(OpenGlFont font, string text, Vector2 location, TextAlignment alignment, Color128 color, bool shadow)
		{
			if (shadow)
			{
				Draw(font, text, new Vector2(location.X - 1, location.Y + 1), alignment, new Color128(0.0f, 0.0f, 0.0f, 0.5f * color.A));
			}
			Draw(font, text, location, alignment, color);
		}
	}
}
