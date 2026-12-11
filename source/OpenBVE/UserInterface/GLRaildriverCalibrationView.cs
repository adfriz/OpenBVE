using System;
using System.Drawing;
using LibRender2;
using LibRender2.Primitives;
using LibRender2.Text;
using OpenBve.Input;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Hosts;
using OpenBveApi.Interface;
using OpenBveApi.Math;
using OpenBveApi.Textures;

namespace OpenBve {
	/// <summary>
	/// RailDriver calibration wizard (GL port of the former
	/// formRaildriverCalibration): stage instructions over the annotated
	/// device image, Back/Next stepping through min/max capture per axis.
	/// Stage logic is ported 1:1, including the close-time calibration
	/// normalisation the old FormClosing handler applied.
	/// </summary>
	internal sealed class GLRaildriverCalibrationView : GLContainer {
		private readonly BaseRenderer renderer;
		private readonly Func<Image, Texture> textureProvider;
		private readonly GLTextureRect imageRect;
		private readonly GLButton previousButton;
		private readonly GLButton nextButton;
		private readonly GLButton closeButton;

		private readonly Bitmap main;
		private Bitmap modified;
		private int calibrationStage;
		private bool closedRaised;

		private Vector2 panelLocation;
		private Vector2 panelSize;
		private string instructionText = string.Empty;
		private string wrappedInstruction = string.Empty;
		private string wrappedForSource;
		private float wrappedForWidth = -1f;

		/// <summary>Raised when the wizard closes (after calibration finalisation).</summary>
		public EventHandler Closed;

		public GLRaildriverCalibrationView(BaseRenderer renderer, Func<Image, Texture> textureProvider) : base(renderer) {
			this.renderer = renderer;
			this.textureProvider = textureProvider;
			IsVisible = false;
			main = (Bitmap)ImageExtensions.FromFile(Path.CombineFile(Program.FileSystem.DataFolder, "Menu\\raildriver.png"));
			imageRect = new GLTextureRect(renderer);
			previousButton = new GLButton(renderer) { Text = CalibrationText("packages", "button_back"), Enabled = false };
			nextButton = new GLButton(renderer) { Text = CalibrationText("packages", "button_next") };
			closeButton = new GLButton(renderer) { Text = CalibrationText("packages", "button_cancel") };
			nextButton.OnClick += (sender, e) => OnNextClicked();
			previousButton.OnClick += (sender, e) => OnPreviousClicked();
			closeButton.OnClick += (sender, e) => ClosePanel();
			Children.Add(imageRect);
			Children.Add(previousButton);
			Children.Add(nextButton);
			Children.Add(closeButton);
		}

		private static string CalibrationText(string section, string key) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {section, key});
		}

		public void Show() {
			calibrationStage = 0;
			previousButton.Enabled = false;
			nextButton.Text = CalibrationText("packages", "button_next");
			instructionText = CalibrationText("raildriver", "calibration_start");
			wrappedForWidth = -1f;
			imageRect.Texture = textureProvider != null ? textureProvider(main) : null;
			closedRaised = false;
			IsVisible = true;
			PerformLayout();
		}

		private void ClosePanel() {
			if (!IsVisible) {
				return;
			}
			FinalizeCalibration();
			IsVisible = false;
			modified?.Dispose();
			modified = null;
			main?.Dispose();
			if (!closedRaised) {
				closedRaised = true;
				Closed?.Invoke(this, EventArgs.Empty);
			}
		}

		public override void KeyDown(OpenTK.Input.Key key) {
			if (!IsVisible) return;
			if (key == OpenTK.Input.Key.Escape) {
				ClosePanel();
			} else {
				base.KeyDown(key);
			}
		}

		private void OnNextClicked() {
			if (!Program.Joysticks.AttachedJoysticks.TryGetTypedValue(AbstractRailDriver.Guid, out AbstractRailDriver j)) {
				return;
			}
			if (calibrationStage > 14) {
				j.SaveCalibration(Path.CombineFile(Program.FileSystem.SettingsFolder, "RailDriver.xml"));
				ClosePanel();
				return;
			}
			if (calibrationStage != 0) {
				int axis = (calibrationStage + 1) / 2;
				if (calibrationStage % 2 != 0) {
					if (axis < 5) {
						j.Calibration[axis - 1].Maximum = j.currentState[axis];
					} else {
						j.Calibration[axis - 1].Minimum = j.currentState[axis];
					}
				} else {
					if (axis < 5) {
						j.Calibration[axis - 1].Minimum = j.currentState[axis];
					} else {
						j.Calibration[axis - 1].Maximum = j.currentState[axis];
					}
				}
			}
			previousButton.Enabled = true;
			calibrationStage++;
			PaintImage();
		}

		private void OnPreviousClicked() {
			if (calibrationStage <= 0) {
				previousButton.Enabled = false;
				return;
			}
			nextButton.Text = CalibrationText("packages", "button_next");
			calibrationStage--;
			PaintImage();
		}

		/// <summary>Close-time normalisation, ported from the old FormClosing handler.</summary>
		private void FinalizeCalibration() {
			if (!Program.Joysticks.AttachedJoysticks.TryGetValue(AbstractRailDriver.Guid, out AbstractJoystick joystick)) {
				return;
			}
			if (!(joystick is AbstractRailDriver j)) {
				return;
			}
			for (int i = 0; i < j.Calibration.Length; i++) {
				if (j.Calibration[i].Maximum < j.Calibration[i].Minimum) {
					// If calibration min and max are reversed flip them
					(j.Calibration[i].Maximum, j.Calibration[i].Minimum) = (j.Calibration[i].Minimum, j.Calibration[i].Maximum);
				}
				if (j.Calibration[i].Maximum == j.Calibration[i].Minimum) {
					// If calibration values are identical, reset to defaults
					j.Calibration[i].Minimum = 0;
					j.Calibration[i].Maximum = 255;
				}
				// Bounds check values (This should never happen, but check anyways)
				if (j.Calibration[i].Minimum < 0) {
					j.Calibration[i].Minimum = 0;
				}
				if (j.Calibration[i].Maximum > 255) {
					j.Calibration[i].Maximum = 255;
				}
				if (j.Calibration[i].Maximum - j.Calibration[i].Minimum < 10) {
					// If calibration values are within 10 of each other, something is not right....
					j.Calibration[i].Minimum = 0;
					j.Calibration[i].Maximum = 255;
				}
			}
		}

		private void SetStageImage(Bitmap bitmap, string instruction) {
			if (!ReferenceEquals(bitmap, main)) {
				modified?.Dispose();
				modified = bitmap;
			}
			imageRect.Texture = textureProvider != null ? textureProvider(bitmap) : null;
			instructionText = instruction;
			wrappedForWidth = -1f;
		}

		private Bitmap Annotated(int x, int y, int w, int h, string arrowFile, int arrowX, int arrowY) {
			Bitmap annotated = new Bitmap(main);
			using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(annotated)) {
				graphics.DrawRectangle(new Pen(Color.Blue, 3.0f), new System.Drawing.Rectangle(x, y, w, h));
				if (arrowFile != null) {
					graphics.DrawImage(ImageExtensions.FromFile(Path.CombineFile(Program.FileSystem.DataFolder, arrowFile)), arrowX, arrowY);
				}
			}
			return annotated;
		}

		private void PaintImage() {
			switch (calibrationStage) {
				case 0:
					SetStageImage(main, CalibrationText("raildriver", "calibration_start"));
					break;
				case 1:
					SetStageImage(Annotated(210, 130, 80, 145, "Menu\\arrow_down.png", 234, 284), CalibrationText("raildriver", "calibration_a"));
					break;
				case 2:
					SetStageImage(Annotated(210, 130, 80, 145, "Menu\\arrow_up.png", 234, 84), CalibrationText("raildriver", "calibration_b"));
					break;
				case 3:
					SetStageImage(Annotated(290, 130, 90, 145, "Menu\\arrow_down.png", 314, 284), CalibrationText("raildriver", "calibration_c"));
					break;
				case 4:
					SetStageImage(Annotated(290, 130, 90, 145, "Menu\\arrow_up.png", 314, 84), CalibrationText("raildriver", "calibration_d"));
					break;
				case 5:
					SetStageImage(Annotated(450, 130, 80, 165, "Menu\\arrow_down.png", 470, 304), CalibrationText("raildriver", "calibration_e"));
					break;
				case 6:
					SetStageImage(Annotated(450, 130, 80, 165, "Menu\\arrow_up.png", 470, 79), CalibrationText("raildriver", "calibration_f"));
					break;
				case 7:
					SetStageImage(Annotated(610, 130, 75, 165, "Menu\\arrow_down.png", 630, 304), CalibrationText("raildriver", "calibration_g"));
					break;
				case 8:
					SetStageImage(Annotated(610, 130, 75, 165, "Menu\\arrow_up.png", 630, 79), CalibrationText("raildriver", "calibration_h"));
					break;
				case 9:
					SetStageImage(Annotated(610, 130, 75, 165, "Menu\\arrow_left.png", 560, 175), CalibrationText("raildriver", "calibration_i"));
					break;
				case 10:
					SetStageImage(Annotated(610, 130, 75, 165, "Menu\\arrow_right.png", 690, 175), CalibrationText("raildriver", "calibration_j"));
					break;
				case 11:
					SetStageImage(Annotated(715, 100, 55, 75, null, 0, 0), CalibrationText("raildriver", "calibration_k"));
					break;
				case 12:
					SetStageImage(Annotated(715, 100, 55, 75, null, 0, 0), CalibrationText("raildriver", "calibration_l"));
					break;
				case 13:
					SetStageImage(Annotated(715, 210, 55, 75, null, 0, 0), CalibrationText("raildriver", "calibration_m"));
					break;
				case 14:
					SetStageImage(Annotated(715, 210, 55, 75, null, 0, 0), CalibrationText("raildriver", "calibration_n"));
					break;
				case 15:
					SetStageImage(main, CalibrationText("raildriver", "calibration_o"));
					nextButton.Text = CalibrationText("packages", "success");
					break;
			}
		}

		public override void PerformLayout() {
			if (!IsVisible) return;
			double width = System.Math.Min(Size.X - 60.0, 880.0);
			double height = System.Math.Min(Size.Y - 60.0, 560.0);
			if (width < 320.0) width = 320.0;
			if (height < 280.0) height = 280.0;
			if (Size.X > 40.0 && width > Size.X - 16.0) width = System.Math.Max(240.0, Size.X - 16.0);
			if (Size.Y > 40.0 && height > Size.Y - 16.0) height = System.Math.Max(220.0, Size.Y - 16.0);
			panelSize = new Vector2((float)width, (float)height);
			panelLocation = new Vector2((float)(Location.X + (Size.X - width) / 2.0), (float)(Location.Y + (Size.Y - height) / 2.0));

			float innerWidth = (float)(width - 32.0);
			if (wrappedForWidth != innerWidth || wrappedForSource != instructionText) {
				wrappedInstruction = GLTextUtils.Wrap(renderer.Fonts.NormalFont, instructionText, innerWidth);
				wrappedForSource = instructionText;
				wrappedForWidth = innerWidth;
			}

			float imageTop = (float)(panelLocation.Y + 16f);
			float imageHeight = (float)(height - 16.0 - 64.0 - 58.0);
			Texture tex = imageRect.Texture;
			if (tex != null && tex.Width > 0 && tex.Height > 0 && imageHeight > 0f) {
				float scale = System.Math.Min(innerWidth / tex.Width, imageHeight / tex.Height);
				float w = tex.Width * scale;
				float h = tex.Height * scale;
				imageRect.IsVisible = true;
				imageRect.Location = new Vector2(panelLocation.X + ((float)width - w) / 2f, imageTop + (imageHeight - h) / 2f);
				imageRect.Size = new Vector2(w, h);
			} else {
				imageRect.IsVisible = false;
			}

			float buttonsY = (float)(panelLocation.Y + (float)height - 46f);
			previousButton.Location = new Vector2(panelLocation.X + 16f, buttonsY);
			previousButton.Size = new Vector2(100f, 30f);
			nextButton.Location = new Vector2(panelLocation.X + (float)width - 16f - 100f, buttonsY);
			nextButton.Size = new Vector2(100f, 30f);
			closeButton.Location = new Vector2(panelLocation.X + (float)width - 16f - 208f, buttonsY);
			closeButton.Size = new Vector2(100f, 30f);
			base.PerformLayout();
		}

		public override void Draw() {
			if (!IsVisible) return;
			PerformLayout();
			renderer.Rectangle.Draw(null, Location, Size, new Color128(0f, 0f, 0f, 0.65f));
			renderer.Rectangle.DrawRounded(null, panelLocation, panelSize, (float)GLTheme.PanelRadius, GLTheme.PanelBackground);
			float instructionY = (float)(panelLocation.Y + panelSize.Y - 58f - (renderer.Fonts.NormalFont.FontSize + 4f) * System.Math.Max(1, wrappedInstruction.Split('\n').Length));
			GLTextUtils.DrawMultiline(renderer.OpenGlString, renderer.Fonts.NormalFont, wrappedInstruction,
				new Vector2(panelLocation.X + 16f, instructionY), renderer.Fonts.NormalFont.FontSize + 4f, GLTheme.Text);
			base.Draw();
			DrawFocusRing();
		}
	}
}
