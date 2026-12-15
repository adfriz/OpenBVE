using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using LibRender2;
using LibRender2.Primitives;
using OpenBveApi.Colors;
using Silk.NET.Windowing;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve
{
	/// <summary>
	/// Hidden live-render self-test (`--glui-render-test[=path.png]`): creates the real
	/// launcher window + shared renderer, draws a GLUI tree exercising modulate chains,
	/// pivot rotation and scaling, reads the framebuffer back, saves a PNG screenshot and
	/// pixel-checks the result (written next to the PNG as .result.txt). This is the live
	/// counterpart of the headless recording-renderer harness checks: it proves the
	/// rotated/modulated pixels actually land where Godot's transform model puts them.
	/// Exit code 0 = all pixel checks passed.
	/// </summary>
	internal static class GLRenderSelfTest
	{
		internal static bool IsRequested(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg == "--glui-render-test" || arg.StartsWith("--glui-render-test=", StringComparison.Ordinal)) return true;
			}
			return false;
		}

		private static string OutputPath(string[] args)
		{
			foreach (string arg in args)
			{
				if (arg.StartsWith("--glui-render-test=", StringComparison.Ordinal))
				{
					string path = arg.Substring("--glui-render-test=".Length);
					if (!string.IsNullOrEmpty(path)) return path;
				}
			}
			return Path.Combine(Directory.GetCurrentDirectory(), "glui-render-test.png");
		}

		internal static void Run(string[] args)
		{
			string pngPath = OutputPath(args);
			string resultPath = Path.ChangeExtension(pngPath, null) + ".result.txt";
			var results = new List<string>();
			int failures = 0;
			// Incremental writes: if the live GL path ever hangs, the result file shows exactly how far it got.
			void WriteResults()
			{
				try
				{
					string directory = Path.GetDirectoryName(Path.GetFullPath(resultPath));
					if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
					File.WriteAllLines(resultPath, results.ToArray());
				}
				catch { }
			}
			void Check(bool ok, string name)
			{
				results.Add((ok ? "PASS " : "FAIL ") + name);
				if (!ok) failures++;
				WriteResults();
			}

			IWindow window = GLPageHost.CreateLauncherWindow(800, 600);
			try
			{
				window.IsVisible = true;
				window.MakeCurrent();
				GLPageHost.SuppressFailureDialog = true;
				GLPageHost.InitializeShared();
				BaseRenderer renderer = GLPageHost.SharedRenderer;
				if (renderer == null)
				{
					Check(false, "shared renderer initialised");
					throw new InvalidOperationException("GLPageHost renderer unavailable (see log).");
				}
				Check(true, "shared renderer initialised");
				if (renderer.Rectangle == null || renderer.OpenGlString == null)
				{
					Check(false, "rectangle/text shaders available (shader compile failed - see log)");
					throw new InvalidOperationException("Rectangle/OpenGlString unavailable: shader compilation failed (see Settings log).");
				}
				Check(true, "rectangle/text shaders available");

				// Full-window layout for the test (the launcher Screen reserves the sidebar strip).
				Vector2 scale = renderer.ScaleFactor;
				float sx = Math.Max(0.1f, (float)scale.X);
				int fbW = Math.Max(1, window.Size.X);
				int fbH = Math.Max(1, window.Size.Y);
				renderer.Screen.Width = (int)(fbW * sx);
				renderer.Screen.Height = (int)(fbH * sx);
				renderer.Rectangle.Update();
				renderer.OpenGlString.Update();
				LibRender2.SilkNet.SilkGl.Context?.Viewport(0, 0, (uint)fbW, (uint)fbH);

				double W = renderer.Screen.Width;
				double H = renderer.Screen.Height;
				var root = new GLAnchorRoot(renderer);

				var modulated = new GLColorRect(renderer, Color128.White)
				{
					Location = new Vector2(W * 0.10, H * 0.15),
					Size = new Vector2(W * 0.15, H * 0.10),
					Modulate = new Color128(1f, 0f, 0f, 1f)
				};
				root.AddChild(modulated);

				var rotated = new GLColorRect(renderer, Color128.White)
				{
					Location = new Vector2(W * 0.40, H * 0.35),
					Size = new Vector2(W * 0.20, H * 0.06),
					PivotOffset = new Vector2(W * 0.10, H * 0.03),
					RotationDegrees = 45f
				};
				root.AddChild(rotated);

				var scaled = new GLColorRect(renderer, Color128.White)
				{
					Location = new Vector2(W * 0.70, H * 0.15),
					Size = new Vector2(W * 0.10, H * 0.08),
					PivotOffset = new Vector2(W * 0.05, H * 0.04),
					Scale = new Vector2(2.0, 2.0)
				};
				root.AddChild(scaled);

				var chainParent = new GLHBoxContainer(renderer)
				{
					Location = new Vector2(W * 0.10, H * 0.82),
					Size = new Vector2(W * 0.20, H * 0.08),
					Modulate = new Color128(1f, 0f, 0f, 0.5f)
				};
				var chainChild = new GLColorRect(renderer, Color128.White) { CustomMinimumSize = new Vector2(W * 0.10, H * 0.05) };
				chainParent.AddChild(chainChild);
				root.AddChild(chainParent);

				var label = new GLLabel(renderer)
				{
					Text = "GLUI",
					Location = new Vector2(W * 0.10, H * 0.60),
					Size = new Vector2(W * 0.20, H * 0.08),
					TextColor = Color128.White,
					Modulate = new Color128(0f, 1f, 0f, 1f)
				};
				root.AddChild(label);

				for (int frame = 0; frame < 5; frame++)
				{
					window.DoEvents();
					LibRender2.SilkNet.SilkGl.Context?.ClearColor(0f, 0f, 0f, 1f);
					LibRender2.SilkNet.SilkGl.Context?.Clear(Silk.NET.OpenGL.ClearBufferMask.ColorBufferBit | Silk.NET.OpenGL.ClearBufferMask.DepthBufferBit);
					root.PerformLayout();
					root.Draw();
					window.GLContext.SwapBuffers();
				}

				Check(true, "frames rendered (5x Draw+SwapBuffers)");
				byte[] pixels = new byte[checked(fbW * fbH * 4)];
				unsafe
				{
					fixed (byte* pin = pixels)
					{
						LibRender2.SilkNet.SilkGl.Context?.ReadPixels(0, 0, (uint)fbW, (uint)fbH, (Silk.NET.OpenGL.GLEnum)(int)Silk.NET.OpenGL.PixelFormat.Rgba, (Silk.NET.OpenGL.GLEnum)(int)Silk.NET.OpenGL.PixelType.UnsignedByte, pin);
					}
				}

				// Layout units -> framebuffer pixels (y flips: framebuffer origin is bottom-left).
				int[] Sample(double layoutX, double layoutY)
				{
					int fx = Math.Min(fbW - 1, Math.Max(0, (int)(layoutX / sx)));
					int fy = Math.Min(fbH - 1, Math.Max(0, (int)(layoutY / sx)));
					int row = fbH - 1 - fy;
					int offset = (row * fbW + fx) * 4;
					return new[] { (int)pixels[offset], (int)pixels[offset + 1], (int)pixels[offset + 2], (int)pixels[offset + 3] };
				}
				bool IsDark(int[] p) => p[0] < 40 && p[1] < 40 && p[2] < 40;
				bool IsWhite(int[] p) => p[0] > 200 && p[1] > 200 && p[2] > 200;

				int[] a = Sample(W * 0.175, H * 0.20);
				Check(a[0] > 200 && a[1] < 60 && a[2] < 60, "modulated rect is red (r=" + a[0] + " g=" + a[1] + " b=" + a[2] + ")");

				double cx = W * 0.50, cy = H * 0.38;
				int[] center = Sample(cx, cy);
				Check(IsWhite(center), "rotated rect centre is white");
				double diag = W * 0.06;
				int[] onBar = Sample(cx + diag * 0.7071, cy + diag * 0.7071);
				Check(IsWhite(onBar), "rotated bar extends down-right along 45deg (r=" + onBar[0] + ")");
				int[] corner = Sample(W * 0.41, H * 0.36);
				Check(IsDark(corner), "unrotated corner is empty after 45deg rotation (r=" + corner[0] + " g=" + corner[1] + ")");

				int[] scaledOutside = Sample(W * 0.84, H * 0.19);
				Check(IsWhite(scaledOutside), "scaled rect covers x=0.84W (outside unscaled 0.80W edge)");

				int[] chain = Sample(W * 0.15, H * 0.86);
				Check(chain[0] > 80 && chain[0] < 190 && chain[1] < 40, "ancestor modulate chain dark red (r=" + chain[0] + " g=" + chain[1] + ")");

				bool foundGreenText = false;
				for (double ly = H * 0.60; ly < H * 0.68 && !foundGreenText; ly += H * 0.004)
				{
					for (double lx = W * 0.10; lx < W * 0.30; lx += W * 0.002)
					{
						int[] p = Sample(lx, ly);
						if (p[1] > 120 && p[0] < 110 && p[2] < 110) { foundGreenText = true; break; }
					}
				}
				Check(foundGreenText, "label drawn green through modulate");

				using (var bitmap = new SkiaSharp.SKBitmap(fbW, fbH, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul))
				{
					// NOTE: SKBitmap.Pixels writes are silently lost in SkiaSharp 4.x; write via the pixmap span.
					using (SkiaSharp.SKPixmap pixmap = bitmap.PeekPixels())
					{
						Span<byte> dest = pixmap.GetPixelSpan();
						for (int y = 0; y < fbH; y++)
						{
							int row = fbH - 1 - y;
							for (int x = 0; x < fbW; x++)
							{
								int src = (row * fbW + x) * 4;
								int dst = (y * fbW + x) * 4;
								dest[dst] = pixels[src + 2];
								dest[dst + 1] = pixels[src + 1];
								dest[dst + 2] = pixels[src];
								dest[dst + 3] = pixels[src + 3];
							}
						}
					}
					string directory = Path.GetDirectoryName(Path.GetFullPath(pngPath));
					if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
					using (SkiaSharp.SKData data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100))
					using (FileStream fs = File.Create(pngPath)) {
						data.SaveTo(fs);
					}
				}
				results.Add("PNG " + pngPath + " (" + fbW + "x" + fbH + ", scale " + sx + ")");
			}
			catch (Exception ex)
			{
				Check(false, "exception: " + ex.Message);
				results.Add(ex.ToString());
			}
			finally
			{
				try { ((System.IDisposable)window)?.Dispose(); } catch { }
			}

			results.Add(failures == 0 ? "RESULT PASS" : "RESULT FAIL (" + failures + " failures)");
			WriteResults();
			foreach (string line in results) Console.WriteLine(line);
			// Force exit: Silk input/window threads can outlive Main's return after Dispose.
			Environment.Exit(failures == 0 ? 0 : 1);
		}
	}
}
