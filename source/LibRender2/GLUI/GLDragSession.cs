using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>
	/// An in-progress drag-and-drop session (Godot Viewport drag state): created by the
	/// root container when a pressed control's GetDragData returns data past the drag
	/// threshold, fed by pointer moves, and resolved on mouse-up. Exactly one session
	/// exists at a time (GLContainer.ActiveDragSession).
	/// </summary>
	public sealed class GLDragSession
	{
		/// <summary>The control the drag started from (its _get_drag_data supplied Data).</summary>
		public GLControl Source;
		/// <summary>The dragged payload returned by Source.GetDragData.</summary>
		public object Data;
		/// <summary>The preview control registered via SetDragPreview (detached; shown at the cursor, drawn last by the root).</summary>
		public GLControl Preview;
		/// <summary>The current topmost drop target accepting Data, or null (updated on every move).</summary>
		public GLControl DropTarget;
		/// <summary>Current pointer position in global (host-window) coordinates.</summary>
		public Vector2 Pointer;
	}
}
