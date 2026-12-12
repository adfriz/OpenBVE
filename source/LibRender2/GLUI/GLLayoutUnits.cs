//Simplified BSD License (BSD-2-Clause)
using System;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Gum-style position units for <see cref="GLControl.XUnits"/>/<see cref="GLControl.YUnits"/>.
	/// The default (<see cref="PixelsFromSmall"/>) is the legacy pixel behaviour and changes nothing;
	/// any non-default unit switches the control to unit-based rect resolution against its parent
	/// (see <see cref="GLControl.ApplyAnchors"/>).
	/// </summary>
	public enum GLPositionUnit
	{
		/// <summary>Pixels from the parent's left/top edge (default).</summary>
		PixelsFromSmall = 0,
		/// <summary>Pixels in from the parent's right/bottom edge: the control's far edge is kept this far inside the parent.</summary>
		PixelsFromLarge = 1,
		/// <summary>Pixels from the parent's centre to the control's centre (0 centres the control).</summary>
		PixelsFromMiddle = 2,
		/// <summary>Percentage (0-100) of the parent's dimension to the control's near edge.</summary>
		Percentage = 3
	}

	/// <summary>
	/// Gum-style dimension units for <see cref="GLControl.WidthUnits"/>/<see cref="GLControl.HeightUnits"/>.
	/// The default (<see cref="Absolute"/>) is the legacy pixel behaviour and changes nothing.
	/// </summary>
	public enum GLDimensionUnit
	{
		/// <summary>Pixels (default).</summary>
		Absolute = 0,
		/// <summary>Percentage (0-100) of the parent's dimension on the same axis.</summary>
		PercentageOfParent = 1,
		/// <summary>Parent dimension plus the raw value (0 = same size as the parent).</summary>
		RelativeToParent = 2,
		/// <summary>Content size (the control's combined minimum size, which containers derive from their children) plus the raw value as padding.</summary>
		RelativeToChildren = 3,
		/// <summary>Percentage (0-100) of the parent's other dimension.</summary>
		PercentageOfOtherDimension = 4,
		/// <summary>Derived from the other dimension through the control's current aspect ratio.</summary>
		MaintainAspectRatio = 5
	}
}
