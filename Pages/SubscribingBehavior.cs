#if IOS
using PlatformView = UIKit.UIView;
#elif ANDROID
using PlatformView = Android.Views.View;
#endif

namespace CollectionViewUnboundCellsRepro.Pages;

/// <summary>
/// A platform behavior that subscribes to <see cref="AppEvents"/> while it is attached, like a touch or keyboard
/// behavior that listens to a platform event.
/// </summary>
public sealed class SubscribingBehavior : PlatformBehavior<ItemView>
{
	ItemView? _view;

	public Harness.CellTracker? Tracker => _view?.Tracker;

	protected override void OnAttachedTo(ItemView bindable, PlatformView platformView)
	{
		base.OnAttachedTo(bindable, platformView);
		_view = bindable;
		bindable.Tracker.BehaviorsAttached++;
		AppEvents.Changed += OnAppEvent;
	}

	protected override void OnDetachedFrom(ItemView bindable, PlatformView platformView)
	{
		AppEvents.Changed -= OnAppEvent;
		bindable.Tracker.BehaviorsDetached++;
		_view = null;
		base.OnDetachedFrom(bindable, platformView);
	}

	void OnAppEvent(object? sender, EventArgs e)
	{
		if (_view is not null) _view.Opacity = 0.5;
	}
}
