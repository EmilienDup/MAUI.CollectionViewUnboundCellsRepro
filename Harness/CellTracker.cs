using System.Runtime.CompilerServices;
using CollectionViewUnboundCellsRepro.Pages;

namespace CollectionViewUnboundCellsRepro.Harness;

public enum Verdict { Ok, MissedCleanup, Leak }

public sealed record Row(string Label, string Value, bool Bad);

public sealed record Snapshot(Verdict Verdict, string Summary, IReadOnlyList<Row> Rows)
{
	public string Icon => Verdict switch { Verdict.Leak => "❌", Verdict.MissedCleanup => "⚠️", _ => "✅" };

	public string Label => Verdict switch { Verdict.Leak => "LEAK", Verdict.MissedCleanup => "MISSED", _ => "OK" };
}

/// <summary>
/// Tracks the pages and item views of one scenario with weak references only, and counts handler connections and
/// behavior attachments. The item views report to it (<see cref="ItemView.Tracker"/>).
/// </summary>
public sealed class CellTracker
{
	readonly List<WeakReference<ItemView>> _views = [];
	readonly List<WeakReference<Page>> _pages = [];
	int _cycleStart;

	public int HandlersConnected { get; set; }
	public int HandlersDisconnected { get; set; }
	public int BehaviorsAttached { get; set; }
	public int BehaviorsDetached { get; set; }

	/// <summary>Item views out of the visual tree (no parent) but with a connected handler, just before the pop.</summary>
	public int UnboundBeforePop { get; private set; }

	/// <summary>Item views whose handler is still connected after the page was popped and torn down.</summary>
	public int ConnectedAfterPop { get; private set; }

	/// <summary>Part of <see cref="ConnectedAfterPop"/> with no parent.</summary>
	public int ConnectedAfterPopNoParent { get; private set; }

	public void Register(ItemView view) => _views.Add(new(view));

	public void TrackPage(Page page) => _pages.Add(new(page));

	public void BeginCycle() => _cycleStart = _views.Count;

	[MethodImpl(MethodImplOptions.NoInlining)]
	public void CountBeforePop() =>
		UnboundBeforePop += CycleViews().Count(v => v.Handler is not null && v.Parent is null);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public void CountAfterPop()
	{
		foreach (var view in CycleViews().Where(v => v.Handler is not null))
		{
			ConnectedAfterPop++;
			if (view.Parent is null) ConnectedAfterPopNoParent++;
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public Snapshot Snapshot()
	{
		var pagesAlive = _pages.Count(p => p.TryGetTarget(out _));
		var viewsAlive = _views.Count(v => v.TryGetTarget(out _));
		var subscribed = AppEvents.Subscribers.Count(t =>
			(t as ItemView)?.Tracker == this || (t as SubscribingBehavior)?.Tracker == this);

		var rows = new List<Row>
		{
			new("Pages alive", $"{pagesAlive} / {_pages.Count}", pagesAlive > 0),
			new("Item views alive", $"{viewsAlive} / {_views.Count}", viewsAlive > 0),
			new("No parent + handler, before pop", $"{UnboundBeforePop}", false),
			new("Handler connected after pop", $"{ConnectedAfterPop} (no parent: {ConnectedAfterPopNoParent})", ConnectedAfterPop > 0),
			new("Handlers connected / disconnected", $"{HandlersConnected} / {HandlersDisconnected}", HandlersConnected != HandlersDisconnected),
		};
		if (BehaviorsAttached > 0)
			rows.Add(new("Behaviors attached / detached", $"{BehaviorsAttached} / {BehaviorsDetached}", BehaviorsAttached != BehaviorsDetached));
		rows.Add(new("Still subscribed to AppEvents", $"{subscribed}", subscribed > 0));

		var verdict = pagesAlive > 0 || viewsAlive > 0 ? Verdict.Leak
			: ConnectedAfterPop > 0 || BehaviorsAttached != BehaviorsDetached ? Verdict.MissedCleanup
			: Verdict.Ok;
		var summary = verdict switch
		{
			Verdict.Leak when pagesAlive > 0 => $"Leak: {pagesAlive} of {_pages.Count} pages still alive",
			Verdict.Leak => $"Leak: {viewsAlive} of {_views.Count} item views still alive",
			Verdict.MissedCleanup => "Everything collected, but some cleanup never ran",
			_ => $"OK: {_views.Count} item views disconnected and collected",
		};
		return new Snapshot(verdict, summary, rows);
	}

	IEnumerable<ItemView> CycleViews() =>
		_views.Skip(_cycleStart).Select(w => w.TryGetTarget(out var view) ? view : null).OfType<ItemView>();
}
