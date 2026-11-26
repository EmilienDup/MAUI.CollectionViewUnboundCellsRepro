#if IOS || MACCATALYST || ANDROID
using System.Runtime.CompilerServices;
#if IOS || MACCATALYST
using BaseHandler = Microsoft.Maui.Controls.Handlers.Items2.CollectionViewHandler2;
using PlatformView = UIKit.UIView;
#elif ANDROID
using BaseHandler = Microsoft.Maui.Controls.Handlers.Items.CollectionViewHandler;
using PlatformView = AndroidX.RecyclerView.Widget.RecyclerView;
#endif

namespace CollectionViewUnboundCellsRepro;

/// <summary>
/// The default CollectionView handler (Items2 on iOS / Mac Catalyst, Items on Android), plus: when it is disconnected,
/// it disconnects the handlers of the views that were logical children of the CollectionView (item views, group
/// headers / footers, Header, Footer, EmptyView) and that are now orphaned or still its children.
/// </summary>
/// <remarks>
/// A cell that is unbound (iOS: <c>TemplatedCell2.Unbind()</c>) or recycled (Android:
/// <c>TemplatedItemViewHolder.Recycle()</c>) removes its view from the CollectionView's logical children but keeps the
/// view's handler connected, so that the cell can be reused. Page teardown (<c>DisconnectHandlers()</c>) walks the
/// logical tree, so it never reaches these views and their handlers are never disconnected. The legacy iOS Items
/// handler does disconnect them (<c>ItemsViewController.UnbindRealizedTemplatedCells</c>).
/// </remarks>
public class DisconnectingCollectionViewHandler : BaseHandler
{
	// Weak keys: an Android view holder evicted from the recycled pool must still be collectable.
	readonly ConditionalWeakTable<Element, object?> _children = new();

	protected override void ConnectHandler(PlatformView platformView)
	{
		base.ConnectHandler(platformView);
		VirtualView.ChildAdded += OnChildAdded;
	}

	protected override void DisconnectHandler(PlatformView platformView)
	{
		var itemsView = VirtualView;
		itemsView.ChildAdded -= OnChildAdded;

		// After base: the items source (iOS) / adapter (Android) is torn down, so no cell can be bound again.
		base.DisconnectHandler(platformView);

		foreach (var (element, _) in _children)
		{
			// Skip a view that was moved to another parent since (a reused Header or EmptyView instance, for example).
			if (element is IView view && (element.Parent is null || element.Parent == itemsView))
				view.DisconnectHandlers();
		}
		_children.Clear();
	}

	void OnChildAdded(object? sender, ElementEventArgs e) => _children.TryAdd(e.Element, null);
}
#endif
