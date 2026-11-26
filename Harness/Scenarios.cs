using CollectionViewUnboundCellsRepro.Pages;

namespace CollectionViewUnboundCellsRepro.Harness;

public sealed record Scenario(string Name, Cleanup Cleanup, ItemsChange Change);

public static class Scenarios
{
	public static readonly IReadOnlyList<Scenario> All =
	[
		new("Handler cleanup, no change", Cleanup.OnHandlerDisconnect, ItemsChange.None),
		new("Handler cleanup, scrolled to the end and back", Cleanup.OnHandlerDisconnect, ItemsChange.ScrollToEndAndBack),
		new("Handler cleanup, ItemsSource replaced by a shorter list", Cleanup.OnHandlerDisconnect, ItemsChange.ReplaceWithShorterList),
		new("Handler cleanup, first 10 items removed", Cleanup.OnHandlerDisconnect, ItemsChange.RemoveFirstItems),
		new("Handler cleanup, items cleared and refilled", Cleanup.OnHandlerDisconnect, ItemsChange.ClearAndRefill),
		new("PlatformBehavior cleanup, no change", Cleanup.OnBehaviorDetach, ItemsChange.None),
		new("PlatformBehavior cleanup, ItemsSource replaced by a shorter list", Cleanup.OnBehaviorDetach, ItemsChange.ReplaceWithShorterList),
		new("PlatformBehavior cleanup, first 10 items removed", Cleanup.OnBehaviorDetach, ItemsChange.RemoveFirstItems),
	];

	/// <summary>The scenarios of REPRO_SCENARIOS (all by default).</summary>
	public static IReadOnlyList<Scenario> Selected =>
		ReproOptions.ScenarioIndices?.Select(i => All[i]).ToList() ?? All;
}
