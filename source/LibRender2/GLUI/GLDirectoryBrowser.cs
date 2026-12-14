using System;
using System.Collections.Generic;
using System.IO;
using OpenBveApi;
using OpenBveApi.Colors;
using OpenBveApi.Graphics;
using OpenBveApi.Math;
using OpenBveApi.Textures;
using Key = OpenBveApi.Input.Key;
using Path = OpenBveApi.Path;

namespace LibRender2.Primitives
{
	/// <summary>
	/// A reusable folder picker: a path header above a scrollable list of directories
	/// (and optionally files), navigable with the mouse or the keyboard.
	/// </summary>
	public class GLDirectoryBrowser : GLControl
	{
		public float HeaderHeight = 26f;
		public float RowHeight = 24f;
		public float ScrollbarWidth = 8f;
		public float IconSize = 16f;
		public int DoubleClickMs = 400;

		private sealed class Entry
		{
			internal string Name;
			internal string FullPath;
			internal bool IsDirectory;
			internal bool IsParent;
			internal Texture Icon;
		}

		private readonly List<Entry> entries = new List<Entry>();
		private int selectedIndex = -1;
		private int hoveredIndex = -1;
		private int firstVisible;
		private int lastClickIndex = -1;
		private int lastClickTime;
		private bool draggingScrollbar;

		public override bool IsPointerCaptured => draggingScrollbar;
		private int dragStartY;
		private int dragStartFirst;

		/// <summary>The directory currently being displayed.</summary>
		public string CurrentPath { get; private set; }

		/// <summary>The full path of the highlighted entry, or null when nothing is selected.</summary>
		public string SelectedPath => selectedIndex >= 0 && selectedIndex < entries.Count ? entries[selectedIndex].FullPath : null;

		/// <summary>Whether regular files are listed in addition to directories.</summary>
		public bool ShowFiles { get; set; }

		/// <summary>Semicolon separated wildcards used when <see cref="ShowFiles"/> is set. Empty means all files.</summary>
		public string FileFilter { get; set; }

		/// <summary>Whether an entry for the parent directory is shown.</summary>
		public bool ShowParentEntry { get; set; } = true;

		/// <summary>Text used for the parent directory entry.</summary>
		public string ParentEntryText { get; set; } = "..";

		/// <summary>Icon drawn next to directories. Set to null to draw no icon.</summary>
		public Texture FolderIcon { get; set; }

		/// <summary>Icon drawn next to files. Set to null to draw no icon.</summary>
		public Texture FileIcon { get; set; }

		/// <summary>Raised after <see cref="CurrentPath"/> changes.</summary>
		public EventHandler PathChanged;

		/// <summary>Raised when a different entry is highlighted.</summary>
		public EventHandler SelectionChanged;

		public int SelectedIndex
		{
			get => selectedIndex;
			set
			{
				Select(value);
			}
		}

		public GLDirectoryBrowser(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			SetThemeBackground(() => StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
			FolderIcon = LoadIcon("icon_folder.png");
			FileIcon = LoadIcon("icon_route.png");
		}

		private Texture LoadIcon(string name)
		{
			try
			{
				Texture texture;
				Renderer.currentHost.RegisterTexture(Path.CombineFile(Renderer.fileSystem.GetDataFolder("Menu"), name), TextureParameters.NoChange, out texture, true);
				return texture;
			}
			catch
			{
				return null;
			}
		}

		/// <summary>Displays the given directory. Directories which do not exist are ignored.</summary>
		public void Navigate(string path)
		{
			if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
			CurrentPath = path;
			firstVisible = 0;
			selectedIndex = -1;
			Refresh();
			PathChanged?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>Moves to the parent of the current directory.</summary>
		public void GoUp()
		{
			if (string.IsNullOrEmpty(CurrentPath)) return;
			DirectoryInfo parent = Directory.GetParent(CurrentPath);
			if (parent != null) Navigate(parent.FullName);
		}

		/// <summary>Re-reads the current directory.</summary>
		public void Refresh()
		{
			entries.Clear();
			if (!string.IsNullOrEmpty(CurrentPath) && Directory.Exists(CurrentPath))
			{
				if (ShowParentEntry)
				{
					DirectoryInfo parent = Directory.GetParent(CurrentPath);
					if (parent != null)
					{
						entries.Add(new Entry
						{
							Name = ParentEntryText,
							FullPath = parent.FullName,
							IsDirectory = true,
							IsParent = true,
							Icon = FolderIcon
						});
					}
				}

				string[] directories = Safe.GetDirectories(CurrentPath);
				Array.Sort(directories, CompareNames);
				for (int i = 0; i < directories.Length; i++)
				{
					entries.Add(new Entry
					{
						Name = new DirectoryInfo(directories[i]).Name,
						FullPath = directories[i],
						IsDirectory = true,
						Icon = FolderIcon
					});
				}

				if (ShowFiles)
				{
					string[] files = Safe.GetFiles(CurrentPath, FileFilter);
					Array.Sort(files, CompareNames);
					for (int i = 0; i < files.Length; i++)
					{
						entries.Add(new Entry
						{
							Name = Path.GetFileName(files[i]),
							FullPath = files[i],
							IsDirectory = false,
							Icon = FileIcon
						});
					}
				}
			}

			if (selectedIndex >= entries.Count) selectedIndex = entries.Count > 0 ? 0 : -1;
			ClampFirst();
		}

		private static int CompareNames(string left, string right)
		{
			return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
		}

		private static class Safe
		{
			internal static string[] GetDirectories(string path)
			{
				try
				{
					return Directory.GetDirectories(path);
				}
				catch
				{
					return new string[0];
				}
			}

			internal static string[] GetFiles(string path, string filter)
			{
				try
				{
					string[] patterns = string.IsNullOrEmpty(filter) ? new[] { "*" } : filter.Split(';');
					var files = new HashSet<string>();
					for (int i = 0; i < patterns.Length; i++)
					{
						if (string.IsNullOrEmpty(patterns[i])) continue;
						foreach (string file in Directory.GetFiles(path, patterns[i]))
						{
							files.Add(file);
						}
					}
					var result = new string[files.Count];
					files.CopyTo(result);
					return result;
				}
				catch
				{
					return new string[0];
				}
			}
		}

		private int RowsVisible => System.Math.Max(1, (int)((Size.Y - HeaderHeight) / RowHeight));

		private float RowWidth => (float)(Size.X - ScrollbarWidth - 4f);

		private void ClampFirst()
		{
			if (firstVisible < 0) firstVisible = 0;
			int maximum = System.Math.Max(0, entries.Count - RowsVisible);
			if (firstVisible > maximum) firstVisible = maximum;
		}

		private void EnsureVisible(int index)
		{
			if (index < firstVisible) firstVisible = index;
			else if (index >= firstVisible + RowsVisible) firstVisible = index - RowsVisible + 1;
			ClampFirst();
		}

		private void Select(int index)
		{
			if (index < 0 || index >= entries.Count) return;
			if (index == selectedIndex) return;
			selectedIndex = index;
			EnsureVisible(index);
			SelectionChanged?.Invoke(this, EventArgs.Empty);
		}

		private void Activate()
		{
			if (selectedIndex < 0 || selectedIndex >= entries.Count) return;
			Entry entry = entries[selectedIndex];
			if (entry.IsDirectory) Navigate(entry.FullPath);
		}

		private int IndexOfAt(int x, int y)
		{
			if (x < GlobalLocation.X || x > GlobalLocation.X + Size.X) return -1;
			if (y < GlobalLocation.Y + HeaderHeight) return -1;
			int index = firstVisible + (int)((y - GlobalLocation.Y - HeaderHeight) / RowHeight);
			return index >= 0 && index < entries.Count && index < firstVisible + RowsVisible ? index : -1;
		}

		private bool IsOnScrollbar(int x, int y)
		{
			return entries.Count > RowsVisible && x >= GlobalLocation.X + Size.X - ScrollbarWidth && x <= GlobalLocation.X + Size.X &&
			       y >= GlobalLocation.Y + HeaderHeight && y <= GlobalLocation.Y + Size.Y;
		}

		private string Truncate(string text, float maxWidth)
		{
			if (string.IsNullOrEmpty(text)) return string.Empty;
			if (GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, text) <= maxWidth) return text;
			string result = text;
			while (result.Length > 1 && GLTextUtils.MeasureWidth(Renderer.Fonts.NormalFont, result + "...") > maxWidth)
			{
				result = result.Substring(0, result.Length - 1);
			}
			return result + "...";
		}

		public override void Draw()
		{
			if (!IsVisible) return;
			Renderer.Rectangle.Draw(null, GlobalLocation, Size, BackgroundColor);
			Renderer.Rectangle.Draw(null, GlobalLocation, new Vector2(Size.X, 1f), StyleColor(GLStyleKey.Border, () => GLTheme.ControlBorder));
			Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Truncate(CurrentPath, (float)(Size.X - 12f)),
				new Vector2(GlobalLocation.X + 6f, GlobalLocation.Y + 5f), TextAlignment.TopLeft, StyleColor(GLStyleKey.Accent, () => GLTheme.Accent));

			for (int i = firstVisible; i < entries.Count && i < firstVisible + RowsVisible; i++)
			{
				float y = (float)(GlobalLocation.Y + HeaderHeight + (i - firstVisible) * RowHeight);
				Entry entry = entries[i];
				if (i == selectedIndex || i == hoveredIndex)
				{
					Renderer.Rectangle.Draw(null, new Vector2(GlobalLocation.X, y), new Vector2(RowWidth, RowHeight),
						i == selectedIndex ? StyleColor(GLStyleKey.ControlHover, () => GLTheme.ControlHover) : StyleColor(GLStyleKey.ControlBackground, () => GLTheme.ControlBackground));
				}
				if (entry.Icon != null)
				{
					Renderer.Rectangle.Draw(entry.Icon, new Vector2(GlobalLocation.X + 4f, y + (RowHeight - IconSize) / 2f),
						new Vector2(IconSize, IconSize), Color128.White);
				}
				float textX = (float)(GlobalLocation.X + (entry.Icon == null ? 6f : IconSize + 10f));
				Renderer.OpenGlString.Draw(Renderer.Fonts.NormalFont, Truncate(entry.Name, RowWidth - (float)(textX - GlobalLocation.X) - 6f),
					new Vector2(textX, y + 4f), TextAlignment.TopLeft, StyleColor(GLStyleKey.Text, () => GLTheme.Text));
			}

			DrawScrollbar();
			DrawFocusRing();
		}

		private void DrawScrollbar()
		{
			if (entries.Count <= RowsVisible) return;
			float x = (float)(GlobalLocation.X + Size.X - ScrollbarWidth);
			float trackY = (float)(GlobalLocation.Y + HeaderHeight);
			float trackHeight = (float)(Size.Y - HeaderHeight);
			Renderer.Rectangle.Draw(null, new Vector2(x, trackY), new Vector2(ScrollbarWidth, trackHeight), StyleColor(GLStyleKey.PanelBackground, () => GLTheme.PanelBackground));
			float handleHeight = System.Math.Max(16f, trackHeight * RowsVisible / entries.Count);
			float handleY = trackY + firstVisible / (float)(entries.Count - RowsVisible) * (trackHeight - handleHeight);
			Renderer.Rectangle.Draw(null, new Vector2(x, handleY), new Vector2(ScrollbarWidth, handleHeight), StyleColor(GLStyleKey.ScrollbarHandle, () => GLTheme.ScrollbarHandle));
		}

		public override void SyncPointer()
		{
			if (draggingScrollbar && !LibRender2.SilkNet.SilkInputState.IsLeftButtonPressed())
			{
				draggingScrollbar = false;
			}
			base.SyncPointer();
		}

		public override void MouseMove(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			hoveredIndex = draggingScrollbar ? -1 : IndexOfAt(x, y);
			if (draggingScrollbar)
			{
				float trackHeight = (float)(Size.Y - HeaderHeight);
				float handleHeight = System.Math.Max(16f, trackHeight * RowsVisible / entries.Count);
				float range = trackHeight - handleHeight;
				if (range > 0f)
				{
					firstVisible = dragStartFirst + (int)((y - dragStartY) / range * (entries.Count - RowsVisible));
					ClampFirst();
				}
			}
		}

		public override void MouseDown(int x, int y)
		{
			if (!IsVisible || !Enabled) return;
			FocusedControl = this;
			if (IsOnScrollbar(x, y))
			{
				draggingScrollbar = true;
				dragStartY = y;
				dragStartFirst = firstVisible;
				return;
			}
			int index = IndexOfAt(x, y);
			if (index < 0) return;
			int now = Environment.TickCount;
			bool doubleClick = index == lastClickIndex && now - lastClickTime < DoubleClickMs;
			lastClickIndex = index;
			lastClickTime = now;
			Select(index);
			if (doubleClick) Activate();
		}

		public override void MouseUp(int x, int y)
		{
			draggingScrollbar = false;
			base.MouseUp(x, y);
		}

		public override bool HandlesMouseWheel => true;

		public override void MouseWheel(int delta)
		{
			firstVisible += delta > 0 ? -1 : 1;
			ClampFirst();
		}

		public override void OnActivate()
		{
			FocusedControl = this;
			if (selectedIndex < 0 && entries.Count > 0) Select(0);
		}

		public override void KeyDown(OpenBveApi.Input.Key key)
		{
			switch (key)
			{
				case Key.Up:
					Select(selectedIndex - 1);
					break;
				case Key.Down:
					Select(selectedIndex + 1);
					break;
				case Key.PageUp:
					Select(selectedIndex - RowsVisible);
					break;
				case Key.PageDown:
					Select(selectedIndex + RowsVisible);
					break;
				case Key.Home:
					Select(0);
					break;
				case Key.End:
					Select(entries.Count - 1);
					break;
				case Key.Enter:
				case Key.KeypadEnter:
					Activate();
					break;
				case Key.BackSpace:
					GoUp();
					break;
			}
		}
	}
}

