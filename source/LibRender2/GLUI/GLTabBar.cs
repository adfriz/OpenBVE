using System;
using OpenBveApi.Colors;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
	/// <summary>How a <see cref="GLTabBar"/> sizes its tabs (mirrors Godot's tab sizing strategies).</summary>
	public enum GLTabSizingMode
	{
		/// <summary>Each tab is exactly wide enough for its label; leftover space stays empty.</summary>
		FitContent,
		/// <summary>All tabs share the widest tab's width; overflow pages with the offset arrows.</summary>
		Uniform,
		/// <summary>Tabs stretch to fill the bar, extra space shared in proportion to label widths.</summary>
		Justify,
		/// <summary>Tabs stretch to fill the bar with equal extra shares (the historical behaviour).</summary>
		Expand
	}

	/// <summary>
	/// Godot-style tab bar: a horizontal strip of tabs with offset arrows which appear when
	/// the tabs do not all fit. Owns its tab list, selection and paging; the individual tabs
	/// are <see cref="GLTabButton"/> children of the inner box container.
	/// </summary>
	public class GLTabBar : GLContainer
	{
		private readonly GLHBoxContainer strip;
		private readonly GLButton previousButton;
		private readonly GLButton nextButton;
		private GLTabButton[] tabButtons = new GLTabButton[0];
		private int firstVisibleTab;
		private int selectedTab = -1;

		public float ArrowWidth = 22f;
		public float Spacing = 4f;
		/// <summary>Smallest usable tab width. Labels are truncated below this.</summary>
		public float TabMinWidth = 56f;
		/// <summary>Target tab width used to decide how many tabs fit before paging.</summary>
		public float TabPreferredWidth = 84f;
		public float ButtonBackgroundAlpha = 0.6f;
		public float TabBackgroundAlpha = 0.55f;
		/// <summary>Tab width strategy (see <see cref="GLTabSizingMode"/>).</summary>
		public GLTabSizingMode TabSizingMode = GLTabSizingMode.Expand;
		/// <summary>Show the offset paging arrows (hide for bars that always fit).</summary>
		public bool ShowArrows = true;
		/// <summary>Corner rounding of the optional solid bar background.</summary>
		public float BarCornerRadius = 6f;
		/// <summary>Horizontal inset between the bar background edge and the tab strip (category-pill style margin).</summary>
		public float BarPaddingX = 0f;
		/// <summary>Vertical inset between the bar background edge and the tab strip (category-pill style margin).</summary>
		public float BarPaddingY = 0f;

		public override void Draw()
		{
			if (BackgroundColor.A > 0.001f)
			{
				Renderer.Rectangle.DrawRounded(null, GlobalLocation, Size, BarCornerRadius, BackgroundColor);
			}
			base.Draw();
		}

		/// <summary>The tab buttons, in order.</summary>
		public GLTabButton[] Tabs => tabButtons;

		/// <summary>Fired only when the selected tab actually changes.</summary>
		public EventHandler<int> TabChanged;

		public int TabCount => tabButtons.Length;

		/// <summary>The selected tab index, or -1 when the bar is empty. Always selectable; never -1 after tabs are set.</summary>
		public int SelectedTab
		{
			get => selectedTab;
			set
			{
				if (value < 0 || value >= tabButtons.Length) return;
				if (selectedTab == value) return;
				if (selectedTab >= 0 && selectedTab < tabButtons.Length) tabButtons[selectedTab].Selected = false;
				selectedTab = value;
				tabButtons[selectedTab].Selected = true;
				EnsureTabVisible(selectedTab);
				MarkLayoutDirty(); TabChanged?.Invoke(this, selectedTab);
			}
		}

		public GLTabBar(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(330, 24);

			strip = GLUI.Anchor(GLUI.Row(renderer, Spacing), 0f, 0f, 1f, 1f);
			Children.Add(strip);

			previousButton = GLUI.Button(renderer, "<", (sender, e) => StepTab(-1));
			previousButton.CornerRadius = 3f;
			previousButton.BackgroundAlpha = ButtonBackgroundAlpha;
			strip.Children.Add(previousButton);

			nextButton = GLUI.Button(renderer, ">", (sender, e) => StepTab(1));
			nextButton.CornerRadius = 3f;
			nextButton.BackgroundAlpha = ButtonBackgroundAlpha;
			strip.Children.Add(nextButton);
		}

		/// <summary>Rebuilds the tab buttons.</summary>
		public void SetTabs(string[] labels)
		{
			for (int i = strip.Children.Count - 1; i >= 0; i--)
			{
				if (strip.Children[i] != previousButton) strip.Children.RemoveAt(i);
			}
			string[] titles = labels ?? new string[0];
			tabButtons = new GLTabButton[titles.Length];
			for (int i = 0; i < titles.Length; i++)
			{
				int index = i;
				GLTabButton tab = GLUI.TabButton(Renderer, titles[i] ?? string.Empty, (sender, e) => SelectedTab = index);
				tab.CornerRadius = 3f;
				tab.BackgroundAlpha = TabBackgroundAlpha;
				tab.SelectedColor = GLTheme.ControlHover;
				tab.Size = new Vector2(TabMinWidth, (float)System.Math.Max(1.0, Size.Y));
				tabButtons[i] = tab;
				strip.Children.Add(tab);
			}
			strip.Children.Add(nextButton);
			firstVisibleTab = 0; MarkLayoutDirty();
			selectedTab = -1;
			if (tabButtons.Length > 0)
			{
				selectedTab = 0;
				tabButtons[0].Selected = true;
			}
			if (TabSizingMode == GLTabSizingMode.FitContent)
			{
				Size = new Vector2(PreferredWidth(), Size.Y);
			}
		}

		/// <summary>Width a tab wants for its label (never below <see cref="TabMinWidth"/>).</summary>
		private float PreferredTabWidth(int index)
		{
			float textW = (float)Renderer.Fonts.NormalFont.MeasureString(tabButtons[index].Text ?? string.Empty).X;
			float iconW = tabButtons[index].Texture != null ? tabButtons[index].IconSize + 6f : 0f;
			return Math.Max(TabMinWidth, textW + 16f + iconW);
		}

		private float UniformTabWidth()
		{
			float w = TabMinWidth;
			for (int i = 0; i < tabButtons.Length; i++)
			{
				w = Math.Max(w, PreferredTabWidth(i));
			}
			return w;
		}

		/// <summary>Total width the tabs want at their preferred widths (plus arrows when shown).</summary>
		public float PreferredWidth()
		{
			if (tabButtons.Length == 0) return 0f;
			float w = BarPaddingX * 2f + (ShowArrows ? ArrowWidth * 2f + Spacing * 2f : 0f);
			for (int i = 0; i < tabButtons.Length; i++)
			{
				w += PreferredTabWidth(i) + (i > 0 ? Spacing : 0f);
			}
			return w;
		}

		/// <summary>How many tabs fit at their minimum widths alongside both arrows.</summary>
		private int VisibleCapacity()
		{
			if (tabButtons.Length == 0) return 0;
			double usable = Size.X - BarPaddingX * 2.0 - (ShowArrows ? ArrowWidth * 2f + Spacing : 0f);
			int capacity = 0;
			double used = 0.0;
			for (int i = 0; i < tabButtons.Length; i++)
			{
				double w = TabSizingMode == GLTabSizingMode.Uniform ? UniformTabWidth() : PreferredTabWidth(i);
				double need = used + (capacity > 0 ? Spacing : 0.0) + w;
				if (capacity > 0 && need > usable) break;
				used = need;
				capacity++;
			}
			return (int)OpenTK.MathHelper.Clamp(capacity, 1, System.Math.Max(1, tabButtons.Length));
		}

		/// <summary>Height available to the tab strip (bar height minus vertical padding).</summary>
		private float StripHeight => (float)System.Math.Max(1.0, Size.Y - BarPaddingY * 2.0);

		/// <summary>Applies the current <see cref="TabSizingMode"/> to one tab.</summary>
		private void ApplyTabSizing(int index, float uniformWidth)
		{
			GLTabButton tab = tabButtons[index];
			float height = StripHeight;
			float pref = PreferredTabWidth(index);
			switch (TabSizingMode)
			{
				case GLTabSizingMode.FitContent:
					tab.SizeFlagHorizontal = GLSizeFlag.None;
					tab.MinSize = new Vector2(pref, height);
					tab.Size = new Vector2(pref, height);
					break;
				case GLTabSizingMode.Uniform:
					tab.SizeFlagHorizontal = GLSizeFlag.None;
					tab.MinSize = new Vector2(uniformWidth, height);
					tab.Size = new Vector2(uniformWidth, height);
					break;
				case GLTabSizingMode.Justify:
					GLUI.ExpandHorizontal(tab, pref);
					tab.MinSize = new Vector2(pref, height);
					break;
				default: // Expand
					GLUI.ExpandHorizontal(tab, 1f);
					tab.MinSize = new Vector2(pref, height);
					break;
			}
		}

		/// <summary>Scrolls the strip so the given tab is visible.</summary>
		public void EnsureTabVisible(int index)
		{
			if (tabButtons.Length == 0) return;
			int capacity = VisibleCapacity();
			if (index < firstVisibleTab) firstVisibleTab = index;
			else if (index >= firstVisibleTab + capacity) firstVisibleTab = index - capacity + 1;
			int maxStart = System.Math.Max(0, tabButtons.Length - capacity);
			firstVisibleTab = (int)OpenTK.MathHelper.Clamp(firstVisibleTab, 0, maxStart);
		}

		/// <summary>Offset arrows move the selection and page the strip when needed.</summary>
		private void StepTab(int delta)
		{
			if (tabButtons.Length == 0) return;
			int capacity = VisibleCapacity();
			int lastVisible = firstVisibleTab + capacity - 1;
			if (delta < 0)
			{
				if (selectedTab > firstVisibleTab)
				{
					SelectedTab = selectedTab - 1;
				}
				else if (firstVisibleTab > 0)
				{
					firstVisibleTab--;
					SelectedTab = firstVisibleTab;
				}
			}
			else
			{
				if (selectedTab < lastVisible)
				{
					SelectedTab = selectedTab + 1;
				}
				else if (lastVisible < tabButtons.Length - 1)
				{
					firstVisibleTab++;
					SelectedTab = System.Math.Min(tabButtons.Length - 1, firstVisibleTab + capacity - 1);
				}
			}
			EnsureTabVisible(selectedTab);
		}

		public override void PerformLayout()
		{
			if (IsLayoutSuspended) return;
			strip.SetAnchors(0f, 0f, 1f, 1f, BarPaddingX, BarPaddingY, -BarPaddingX, -BarPaddingY);
			strip.Spacing = Spacing;
			previousButton.Size = new Vector2(ArrowWidth, StripHeight);
			nextButton.Size = new Vector2(ArrowWidth, StripHeight);
			previousButton.BackgroundAlpha = ButtonBackgroundAlpha;
			nextButton.BackgroundAlpha = ButtonBackgroundAlpha;

			int capacity = VisibleCapacity();
			int maxStart = System.Math.Max(0, tabButtons.Length - capacity);
			firstVisibleTab = (int)OpenTK.MathHelper.Clamp(firstVisibleTab, 0, maxStart);
			float uniformWidth = TabSizingMode == GLTabSizingMode.Uniform ? UniformTabWidth() : 0f;
			for (int i = 0; i < tabButtons.Length; i++)
			{
				tabButtons[i].IsVisible = i >= firstVisibleTab && i < firstVisibleTab + capacity;
				tabButtons[i].BackgroundAlpha = TabBackgroundAlpha;
				ApplyTabSizing(i, uniformWidth);
				if (TabSizingMode == GLTabSizingMode.Justify || TabSizingMode == GLTabSizingMode.Expand)
				{
					tabButtons[i].Size = new Vector2(tabButtons[i].Size.X, StripHeight);
				}
			}
			previousButton.IsVisible = ShowArrows;
			nextButton.IsVisible = ShowArrows;
			previousButton.Enabled = selectedTab > 0 || firstVisibleTab > 0;
			nextButton.Enabled = tabButtons.Length > 0 &&
			                     (selectedTab < tabButtons.Length - 1 || firstVisibleTab + capacity < tabButtons.Length);

			base.PerformLayout();
		}
	}
}
