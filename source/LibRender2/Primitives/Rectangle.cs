//Simplified BSD License (BSD-2-Clause)
//
//Copyright (c) 2022, The OpenBVE Project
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

using LibRender2.Shaders;
using LibRender2.SilkNet;
using OpenBveApi.Colors;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace LibRender2.Primitives
{
	public class Rectangle
	{
		/// <summary>Holds a reference to the base renderer</summary>
		private readonly BaseRenderer renderer;
		/// <summary>If using GL3, the shader to draw the rectangle with</summary>
		private readonly Shader Shader;

		/// <summary>
		/// GLUI draw state (Godot CanvasItem modulate + transform): set by GLContainer
		/// around each child's Draw and restored afterwards, so every leaf draw in the
		/// subtree inherits its ancestors' modulate/rotation/scale exactly like Godot.
		/// Identity (white / cos=1,sin=0 / scale 1) outside GLUI container draws, which
		/// leaves all non-GLUI rectangle users untouched.
		/// </summary>
		public Color128 UiModulate = Color128.White;
		public Vector2 UiRotate = new Vector2(1.0, 0.0);
		public Vector2 UiPivot;
		public Vector2 UiScale = Vector2.One;
		/// <summary>The exact accumulated CanvasItem affine (matrix columns + translation) the vertex shader applies; identity outside GLUI draws. Set from <see cref="SetUiAffine"/> (the legacy pivot/rotate/scale fields above are kept in sync by <see cref="SetUiTransform"/> for single-level transforms).</summary>
		public Vector2 UiMatCol0 = new Vector2(1.0, 0.0);
		public Vector2 UiMatCol1 = new Vector2(0.0, 1.0);
		public Vector2 UiOffset;

		/// <summary>Multiplies a colour by the current GLUI modulate.</summary>
		public Color128 ApplyUiModulate(Color128 color)
		{
			return new Color128(color.R * UiModulate.R, color.G * UiModulate.G, color.B * UiModulate.B, color.A * UiModulate.A);
		}

		/// <summary>Multiplies a nullable colour by the current GLUI modulate (null = white, as before).</summary>
		public Color128 ApplyUiModulate(Color128? color) => ApplyUiModulate(color ?? Color128.White);

		/// <summary>Sets the GLUI draw transform: rotation (radians, clockwise on screen) and scale around a global pixel pivot. Also sets the equivalent single-level affine.</summary>
		public void SetUiTransform(Vector2 pivot, float rotationRadians, Vector2 scale)
		{
			UiPivot = pivot;
			UiScale = scale;
			double cos = System.Math.Cos(rotationRadians);
			double sin = System.Math.Sin(rotationRadians);
			UiRotate = new Vector2(cos, sin);
			var mat0 = new Vector2(cos * scale.X, sin * scale.X);
			var mat1 = new Vector2(-sin * scale.Y, cos * scale.Y);
			UiMatCol0 = mat0;
			UiMatCol1 = mat1;
			UiOffset = new Vector2(pivot.X - (mat0.X * pivot.X + mat1.X * pivot.Y), pivot.Y - (mat0.Y * pivot.X + mat1.Y * pivot.Y));
		}

		/// <summary>Sets the exact GLUI affine draw transform (2x2 columns + translation, pixel space), e.g. a nested CanvasItem composition with shear.</summary>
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

		/// <summary>Parameterless ctor for recording/test subclasses (the GLUI draw-state fields still initialise; the shader remains null so base draws no-op).</summary>
		protected Rectangle()
		{
		}

		internal Rectangle(BaseRenderer renderer)
		{
			this.renderer = renderer;
			try
			{
				Shader = new Shader(renderer, "rectangle", "rectangle", true);
            }
			catch
			{
				//
			}

			Matrix4D.CreateOrthographicOffCenter(0.0f, renderer.Screen.Width, renderer.Screen.Height, 0.0f, -1.0f, 1.0f, out Matrix4D ProjectionMatrix);
			// A failed shader compile leaves Shader null (caught above); every draw path
			// already no-ops on a null Shader, so guard here too instead of taking the
			// whole renderer down with an NRE that hides the real compile error.
			if (Shader != null)
			{
				Shader.Activate();
				Shader.SetCurrentProjectionMatrix(ProjectionMatrix);
				Shader.SetCurrentModelViewMatrix(Matrix4D.Identity);
				// Identity affine up front: the vertex shader's default (0) matrix would collapse quads.
				Shader.SetTransformAffine(UiMatCol0, UiMatCol1, UiOffset);
			}
		}

		public void Update()
		{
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

		/// <summary>Draws a simple 2D rectangle using two-pass alpha blending.</summary>
		/// <param name="texture">The texture, or a null reference.</param>
		/// <param name="point">The top-left coordinates in pixels.</param>
		/// <param name="size">The size in pixels.</param>
		/// <param name="color">The color, or a null reference.</param>
		/// <param name="textureCoordinates">The texture coordinates to be applied</param>
		/// <param name="wrapMode">A wrap mode if overriding that of the texture</param>
		public void DrawAlpha(Texture texture, Vector2 point, Vector2 size, Color128? color = null, Vector2? textureCoordinates = null, OpenGlTextureWrapMode? wrapMode = null)
		{
			renderer.UnsetBlendFunc();
			renderer.SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Equal, 1.0f);
			SilkGl.Context?.DepthMask(true);
			Draw(texture, point, size, color, textureCoordinates, wrapMode);
			renderer.SetBlendFunc();
			renderer.SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Less, 1.0f);
			SilkGl.Context?.DepthMask(false);
			Draw(texture, point, size, color, textureCoordinates, wrapMode);
			renderer.SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Equal, 1.0f);
		}

		/// <summary>Draws a simple 2D rectangle using two-pass alpha blending, using the texture size.</summary>
		/// <param name="texture">The texture, or a null reference.</param>
		/// <param name="point">The top-left coordinates in pixels.</param>
		/// <param name="color">The color, or a null reference.</param>
		/// <param name="textureCoordinates">The texture coordinates to be applied</param>
		public void DrawAlpha(Texture texture, Vector2 point, Color128? color = null, Vector2? textureCoordinates = null)
		{
			if (texture == null)
			{
				return;
			}
			renderer.UnsetBlendFunc();
			renderer.SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Equal, 1.0f);
			SilkGl.Context?.DepthMask(true);
			Draw(texture, point, texture.Size, color, textureCoordinates);
			renderer.SetBlendFunc();
			renderer.SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Less, 1.0f);
			SilkGl.Context?.DepthMask(false);
			Draw(texture, point, texture.Size, color, textureCoordinates);
			renderer.SetAlphaFunc(Silk.NET.OpenGL.AlphaFunction.Equal, 1.0f);
		}

		/// <summary>Draws a simple 2D rectangle.</summary>
		/// <param name="texture">The texture, or a null reference.</param>
		/// <param name="point">The top-left coordinates in pixels.</param>
		/// <param name="size">The size in pixels.</param>
		/// <param name="color">The color, or a null reference.</param>
		/// <param name="textureCoordinates">The texture coordinates to be applied</param>
		/// <param name="wrapMode">A wrap mode if overriding that of the texture</param>
		public virtual void Draw(Texture texture, Vector2 point, Vector2 size, Color128? color = null, Vector2? textureCoordinates = null, OpenGlTextureWrapMode? wrapMode = null)
		{
			if (textureCoordinates == null)
			{
				DrawWithShader(texture, point, size, color, Vector2.One, wrapMode);
			}
			else
			{
				DrawWithShader(texture, point, size, color, (Vector2)textureCoordinates, wrapMode);
			}
		}

		/// <summary>Draws a simple 2D rectangle, using the texture size.</summary>
		/// <param name="texture">The texture, or a null reference.</param>
		/// <param name="point">The top-left coordinates in pixels.</param>
		/// <param name="color">The color, or a null reference.</param>
		/// <param name="textureCoordinates">The texture coordinates to be applied</param>
		public void Draw(Texture texture, Vector2 point, Color128? color = null, Vector2? textureCoordinates = null)
		{
			if (texture == null)
			{
				return;
			}
			if (Shader != null)
			{
				if (textureCoordinates == null)
				{
					DrawWithShader(texture, point, texture.Size, color, Vector2.One);
				}
				else
				{
					DrawWithShader(texture, point, texture.Size, color, (Vector2)textureCoordinates);
				}
			}
		}

		/// <summary>Draws a 2D rectangle with rounded corners.</summary>
		/// <param name="texture">The texture, or a null reference.</param>
		/// <param name="point">The top-left coordinates in pixels.</param>
		/// <param name="size">The size in pixels.</param>
		/// <param name="radius">The corner radius in pixels (clamped to half the smallest side).</param>
		/// <param name="color">The color, or a null reference.</param>
		/// <param name="textureCoordinates">The texture coordinates to be applied</param>
		/// <param name="wrapMode">A wrap mode if overriding that of the texture</param>
		public virtual void DrawRounded(Texture texture, Vector2 point, Vector2 size, float radius, Color128? color = null, Vector2? textureCoordinates = null, OpenGlTextureWrapMode? wrapMode = null)
		{
			DrawRoundedCorners(texture, point, size, radius, new Vector4(1.0, 1.0, 1.0, 1.0), color, textureCoordinates, wrapMode);
		}

		/// <summary>Draws a 2D rectangle with selected rounded corners.</summary>
		/// <param name="texture">The texture, or a null reference.</param>
		/// <param name="point">The top-left coordinates in pixels.</param>
		/// <param name="size">The size in pixels.</param>
		/// <param name="radius">The corner radius in pixels (clamped to half the smallest side).</param>
		/// <param name="corners">Per-corner mask (x=TL y=TR z=BR w=BL, 1=round 0=square).</param>
		/// <param name="color">The color, or a null reference.</param>
		/// <param name="textureCoordinates">The texture coordinates to be applied</param>
		/// <param name="wrapMode">A wrap mode if overriding that of the texture</param>
		public void DrawRoundedCorners(Texture texture, Vector2 point, Vector2 size, float radius, Vector4 corners, Color128? color = null, Vector2? textureCoordinates = null, OpenGlTextureWrapMode? wrapMode = null)
		{
			if (radius <= 0.5f || Shader == null)
			{
				Draw(texture, point, size, color, textureCoordinates, wrapMode);
				return;
			}
			Shader.Activate();
			Shader.SetRadius(radius);
			Shader.SetCorners(corners);
			Draw(texture, point, size, color, textureCoordinates, wrapMode);
			Shader.SetRadius(0f);
			Shader.SetCorners(Vector4.Zero);
		}

		/// <summary>Draws a rectangle from a raw OpenGL texture name, bypassing the texture manager.</summary>
		public void DrawRaw(int textureName, Vector2 point, Vector2 size, float radius, Color128 color,
			Vector2? textureOffset = null, Vector2? textureScale = null)
		{
			if (Shader == null || textureName == 0) return;
			Shader.Activate();
			// Bind explicitly to unit 0 and point the sampler at it. Other subsystems use
			// direct state access and can leave the legacy active unit somewhere else.
			SilkGl.Context?.ActiveTexture(Silk.NET.OpenGL.TextureUnit.Texture0);
			Shader.SetTexture(0);
			SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)textureName);
			renderer.LastBoundTexture = null;
			Color128 effectiveColor = ApplyUiModulate(color);
			Shader.SetColor(effectiveColor);
			Shader.SetPoint(point);
			Shader.SetSize(size);
			Shader.SetTransformAffine(UiMatCol0, UiMatCol1, UiOffset);
			Shader.SetCoordinates(Vector2.One);
			Shader.SetTextureWindow(textureOffset ?? new Vector2(0f, 0f), textureScale ?? Vector2.One);
			Shader.SetGradient(effectiveColor, new Vector2(0f, 0f));
			Shader.SetBorder(new Color128(0f, 0f, 0f, 0f), 0f);
			Shader.SetShadow(new Color128(0f, 0f, 0f, 0f), 0f, 0f, 0f, 0f, 0f, false);
			if (radius > 0.5f)
			{
				Shader.SetRadius(radius);
				Shader.SetCorners(new Vector4(1f, 1f, 1f, 1f));
			}
			else
			{
				Shader.SetRadius(0f);
			}
			renderer.dummyVao.Bind();
			SilkGl.Context?.DrawArrays(Silk.NET.OpenGL.PrimitiveType.TriangleStrip, 0, 6);
			if (radius > 0.5f)
			{
				Shader.SetRadius(0f);
				Shader.SetCorners(new Vector4(0f, 0f, 0f, 0f));
			}
		}

		/// <summary>Draws a themed panel with a gradient fill and an inner SDF border.</summary>
		public virtual void DrawStyled(Texture texture, Vector2 point, Vector2 size, float radius, Color128 color,
			Color128 gradientColor, Vector2 gradientDir, Color128 borderColor, float borderWidth)
		{
			if (Shader == null) return;
			if (radius > 0.5f)
			{
				Shader.Activate();
				Shader.SetRadius(radius);
				Shader.SetCorners(new Vector4(1f, 1f, 1f, 1f));
				DrawWithShader(texture, point, size, color, Vector2.One, null,
					gradientColor, gradientDir, borderColor, borderWidth);
				Shader.SetRadius(0f);
				Shader.SetCorners(Vector4.Zero);
			}
			else
			{
				DrawWithShader(texture, point, size, color, Vector2.One, null,
					gradientColor, gradientDir, borderColor, borderWidth);
			}
		}

		/// <summary>Draws a soft, rounded shadow behind the given rect.</summary>
		public void DrawShadow(Vector2 point, Vector2 size, float radius, Color128 color,
			float offsetX, float offsetY, float softness, float intensity)
		{
			if (Shader == null || intensity <= 0f || softness <= 0f) return;
			float pad = softness + 2f;
			Vector2 shadowPoint = new Vector2(point.X + offsetX - pad, point.Y + offsetY - pad);
			Vector2 shadowSize = new Vector2(size.X + pad * 2f, size.Y + pad * 2f);
			Shader.Activate();
			if (radius > 0.5f)
			{
				Shader.SetRadius(radius);
				Shader.SetCorners(new Vector4(1f, 1f, 1f, 1f));
			}
			DrawWithShader(null, shadowPoint, shadowSize, color, Vector2.One, null,
				null, new Vector2(0f, 0f), null, 0f, color, offsetX, offsetY, softness, intensity, pad, true);
			if (radius > 0.5f)
			{
				Shader.SetRadius(0f);
				Shader.SetCorners(Vector4.Zero);
			}
		}

		private void DrawWithShader(Texture texture, Vector2 point, Vector2 size, Color128? color, Vector2 coordinates,
			OpenGlTextureWrapMode? wrapMode = null, Color128? gradientColor = null, Vector2? gradientDir = null,
			Color128? borderColor = null, float borderWidth = 0f, Color128? shadowColor = null,
			float shadowOffsetX = 0f, float shadowOffsetY = 0f, float shadowSoftness = 0f,
			float shadowIntensity = 0f, float shadowInset = 0f, bool shadowMode = false)
		{
			if (Shader == null) return;
			Shader.Activate();
			if (wrapMode == null)
			{
				wrapMode = OpenGlTextureWrapMode.ClampClamp;
			}

			if (texture != null && renderer.currentHost.LoadTexture(ref texture, (OpenGlTextureWrapMode)wrapMode))
			{
				if (renderer.LastBoundTexture != texture.OpenGlTextures[(int)wrapMode])
				{
					SilkGl.Context?.BindTexture(Silk.NET.OpenGL.TextureTarget.Texture2D, (uint)texture.OpenGlTextures[(int)wrapMode].Name);
					renderer.LastBoundTexture = texture.OpenGlTextures[(int)wrapMode];
				}
			}
			else
			{
				Shader.DisableTexturing();
			}
			
			Color128 effectiveColor = ApplyUiModulate(color);
			Shader.SetColor(effectiveColor);
			Shader.SetPoint(point);
			Shader.SetSize(size);
			Shader.SetTransformAffine(UiMatCol0, UiMatCol1, UiOffset);
			Shader.SetCoordinates(coordinates);
			// Reset any sub-rect window left by a raw backdrop draw.
			Shader.SetTextureWindow(new Vector2(0f, 0f), Vector2.One);
			// Style uniforms are program state, so always set every one of them: a styled
			// draw must never leak its gradient/border/shadow into the next plain rectangle.
			Shader.SetGradient(gradientColor.HasValue ? ApplyUiModulate(gradientColor.Value) : effectiveColor, gradientDir ?? new Vector2(0f, 0f));
			Shader.SetBorder(borderColor.HasValue ? ApplyUiModulate(borderColor.Value) : new Color128(0f, 0f, 0f, 0f), borderWidth);
			Shader.SetShadow(shadowColor.HasValue ? ApplyUiModulate(shadowColor.Value) : new Color128(0f, 0f, 0f, 0f), shadowOffsetX, shadowOffsetY,
				shadowSoftness, shadowIntensity, shadowInset, shadowMode);
			/*
			 * In order to call GL.DrawArrays with procedural data within the shader,
			 * we first need to bind a dummy VAO
			 * If this is not done, it will generate an InvalidOperation error code
			 */
			renderer.dummyVao.Bind();
			SilkGl.Context?.DrawArrays(Silk.NET.OpenGL.PrimitiveType.TriangleStrip, 0, 6);
		}
	}
}
