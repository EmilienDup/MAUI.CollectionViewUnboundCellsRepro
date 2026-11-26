using CollectionViewUnboundCellsRepro.Harness;

namespace CollectionViewUnboundCellsRepro.Pages;

/// <summary>How the item view releases its subscription to <see cref="AppEvents"/>.</summary>
public enum Cleanup
{
	/// <summary>
	/// The view subscribes when it gets a handler and unsubscribes when its handler is disconnected (Handler set to
	/// null): the usual MAUI pattern for platform resources.
	/// </summary>
	OnHandlerDisconnect,

	/// <summary>A <see cref="PlatformBehavior{TView}"/> subscribes when it is attached and unsubscribes when detached.</summary>
	OnBehaviorDetach,
}

/// <summary>The root view of the item template.</summary>
public sealed class ItemView : ContentView
{
	readonly Cleanup _cleanup;
	readonly Label _label = new() { Padding = new Thickness(16, 12) };
	bool _subscribed;

	public ItemView(Cleanup cleanup, CellTracker tracker)
	{
		_cleanup = cleanup;
		Tracker = tracker;
		tracker.Register(this);
		Content = _label;
		if (cleanup == Cleanup.OnBehaviorDetach)
			Behaviors.Add(new SubscribingBehavior());
	}

	public CellTracker Tracker { get; }

	protected override void OnBindingContextChanged()
	{
		base.OnBindingContextChanged();
		_label.Text = BindingContext as string;
	}

	protected override void OnHandlerChanged()
	{
		base.OnHandlerChanged();
		if (Handler is not null)
		{
			Tracker.HandlersConnected++;
			if (_cleanup == Cleanup.OnHandlerDisconnect && !_subscribed)
			{
				AppEvents.Changed += OnAppEvent;
				_subscribed = true;
			}
		}
		else
		{
			Tracker.HandlersDisconnected++;
			if (_subscribed)
			{
				AppEvents.Changed -= OnAppEvent;
				_subscribed = false;
			}
		}
	}

	void OnAppEvent(object? sender, EventArgs e) => _label.TextColor = Colors.Red;
}
