using System;
using OpenBveApi.Math;

namespace LibRender2.Primitives
{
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
				TabChanged?.Invoke(this, selectedTab);
			}
		}

		public GLTabBar(BaseRenderer renderer) : base(renderer)
		{
			IsVisible = true;
			Size = new Vector2(330, 24);

			strip = GLUI.Row(renderer, Spacing);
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
				GLUI.ExpandHorizontal(tab);
				tabButtons[i] = tab;
				strip.Children.Add(tab);
			}
			strip.Children.Add(nextButton);
			firstVisibleTab = 0;
			selectedTab = -1;
			if (tabButtons.Length > 0)
			{
				selectedTab = 0;
				tabButtons[0].Selected = true;
			}
		}

		/// <summary>How many tabs fit at the preferred width alongside both arrows.</summary>
		private int VisibleCapacity()
		{
			if (tabButtons.Length == 0) return 0;
			double usable = strip.Size.X - ArrowWidth * 2f - strip.Spacing;
			double perTab = System.Math.Max(1.0, TabPreferredWidth + strip.Spacing);
			int capacity = (int)System.Math.Floor(usable / perTab);
			return (int)System.Math.Max(1, System.Math.Min(capacity, tabButtons.Length));
		}

		/// <summary>Scrolls the strip so the given tab is visible.</summary>
		public void EnsureTabVisible(int index)
		{
			if (tabButtons.Length == 0) return;
			int capacity = VisibleCapacity();
			if (index < firstVisibleTab) firstVisibleTab = index;
			else if (index >= firstVisibleTab + capacity) firstVisibleTab = index - capacity + 1;
			int maxStart = System.Math.Max(0, tabButtons.Length - capacity);
			firstVisibleTab = (int)System.Math.Max(0, System.Math.Min(firstVisibleTab, maxStart));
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
			strip.Size = Size;
			strip.Spacing = Spacing;
			previousButton.Size = new Vector2(ArrowWidth, (float)System.Math.Max(1.0, Size.Y));
			nextButton.Size = new Vector2(ArrowWidth, (float)System.Math.Max(1.0, Size.Y));
			previousButton.BackgroundAlpha = ButtonBackgroundAlpha;
			nextButton.BackgroundAlpha = ButtonBackgroundAlpha;

			int capacity = VisibleCapacity();
			int maxStart = System.Math.Max(0, tabButtons.Length - capacity);
			firstVisibleTab = (int)System.Math.Max(0, System.Math.Min(firstVisibleTab, maxStart));
			for (int i = 0; i < tabButtons.Length; i++)
			{
				tabButtons[i].IsVisible = i >= firstVisibleTab && i < firstVisibleTab + capacity;
				tabButtons[i].BackgroundAlpha = TabBackgroundAlpha;
				tabButtons[i].MinSize = new Vector2(TabMinWidth, tabButtons[i].MinSize.Y);
				tabButtons[i].Size = new Vector2(tabButtons[i].Size.X, (float)System.Math.Max(1.0, Size.Y));
			}
			previousButton.Enabled = selectedTab > 0 || firstVisibleTab > 0;
			nextButton.Enabled = tabButtons.Length > 0 &&
			                     (selectedTab < tabButtons.Length - 1 || firstVisibleTab + capacity < tabButtons.Length);

			base.PerformLayout();
		}
	}
}
