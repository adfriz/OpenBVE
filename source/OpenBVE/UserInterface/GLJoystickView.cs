using System;
using System.Collections.Generic;
using System.Linq;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Text;
using OpenBve.Input;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using OpenTK.Input;
using Vector2 = OpenBveApi.Math.Vector2;

namespace OpenBve {
	/// <summary>
	/// Live joystick/RailDriver visualisation for the GLUI controls page:
	/// device image, hats, axes and buttons with the current assignment
	/// highlighted. GL port of the former GDI pictureboxJoysticks painting;
	/// the host polls device state by invalidating this control on the
	/// form timer tick. Devices are drawn left-to-right and may overflow
	/// (same as the GDI original).
	/// </summary>
	internal sealed class GLJoystickView : GLControl {
		private static readonly Color128 DarkGoldenrod = new Color128(184 / 255f, 134 / 255f, 11 / 255f, 1f);
		private static readonly Color128 Firebrick = new Color128(178 / 255f, 34 / 255f, 34 / 255f, 1f);
		private static readonly Color128 RosyBrown = new Color128(188 / 255f, 143 / 255f, 143 / 255f, 1f);
		private static readonly Color128 Gold = new Color128(1f, 215 / 255f, 0f, 1f);
		private static readonly Color128 Black = new Color128(0f, 0f, 0f, 1f);

		/// <summary>Device images by kind, assigned by the host (may be null).</summary>
		public Texture JoystickTexture;
		public Texture RailDriverTexture;
		public Texture GamepadTexture;
		public Texture XboxTexture;
		public Texture ZukiTexture;

		/// <summary>Axis threshold ratio (0..1) from options; axes beyond it highlight.</summary>
		public double AxisThreshold;

		/// <summary>Assignment highlight: enumeration index of the highlighted device, or -1.</summary>
		public int HighlightDevice = -1;
		public JoystickComponent HighlightComponent = JoystickComponent.Invalid;
		public int HighlightElement = -1;
		public int HighlightDirection;
		public bool HighlightFullAxis;

		/// <summary>Whether the joystick section is enabled (mirrors the old groupbox state).</summary>
		public bool SectionEnabled = true;

		/// <summary>Raised with the device enumeration index when its Configure link is clicked.</summary>
		public EventHandler<int> ConfigureClicked;

		private readonly List<KeyValuePair<int, RectangleF>> configureLinks = new List<KeyValuePair<int, RectangleF>>();
		private readonly BaseRenderer renderer;

		private struct RectangleF {
			internal float X, Y, W, H;
			internal bool Contains(float x, float y) => x > X && x < X + W && y > Y && y < Y + H;
		}

		public GLJoystickView(BaseRenderer renderer) : base(renderer) {
			this.renderer = renderer;
			IsVisible = true;
		}

		public override void MouseDown(int x, int y) {
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			for (int i = 0; i < configureLinks.Count; i++) {
				if (configureLinks[i].Value.Contains(x, y)) {
					ConfigureClicked?.Invoke(this, configureLinks[i].Key);
					return;
				}
			}
		}

		private void Ring(float x, float y, float size, Color128 color) {
			// Filled circle with a 2px background-coloured inset gives a ring outline.
			renderer.Rectangle.DrawRounded(null, new Vector2(x, y), new Vector2(size, size), size / 2f, color);
			float inset = 2f;
			renderer.Rectangle.DrawRounded(null, new Vector2(x + inset, y + inset), new Vector2(size - 2f * inset, size - 2f * inset), (size - 2f * inset) / 2f, GLTheme.PanelBackground);
		}

		private void Border(float x, float y, float w, float h, Color128 color, float thickness = 2f) {
			renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(w, thickness), color);
			renderer.Rectangle.Draw(null, new Vector2(x, y + h - thickness), new Vector2(w, thickness), color);
			renderer.Rectangle.Draw(null, new Vector2(x, y), new Vector2(thickness, h), color);
			renderer.Rectangle.Draw(null, new Vector2(x + w - thickness, y), new Vector2(thickness, h), color);
		}

		private void CenteredText(string text, float cx, float cy, OpenGlFont font, Color128 color) {
			float tw = GLTextUtils.MeasureWidth(font, text);
			float th = (float)font.MeasureString(text).Y;
			renderer.OpenGlString.Draw(font, text, new Vector2(cx - tw / 2f, cy - th / 2f), TextAlignment.TopLeft, color);
		}

		public override void Draw() {
			if (!IsVisible) return;
			configureLinks.Clear();
			System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.InvariantCulture;
			float x = (float)GlobalLocation.X + 2f;
			float y = (float)GlobalLocation.Y + 2f;
			float threshold = (float)AxisThreshold;
			int count = Program.Joysticks.AttachedJoysticks.Count;
			for (int i = 0; i < count; i++) {
				Guid guid = Program.Joysticks.AttachedJoysticks.ElementAt(i).Key;
				AbstractJoystick joystick = Program.Joysticks.AttachedJoysticks[guid];
				joystick.Poll();
				Texture image = JoystickTexture;
				if (joystick is AbstractRailDriver && RailDriverTexture != null) image = RailDriverTexture;
				else if (joystick.Name.IndexOf("gamepad", StringComparison.InvariantCultureIgnoreCase) != -1 && GamepadTexture != null) image = GamepadTexture;
				else if (joystick.Name.IndexOf("xinput", StringComparison.InvariantCultureIgnoreCase) != -1 && XboxTexture != null) image = XboxTexture;
				else if (joystick.Name.IndexOf("mascon", StringComparison.InvariantCultureIgnoreCase) != -1 && ZukiTexture != null) image = ZukiTexture;
				float w, h;
				if (image != null) {
					w = image.Width;
					h = image.Height;
					if (h < 64.0f) h = 64.0f;
					renderer.Rectangle.Draw(image, new Vector2(x, y), new Vector2(image.Width, image.Height), Color128.White);
				} else {
					w = 64.0f; h = 64.0f;
					Border(x, y, w, h, GLTheme.ControlBorder, 1f);
				}

				// joystick number badge
				renderer.Rectangle.DrawRounded(null, new Vector2(x + w - 16f, y), new Vector2(16f, 16f), 8f, Gold);
				CenteredText((i + 1).ToString(culture), x + w - 8f, y + 8f, renderer.Fonts.SmallFont, Black);

				// joystick name + configure link
				renderer.OpenGlString.Draw(renderer.Fonts.NormalFont, joystick.Name, new Vector2(x + w + 8f, y), TextAlignment.TopLeft, GLTheme.Text);
				if (joystick.ConfigurationLink != ConfigurationLink.None) {
					float nameW = GLTextUtils.MeasureWidth(renderer.Fonts.NormalFont, joystick.Name);
					float cfgW = GLTextUtils.MeasureWidth(renderer.Fonts.SmallFont, "Configure");
					float cfgX = x + w + 8f + nameW - cfgW;
					float cfgY = y + (float)renderer.Fonts.SmallFont.MeasureString("Configure").Y + 2f;
					renderer.OpenGlString.Draw(renderer.Fonts.SmallFont, "Configure", new Vector2(cfgX, cfgY), TextAlignment.TopLeft, GLTheme.Accent);
					configureLinks.Add(new KeyValuePair<int, RectangleF>(i, new RectangleF { X = cfgX, Y = cfgY, W = cfgW, H = (float)renderer.Fonts.SmallFont.MeasureString("Configure").Y }));
				}

				if (OpenTK.Configuration.RunningOnSdl2) {
					// HACK: control configuration doesn't work in-form on SDL2 (same as GDI original).
					string error = Translations.GetInterfaceString(HostApplication.OpenBve, new[] { "errors", "controls_ingame" }).Replace("[platform]", "SDL2");
					renderer.OpenGlString.Draw(renderer.Fonts.NormalFont, error, new Vector2(x + w + 8f, y + 30f), TextAlignment.TopLeft, GLTheme.Text);
					return;
				}
				float m;
				if (SectionEnabled) {
					m = x;
					// hats row
					float u = x + w + 8f;
					float v = y + 24f;
					float g = h - 24f;
					for (int j = 0; j < joystick.HatCount(); j++) {
						bool selected = HighlightDevice == i && HighlightComponent == JoystickComponent.Hat && HighlightElement == j;
						Ring(u, v, g, selected ? Firebrick : DarkGoldenrod);
						CenteredText("H" + (j + 1).ToString(culture), u + g / 2f, v + g / 2f, renderer.Fonts.SmallFont, GLTheme.Text);
						JoystickHatState hat = joystick.GetHat(j);
						if (hat.Position != HatPosition.Centered) {
							double rx = 0.0, ry = 0.0;
							switch (hat.Position) {
								case HatPosition.Up: ry = -1.0; break;
								case HatPosition.Down: ry = 1.0; break;
								case HatPosition.Left: rx = -1.0; break;
								case HatPosition.Right: rx = 1.0; break;
								case HatPosition.UpLeft: rx = -1.0; ry = -1.0; break;
								case HatPosition.UpRight: rx = 1.0; ry = -1.0; break;
								case HatPosition.DownLeft: rx = -1.0; ry = 1.0; break;
								case HatPosition.DownRight: rx = 1.0; ry = 1.0; break;
							}
							double rt = rx * rx + ry * ry;
							rt = 1.0 / Math.Sqrt(rt);
							rx *= rt; ry *= rt;
							float dx = (float)(0.5 * rx * (g - 8.0));
							float dy = (float)(0.5 * ry * (g - 8.0));
							renderer.Rectangle.DrawRounded(null, new Vector2(u + 0.5f * g + dx - 4f, v + 0.5f * g + dy - 4f), new Vector2(8f, 8f), 4f, Color128.White);
							Border(u + 0.5f * g + dx - 4f, v + 0.5f * g + dy - 4f, 8f, 8f, Firebrick, 1f);
						}
						if (selected) {
							double rx = ((HatPosition)HighlightDirection & HatPosition.Left) != 0 ? -1.0 : ((HatPosition)HighlightDirection & HatPosition.Right) != 0 ? 1.0 : 0.0;
							double ry = ((HatPosition)HighlightDirection & HatPosition.Up) != 0 ? -1.0 : ((HatPosition)HighlightDirection & HatPosition.Down) != 0 ? 1.0 : 0.0;
							float dx = (float)(0.5 * rx * (g - 8.0));
							float dy = (float)(0.5 * ry * (g - 8.0));
							renderer.Rectangle.DrawRounded(null, new Vector2(u + 0.5f * g + dx - 2f, v + 0.5f * g + dy - 2f), new Vector2(4f, 4f), 2f, Firebrick);
						}
						u += g + 8f;
					}
					if (u > m) m = u;

					// axes + buttons row
					u = x;
					v = y + h + 8f;
					// Fixed visual height: the panel can be much taller than the
					// visualisation, and axes/buttons must not stretch with it.
					float axesH = Math.Max(0f, Math.Min(96f, (float)Size.Y - (v - (float)GlobalLocation.Y) - 2f));
					for (int j = 0; j < joystick.AxisCount(); j++) {
						float r = (float)joystick.GetAxis(j);
						float r0 = r < 0.0f ? r : 0.0f;
						float r1 = r > 0.0f ? r : 0.0f;
						var fill = Math.Abs((double)r) < threshold ? RosyBrown : Firebrick;
						renderer.Rectangle.Draw(null, new Vector2(u, v + 0.5f * axesH - 0.5f * r1 * axesH), new Vector2(16f, Math.Max(0f, 0.5f * axesH * (r1 - r0))), fill);
						bool selected = HighlightDevice == i && HighlightComponent == JoystickComponent.Axis && HighlightElement == j;
						if (selected) {
							if (HighlightDirection == -1 && !HighlightFullAxis) {
								Border(u, v, 16f, axesH, DarkGoldenrod);
								Border(u, v + 0.5f * axesH, 16f, 0.5f * axesH, Firebrick);
							} else if (HighlightDirection == 1 && !HighlightFullAxis) {
								Border(u, v, 16f, axesH, DarkGoldenrod);
								Border(u, v, 16f, 0.5f * axesH, Firebrick);
							} else {
								Border(u, v, 16f, axesH, Firebrick);
							}
						} else {
							Border(u, v, 16f, axesH, DarkGoldenrod);
						}
						renderer.Rectangle.Draw(null, new Vector2(u, v + (0.5f - 0.5f * threshold) * axesH), new Vector2(16f, 1f), DarkGoldenrod);
						renderer.Rectangle.Draw(null, new Vector2(u, v + (0.5f + 0.5f * threshold) * axesH), new Vector2(16f, 1f), DarkGoldenrod);
						float labelW = GLTextUtils.MeasureWidth(renderer.Fonts.SmallFont, "A" + (j + 1).ToString(culture));
						renderer.OpenGlString.Draw(renderer.Fonts.SmallFont, "A" + (j + 1).ToString(culture), new Vector2(u + 8f - labelW / 2f, v + axesH - renderer.Fonts.SmallFont.MeasureString("A1").Y - 2f), TextAlignment.TopLeft, GLTheme.Text);
						u += 24f;
					}

					float btnG = Math.Max(0f, Math.Min(56f, 0.5f * ((float)Size.Y - (v - (float)GlobalLocation.Y) - 10f)));
					for (int j = 0; j < joystick.ButtonCount(); j++) {
						bool pressed = joystick.GetButton(j) != 0;
						float dv = (j & 1) * (btnG + 8f);
						if (pressed) {
							renderer.Rectangle.Draw(null, new Vector2(u, v + dv), new Vector2(btnG, btnG), Firebrick);
						}
						if (HighlightDevice == i && HighlightComponent == JoystickComponent.Button && HighlightElement == j) {
							Border(u, v + dv, btnG, btnG, Firebrick);
						} else {
							Border(u, v + dv, btnG, btnG, DarkGoldenrod);
						}
						CenteredText("B" + (j + 1).ToString(culture), u + btnG / 2f, v + dv + btnG / 2f, renderer.Fonts.SmallFont, GLTheme.Text);
						if ((j & 1) != 0 || j == joystick.ButtonCount() - 1) u += btnG + 8f;
					}
					if (u > m) m = u;
				} else {
					m = x + w + 64f;
				}
				x = m + 8f;
			}
		}
	}
}
