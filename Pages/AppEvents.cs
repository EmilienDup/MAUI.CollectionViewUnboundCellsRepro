namespace CollectionViewUnboundCellsRepro.Pages;

/// <summary>
/// Stands for any object that lives as long as the app (a settings or connectivity service, a messenger, a native
/// notification center): a view that subscribes to it stays alive until it unsubscribes.
/// </summary>
public static class AppEvents
{
	public static event EventHandler? Changed;

	public static IEnumerable<object?> Subscribers => Changed?.GetInvocationList().Select(d => d.Target) ?? [];
}
