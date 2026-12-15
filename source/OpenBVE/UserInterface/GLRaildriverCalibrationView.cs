using System;
using SkiaSharp;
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
	/// Library prefab based on <see cref="GLModalDialog"/> (aspect-fitted image
	/// area, autowrap instruction label, button row); only the stage content
	/// and the close-time finalisation are wizard-specific.
	/// </summary>
	internal sealed class GLRaildriverCalibrationView : GLModalDialog {
		private readonly BaseRenderer renderer;
		private readonly Func<SKBitmap, Texture> textureProvider;
		private readonly GLAspectRatioContainer imageArea;
		private readonly GLTextureRect imageRect;
		private readonly GLLabel instructionLabel;
		private readonly GLButton previousButton;
		private readonly GLButton nextButton;
		private readonly GLButton closeButton;

		private readonly SKBitmap main;
		private SKBitmap modified;
		private int calibrationStage;

		protected override float ModalMaxWidth => 880f;
		protected override float ModalMinWidth => 320f;
		protected override float ModalFloorWidth => 240f;
		protected override float ModalMinHeight => 280f;
		protected override float ModalFloorHeight => 220f;
		protected override float ModalInset => 60f;
		protected override float ModalMarginTop => 16f;

		public GLRaildriverCalibrationView(BaseRenderer renderer, Func<SKBitmap, Texture> textureProvider) : base(renderer) {
			this.renderer = renderer;
			this.textureProvider = textureProvider;
			main = ImageExtensions.FromFileSkia(Path.CombineFile(Program.FileSystem.DataFolder, "Menu\\raildriver.png"));

			imageArea = new GLAspectRatioContainer(renderer) { Mode = GLAspectMode.Fill, Name = "ImageArea" };
			imageArea.SizeFlagsHorizontal = GLSizeFlags.Fill;
			GLUI.ExpandVertical(imageArea);
			Column.AddChild(imageArea);
			imageRect = new GLTextureRect(renderer) { ExpandMode = GLTextureExpandMode.IgnoreSize };
			imageArea.AddChild(imageRect);

			instructionLabel = GLUI.Label(renderer, string.Empty);
			instructionLabel.AutowrapMode = GLTextAutowrapMode.Word;
			instructionLabel.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(instructionLabel);

			GLHBoxContainer buttonRow = GLUI.Row(renderer, 8f);
			buttonRow.Name = "ButtonRow";
			buttonRow.SizeFlagsHorizontal = GLSizeFlags.Fill;
			Column.AddChild(buttonRow);
			previousButton = new GLButton(renderer) { Text = CalibrationText("packages", "button_back"), Enabled = false, Size = new Vector2(100, 30) };
			previousButton.OnClick += (sender, e) => OnPreviousClicked();
			buttonRow.AddChild(previousButton);
			buttonRow.AddChild(GLUI.ExpandSpacer(renderer));
			closeButton = new GLButton(renderer) { Text = CalibrationText("packages", "button_cancel"), Size = new Vector2(100, 30) };
			closeButton.OnClick += (sender, e) => ClosePanel();
			buttonRow.AddChild(closeButton);
			nextButton = new GLButton(renderer) { Text = CalibrationText("packages", "button_next"), Size = new Vector2(100, 30) };
			nextButton.OnClick += (sender, e) => OnNextClicked();
			buttonRow.AddChild(nextButton);
		}

		private static string CalibrationText(string section, string key) {
			return Translations.GetInterfaceString(HostApplication.OpenBve, new[] {section, key});
		}

		public void Show() {
			calibrationStage = 0;
			previousButton.Enabled = false;
			nextButton.Text = CalibrationText("packages", "button_next");
			SetStageImage(main, CalibrationText("raildriver", "calibration_start"));
			OpenModal();
		}

		/// <summary>Finalises calibration, frees the stage bitmaps, then closes/raises Closed via the base prefab.</summary>
		protected override void ClosePanel() {
			if (!IsVisible) {
				return;
			}
			FinalizeCalibration();
			modified?.Dispose();
			modified = null;
			main?.Dispose();
			base.ClosePanel();
		}

		public override void KeyDown(OpenBveApi.Input.Key key) {
			if (!IsVisible) return;
			if (key == OpenBveApi.Input.Key.Escape) {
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

		private void SetStageImage(SKBitmap bitmap, string instruction) {
			if (!ReferenceEquals(bitmap, main)) {
				modified?.Dispose();
				modified = bitmap;
			}
			imageRect.Texture = textureProvider != null ? textureProvider(bitmap) : null;
			if (bitmap != null && bitmap.Width > 0 && bitmap.Height > 0)
			{
				imageArea.Ratio = (float)bitmap.Width / bitmap.Height;
			}
			instructionLabel.Text = instruction ?? string.Empty;
			QueueSort();
		}

		private SKBitmap Annotated(int x, int y, int w, int h, string arrowFile, int arrowX, int arrowY) {
			SKBitmap annotated = new SKBitmap(main.Width, main.Height, main.ColorType, main.AlphaType);
			using (SKCanvas canvas = new SKCanvas(annotated)) {
				canvas.DrawBitmap(main, 0, 0, SKSamplingOptions.Default);
				using (SKPaint paint = new SKPaint { Color = SKColors.Blue, Style = SKPaintStyle.Stroke, StrokeWidth = 3.0f, IsAntialias = true }) {
					canvas.DrawRect(new SKRect(x, y, x + w, y + h), paint);
				}
				if (arrowFile != null) {
					using (SKBitmap arrow = ImageExtensions.FromFileSkia(Path.CombineFile(Program.FileSystem.DataFolder, arrowFile))) {
						canvas.DrawBitmap(arrow, arrowX, arrowY, SKSamplingOptions.Default);
					}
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
	}
}
