//Simplified BSD License (BSD-2-Clause)
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LibRender2.Primitives
{
	/// <summary>
	/// Exports the computed (absolute) layout of a GLUI tree as JSON, in the spirit of Gum's
	/// LayoutExporter: every node resolves to host-window pixel coordinates, so the output is
	/// useful for diagnostics, snapshot tests and tooling regardless of how the layout was authored
	/// (anchors, containers, or Gum-style units).
	/// </summary>
	public static class GLLayoutExporter
	{
		/// <summary>Serializes the subtree rooted at <paramref name="root"/> with absolute rects.</summary>
		public static string ToLayoutJson(GLControl root)
		{
			if (root == null) return "null";
			var builder = new StringBuilder();
			AppendNode(builder, root, 0);
			builder.Append('\n');
			return builder.ToString();
		}

		/// <summary>Writes <see cref="ToLayoutJson"/> for <paramref name="root"/> to a file.</summary>
		public static void ExportLayoutJson(GLControl root, string path)
		{
			File.WriteAllText(path, ToLayoutJson(root));
		}

		private static void AppendNode(StringBuilder builder, GLControl control, int depth)
		{
			string indent = new string(' ', depth * 2);
			string childIndent = new string(' ', (depth + 1) * 2);
			GLRect rect = control.GetGlobalRect();
			builder.Append(indent).Append("{\n");
			builder.Append(childIndent).Append("\"type\": ").Append(Quote(control.GetType().Name)).Append(",\n");
			if (!string.IsNullOrEmpty(control.Name))
			{
				builder.Append(childIndent).Append("\"name\": ").Append(Quote(control.Name)).Append(",\n");
			}
			builder.Append(childIndent).Append("\"x\": ").Append(Num(rect.Position.X)).Append(",\n");
			builder.Append(childIndent).Append("\"y\": ").Append(Num(rect.Position.Y)).Append(",\n");
			builder.Append(childIndent).Append("\"width\": ").Append(Num(rect.Size.X)).Append(",\n");
			builder.Append(childIndent).Append("\"height\": ").Append(Num(rect.Size.Y)).Append(",\n");
			builder.Append(childIndent).Append("\"visible\": ").Append(IsEffectivelyVisible(control) ? "true" : "false");
			string text = GetText(control);
			if (text != null)
			{
				builder.Append(",\n").Append(childIndent).Append("\"text\": ").Append(Quote(text));
			}
			GLContainer container = control as GLContainer;
			if (container != null && container.GetChildren().Count > 0)
			{
				builder.Append(",\n").Append(childIndent).Append("\"children\": [\n");
				var children = container.GetChildren();
				for (int i = 0; i < children.Count; i++)
				{
					AppendNode(builder, children[i], depth + 2);
					builder.Append(i + 1 < children.Count ? ",\n" : "\n");
				}
				builder.Append(childIndent).Append(']');
			}
			builder.Append('\n').Append(indent).Append('}');
		}

		private static string GetText(GLControl control)
		{
			GLLabel label = control as GLLabel;
			if (label != null) return label.Text;
			GLButton button = control as GLButton;
			if (button != null) return button.Text;
			return null;
		}

		/// <summary>Effective visibility: the control and every ancestor must be visible, like Gum's exported "visible".</summary>
		private static bool IsEffectivelyVisible(GLControl control)
		{
			for (GLControl current = control; current != null; current = current.Parent)
			{
				if (!current.IsVisible) return false;
			}
			return true;
		}

		private static string Num(double value)
		{
			return value.ToString("0.###", CultureInfo.InvariantCulture);
		}

		private static string Quote(string value)
		{
			var builder = new StringBuilder();
			builder.Append('"');
			foreach (char c in value)
			{
				switch (c)
				{
					case '"': builder.Append("\\\""); break;
					case '\\': builder.Append("\\\\"); break;
					case '\n': builder.Append("\\n"); break;
					case '\r': builder.Append("\\r"); break;
					case '\t': builder.Append("\\t"); break;
					default:
						if (c < ' ') builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
						else builder.Append(c);
						break;
				}
			}
			builder.Append('"');
			return builder.ToString();
		}
	}
}
