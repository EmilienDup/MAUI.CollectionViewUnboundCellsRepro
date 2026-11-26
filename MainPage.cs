using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CollectionViewUnboundCellsRepro.Harness;
using CollectionViewUnboundCellsRepro.Pages;

namespace CollectionViewUnboundCellsRepro;

/// <summary>
/// For each scenario: pushes a page, changes its items, pops it, <see cref="Cycles"/> times. Then counts the item views
/// whose handler was never disconnected, forces full GCs and counts the item views still alive. Results are shown as
/// cards and logged as [REPRO] lines on the console.
/// </summary>
public class MainPage : ContentPage
{
	const int Cycles = 3;

	readonly ScrollView _scroll;
	readonly VerticalStackLayout _runs = new() { Spacing = 12 };
	readonly List<Button> _buttons = [];
	readonly List<ScenarioCard> _cards = [];
	bool _autoRunStarted;
	int _runCount;

	static string EnvironmentDescription =>
#if DEBUG
		"Debug build · " +
#else
		"Release build · " +
#endif
		$"{RuntimeInformation.FrameworkDescription} · {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}";

	public MainPage()
	{
		Title = $"Unbound cells · {ReproOptions.Mode}";
		var stack = new VerticalStackLayout { Padding = 16, Spacing = 12 };

		stack.Add(Ui.Card(new VerticalStackLayout
		{
			Spacing = 4,
			Children =
			{
				Ui.SectionTitle("Configuration"),
				Ui.Caption($"Mode: {ReproOptions.ModeDescription}\n{EnvironmentDescription}"),
				Ui.Caption($"Each scenario: {Cycles} × (push, change the items, pop), then forced full GCs. " +
				           "✅ all disconnected and collected · ⚠️ collected, but some cleanup never ran · ❌ item views leak"),
			},
		}));

		var runAll = NewButton("Run all scenarios", () => Run(Scenarios.All));
		var recheck = NewButton("GC + re-check", () => RecheckAll("manual"));
		var actions = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8 };
		actions.Add(runAll, 0, 0);
		actions.Add(recheck, 1, 0);
		stack.Add(actions);

		stack.Add(_runs);

		var scenarioButtons = new VerticalStackLayout { Spacing = 6, Children = { Ui.SectionTitle("Run one scenario") } };
		foreach (var scenario in Scenarios.All)
		{
			var button = NewButton(scenario.Name, () => Run([scenario]));
			button.FontSize = 13;
			button.LineBreakMode = LineBreakMode.WordWrap;
			scenarioButtons.Add(button);
		}
		stack.Add(Ui.Card(scenarioButtons));

		Content = _scroll = new ScrollView { Content = stack };
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (_autoRunStarted || !ReproOptions.AutoRun) return;
		_autoRunStarted = true;

		await Task.Delay(1000);
		await Run(Scenarios.Selected);

		var start = DateTime.UtcNow;
		foreach (var seconds in ReproOptions.IdleChecks)
		{
			var delay = start.AddSeconds(seconds) - DateTime.UtcNow;
			if (delay > TimeSpan.Zero) await Task.Delay(delay);
			await RecheckAll($"idle +{seconds}s");
		}
		Log("DONE");
	}

	Button NewButton(string text, Func<Task> action)
	{
		var button = new Button { Text = text };
		button.Clicked += async (_, _) => await Exclusive(action);
		_buttons.Add(button);
		return button;
	}

	async Task Exclusive(Func<Task> action)
	{
		foreach (var button in _buttons) button.IsEnabled = false;
		try
		{
			await action();
		}
		catch (Exception ex)
		{
			Log("ERROR " + ex);
			_runs.Insert(0, Ui.Card(Ui.Caption("ERROR " + ex)));
		}
		finally
		{
			foreach (var button in _buttons) button.IsEnabled = true;
		}
	}

	async Task Run(IReadOnlyList<Scenario> scenarios)
	{
		_runCount++;
		Log($"run #{_runCount}: mode {ReproOptions.ModeDescription}, {EnvironmentDescription.Replace(" · ", ", ")}");
		var run = new VerticalStackLayout
		{
			Spacing = 8,
			Children = { Ui.SectionTitle($"Run #{_runCount} · {scenarios.Count} scenario{(scenarios.Count > 1 ? "s" : "")} · {DateTime.Now:HH:mm:ss}") },
		};
		_runs.Insert(0, run); // newest run first

		foreach (var scenario in scenarios)
		{
			var card = new ScenarioCard(scenario);
			_cards.Add(card);
			run.Add(card);
			await _scroll.ScrollToAsync(card, ScrollToPosition.MakeVisible, animated: false);
			await Run(card);
		}
	}

	async Task Run(ScenarioCard card)
	{
		var tracker = card.Tracker;
		for (var i = 0; i < Cycles; i++)
		{
			card.SetRunning($"cycle {i + 1} of {Cycles}…");
			tracker.BeginCycle();
			await PushAndChange(card.Scenario, tracker);
			tracker.CountBeforePop();
			await Navigation.PopAsync(animated: true);
			await Task.Delay(1000); // the page disconnects its handlers once it is unloaded
			tracker.CountAfterPop();
		}

		card.SetRunning("forcing GCs…");
		await FullGc();
		Check(card, "after GC");
	}

	// Kept out of the state machine of Run, so that no local of Run keeps a page alive.
	[MethodImpl(MethodImplOptions.NoInlining)]
	async Task PushAndChange(Scenario scenario, CellTracker tracker)
	{
		var page = new ItemsPage(scenario.Cleanup, tracker);
		tracker.TrackPage(page);
		await Navigation.PushAsync(page, animated: true);
		await page.WhenLoaded;
		await Task.Delay(500); // let the CollectionView realize its cells
		await page.ApplyAsync(scenario.Change);
	}

	async Task RecheckAll(string label)
	{
		if (_cards.Count == 0) return;
		await FullGc();
		foreach (var card in _cards) Check(card, label);
	}

	static void Check(ScenarioCard card, string label)
	{
		var snapshot = card.Tracker.Snapshot();
		card.AddCheck(label, snapshot);
		Log($"{snapshot.Icon} {snapshot.Label,-6} [{card.Scenario.Name}] {label}: " +
		    string.Join("; ", snapshot.Rows.Select(r => $"{r.Label} {r.Value}")));
	}

	static async Task FullGc()
	{
		for (var i = 0; i < 4; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			await Task.Delay(100); // let the main thread run: native objects are released there
		}
	}

	static void Log(string message) => Console.WriteLine("[REPRO] " + message);
}
