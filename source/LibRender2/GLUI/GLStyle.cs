using System;
using System.Collections.Generic;
using OpenBveApi.Colors;

namespace LibRender2.Primitives
{
	/// <summary>Well-known style keys used by GLUI controls.</summary>
	public static class GLStyleKey
	{
		public const string Accent = "Accent";
		public const string AccentHover = "AccentHover";
		public const string AccentPress = "AccentPress";
		public const string Text = "Text";
		/// <summary>Godot Label font colour item name, resolved through the theme chain by GLLabel.</summary>
		public const string FontColor = "font_color";
		public const string DimmedText = "DimmedText";
		public const string Disabled = "Disabled";
		public const string Border = "Border";
		public const string ControlBackground = "ControlBackground";
		public const string ControlHover = "ControlHover";
		public const string PanelBackground = "PanelBackground";
		public const string PanelGradient = "PanelGradient";
		public const string GhostBackground = "GhostBackground";
		public const string Shadow = "Shadow";
		public const string ScrollbarTrack = "ScrollbarTrack";
		public const string ScrollbarHandle = "ScrollbarHandle";
		public const string RowStripe = "RowStripe";
		public const string Icon = "Icon";
		public const string IconHoverBackground = "IconHoverBackground";
		public const string Focus = "Focus";

		public const string ButtonNormal = "Button.Normal";
		public const string ButtonHover = "Button.Hover";
		public const string ButtonPress = "Button.Press";
		public const string ButtonChecked = "Button.Checked";
		public const string ButtonDisabled = "Button.Disabled";
		public const string ButtonBorder = "Button.Border";
		public const string ButtonText = "Button.Text";
		public const string ButtonShadow = "Button.Shadow";

		public const string TabUnselected = "Tab.Unselected";
		public const string TabSelected = "Tab.Selected";
		public const string TabHover = "Tab.Hover";
		public const string TabUnderline = "Tab.Underline";
		public const string TabText = "Tab.Text";
		public const string TabContent = "Tab.Content";

		public const string SectionText = "Section.Text";
		public const string SectionRule = "Section.Rule";
		public const string RichTextDefault = "RichText.Default";

		public const string CheckBoxBox = "CheckBox.Box";
		public const string CheckBoxCheck = "CheckBox.Check";
		public const string CheckBoxBorder = "CheckBox.Border";
		public const string CheckBoxText = "CheckBox.Text";

		public const string ToggleTrack = "Toggle.Track";
		public const string ToggleKnobChecked = "Toggle.KnobChecked";
		public const string ToggleKnobUnchecked = "Toggle.KnobUnchecked";
		public const string ToggleText = "Toggle.Text";

		public const string ScrollBarTrack = "ScrollBar.Track";
		public const string ScrollBarHandle = "ScrollBar.Handle";
		public const string ScrollBarHover = "ScrollBar.Hover";
		public const string ScrollBarPress = "ScrollBar.Press";

		public const string PanelBorder = "Panel.Border";
		public const string PopupBorder = "Popup.Border";
		public const string Badge = "Badge";
		public const string Divider = "Divider";
		public const string BoxFocus = "Box.Focus";
		public const string ReferenceBorder = "Reference.Border";
		public const string ReferenceText = "Reference.Text";
		public const string IconTint = "Icon.Tint";

		public const string LogSurface = "Log.Surface";
		public const string LogCritical = "Log.Critical";
		public const string LogError = "Log.Error";
		public const string LogWarning = "Log.Warning";
		public const string LogInfo = "Log.Info";
		public const string LogSuccess = "Log.Success";
		public const string LogSelection = "Log.Selection";
		public const string LogSelectionMarker = "Log.Selection.Marker";

		public const string ProgressTrack = "Progress.Track";
		public const string ProgressFill = "Progress.Fill";
		public const string ProgressText = "Progress.Text";
		public const string RadialTrack = "Radial.Track";
		public const string RadialFill = "Radial.Fill";
		public const string RadialText = "Radial.Text";
	}

	/// <summary>
	/// Lightweight, inheritable colour overrides. Assign one to a control or a container and
	/// every descendant which resolves the same key picks it up, similar to a Godot Theme.
	/// </summary>
	public class GLStyle
	{
		private readonly Dictionary<string, Color128> colors =
			new Dictionary<string, Color128>(StringComparer.OrdinalIgnoreCase);

		/// <summary>Optional style consulted when this style has no override for a key.</summary>
		public GLStyle Parent;

		public GLStyle Set(string key, Color128 color)
		{
			if (!string.IsNullOrEmpty(key)) colors[key] = color;
			return this;
		}

		public GLStyle Inherit(GLStyle parent)
		{
			Parent = parent;
			return this;
		}

		public bool Contains(string key)
		{
			return !string.IsNullOrEmpty(key) && colors.ContainsKey(key);
		}

		/// <summary>Removes a local colour entry (inherited entries still apply).</summary>
		public GLStyle Remove(string key)
		{
			if (!string.IsNullOrEmpty(key)) colors.Remove(key);
			return this;
		}

		public bool TryGet(string key, out Color128 color)
		{
			if (!string.IsNullOrEmpty(key) && colors.TryGetValue(key, out color)) return true;
			if (Parent != null && Parent.TryGet(key, out color)) return true;
			color = new Color128(0f, 0f, 0f, 0f);
			return false;
		}

		public GLStyle Clone()
		{
			var copy = new GLStyle { Parent = Parent };
			foreach (KeyValuePair<string, Color128> pair in colors) copy.colors[pair.Key] = pair.Value;
			return copy;
		}

		/// <summary>Local (non-inherited) colour entries only, for GLScene serialization.</summary>
		internal List<KeyValuePair<string, Color128>> GetLocalColors()
		{
			return new List<KeyValuePair<string, Color128>>(colors);
		}
	}
}
