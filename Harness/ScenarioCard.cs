using Microsoft.Maui.Controls.Shapes;

namespace CollectionViewUnboundCellsRepro.Harness;

/// <summary>Result of one scenario: status icon, counters and history of the checks.</summary>
public sealed class ScenarioCard : Border
{
	readonly Label _icon = new() { Text = "⏳", FontSize = 22, VerticalOptions = LayoutOptions.Start };
	readonly Label _status = new() { FontSize = 13, FontAttributes = FontAttributes.Bold };
	readonly Grid _rows = new() { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], RowSpacing = 2, IsVisible = false };
	readonly Label _checks = Ui.Caption("");
	readonly List<string> _history = [];

	public ScenarioCard(Scenario scenario)
	{
		Scenario = scenario;
		Ui.StyleCard(this);
		_checks.IsVisible = false;

		var title = new Label { Text = scenario.Name, FontSize = 15, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };
		var body = new VerticalStackLayout { Spacing = 6, Children = { title, _status, _rows, _checks } };
		var layout = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 10 };
		layout.Add(_icon, 0, 0);
		layout.Add(body, 1, 0);
		Content = layout;
	}

	public Scenario Scenario { get; }

	public CellTracker Tracker { get; } = new();

	public void SetRunning(string text)
	{
		_icon.Text = "⏳";
		_status.Text = text;
		_status.TextColor = Ui.Secondary;
	}

	public void AddCheck(string label, Snapshot snapshot)
	{
		_icon.Text = snapshot.Icon;
		_status.Text = snapshot.Summary;
		_status.TextColor = snapshot.Verdict switch { Verdict.Leak => Ui.Bad, Verdict.MissedCleanup => Ui.Warn, _ => Ui.Good };

		_rows.Children.Clear();
		_rows.RowDefinitions.Clear();
		for (var i = 0; i < snapshot.Rows.Count; i++)
		{
			var row = snapshot.Rows[i];
			_rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
			_rows.Add(Ui.Caption(row.Label), 0, i);
			_rows.Add(new Label { Text = row.Value, FontSize = 12, FontFamily = "Menlo", TextColor = row.Bad ? Ui.Bad : Ui.Good }, 1, i);
		}
		_rows.IsVisible = true;

		_history.Add($"{snapshot.Icon} {label}");
		_checks.Text = "Checks: " + string.Join("   ", _history);
		_checks.IsVisible = true;
	}
}

public static class Ui
{
	public static readonly Color Good = Color.FromArgb("#1E8E3E");
	public static readonly Color Bad = Color.FromArgb("#D93025");
	public static readonly Color Warn = Color.FromArgb("#E37400");
	public static readonly Color Secondary = Colors.Gray;

	public static Label SectionTitle(string text) =>
		new() { Text = text, FontSize = 17, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };

	public static Label Caption(string text) =>
		new() { Text = text, FontSize = 12, TextColor = Secondary, LineBreakMode = LineBreakMode.WordWrap };

	public static Border Card(View content)
	{
		var border = new Border { Content = content };
		StyleCard(border);
		return border;
	}

	public static void StyleCard(Border border)
	{
		border.Padding = 12;
		border.StrokeThickness = 1;
		border.StrokeShape = new RoundRectangle { CornerRadius = 10 };
		border.SetAppThemeColor(Border.StrokeProperty, Color.FromArgb("#DADCE0"), Color.FromArgb("#3C4043"));
		border.SetAppThemeColor(VisualElement.BackgroundColorProperty, Colors.White, Color.FromArgb("#202124"));
	}
}
