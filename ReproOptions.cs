namespace CollectionViewUnboundCellsRepro;

public enum ReproMode
{
	/// <summary>Stock MAUI: CollectionViewHandler2 (Items2) on iOS.</summary>
	Stock,

	/// <summary>iOS: the legacy CollectionViewHandler (Items).</summary>
	Items1,

	/// <summary>DisconnectingCollectionViewHandler: disconnects the unbound / recycled cell views on teardown.</summary>
	Fix,
}

/// <summary>
/// Options, read from REPRO_* environment variables: set through SIMCTL_CHILD_REPRO_* by run-ios.sh, and from the
/// debug.cvcells.* system properties set by run-android.sh (see MainApplication).
/// </summary>
public static class ReproOptions
{
	/// <summary>REPRO_MODE: stock (default), items1 or fix.</summary>
	public static ReproMode Mode => Environment.GetEnvironmentVariable("REPRO_MODE")?.ToLowerInvariant() switch
	{
		"items1" => ReproMode.Items1,
		"fix" => ReproMode.Fix,
		_ => ReproMode.Stock,
	};

	/// <summary>REPRO_AUTORUN=1: run the scenarios at startup, then re-check at <see cref="IdleChecks"/>.</summary>
	public static bool AutoRun => Environment.GetEnvironmentVariable("REPRO_AUTORUN") == "1";

	/// <summary>REPRO_SCENARIOS: comma-separated scenario indices for the auto-run (default: all).</summary>
	public static IReadOnlyList<int>? ScenarioIndices => ParseList("REPRO_SCENARIOS");

	/// <summary>REPRO_IDLE: comma-separated delays (s) of the re-checks after the auto-run.</summary>
	public static IReadOnlyList<int> IdleChecks => ParseList("REPRO_IDLE") ?? [10];

	public static string ModeDescription => Mode switch
	{
#if IOS
		ReproMode.Items1 => "legacy CollectionViewHandler (Items)",
		ReproMode.Fix => "DisconnectingCollectionViewHandler (Items2)",
		_ => "stock MAUI (CollectionViewHandler2, Items2)",
#else
		ReproMode.Items1 => "items1 (iOS only: stock MAUI here)",
		ReproMode.Fix => "DisconnectingCollectionViewHandler",
		_ => "stock MAUI",
#endif
	};

	static IReadOnlyList<int>? ParseList(string name) =>
		Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value.Split(',').Select(int.Parse).ToList() : null;
}
