<!-- Draft for https://github.com/dotnet/maui/issues/new?template=bug-report.yml. One section per form field. -->

# Title

CollectionView: unbound (iOS Items2) and recycled (Android) cell views never get their handler disconnected, so handler-based cleanup never runs and views (and pages on Android) leak

---

# Description

When a CollectionView cell is unbound (iOS, `CollectionViewHandler2`) or recycled (Android), MAUI removes the cell's
view from the CollectionView's logical children but keeps the view's handler connected, so that the cell can be
reused. When the page is popped, MAUI disconnects the handlers of the page's logical tree only. These cell views are
no longer in it, so **their handlers are never disconnected**, not even after the page is gone.

As a result, any cleanup tied to a handler disconnect never runs for these views. That is the usual place to release
platform resources and event subscriptions, and many controls and libraries rely on it. If such a view holds a
subscription to a long-lived object, it leaks:
- **iOS:** the item views leak.
- **Android:** the item views leak, and so does the popped page with everything it references: a view that stays
  alive keeps the page alive through its platform view and the `RecyclerView`.

When it happens:
- **iOS (Items2):** when the items change while cells are displayed (`ItemsSource` replaced, items removed).
- **Android:** also on a plain scroll, since every cell that scrolls off screen goes to the recycled pool.

The legacy iOS handler (`Items.CollectionViewHandler`) disconnects these views and doesn't have the problem.

### Mechanism

- **iOS:** [`TemplatedCell2.Unbind()`](https://github.com/dotnet/maui/blob/main/src/Controls/src/Core/Handlers/Items2/iOS/TemplatedCell2.cs) clears `BindingContext` and calls `RemoveLogicalChild(view)`, but keeps
  `PlatformHandler` connected. It's called from `ItemsViewController2.CellDisplayingEndedFromDelegate` when a cell
  ends display and its item no longer matches the items source.
  [`ItemsViewHandler2.DisconnectHandler`](https://github.com/dotnet/maui/blob/main/src/Controls/src/Core/Handlers/Items2/ItemsViewHandler2.iOS.cs) never disconnects the cell views.
- **Android:** [`TemplatedItemViewHolder.Recycle()`](https://github.com/dotnet/maui/blob/main/src/Controls/src/Core/Handlers/Items/Android/TemplatedItemViewHolder.cs), called from `ItemsViewAdapter.OnViewRecycled`,
  calls `RemoveLogicalChild(View)` and keeps the handler. [`ItemsViewHandler.DisconnectHandler`](https://github.com/dotnet/maui/blob/main/src/Controls/src/Core/Handlers/Items/ItemsViewHandler.Android.cs) doesn't
  disconnect the views of the recycled view holders either.
- **Page teardown:** [`ViewExtensions.DisconnectHandlers(page)`](https://github.com/dotnet/maui/blob/main/src/Core/src/ViewExtensions.cs) builds its list from
  `IVisualTreeElement.GetVisualChildren()`, which returns the logical children, so it never reaches these views.
- **Legacy iOS Items:** [`ItemsViewController.UnbindRealizedTemplatedCells`](https://github.com/dotnet/maui/blob/main/src/Controls/src/Core/Handlers/Items/iOS/ItemsViewController.cs) calls `DisconnectHandlers()` on
  every realized cell view when the handler disconnects, and so do `TemplatedCell.Bind` and
  `ClearMeasurementCells`. Items2 and the Android handler have no equivalent.

### Results

From the linked repro app: each scenario pushes a page with a CollectionView of 40 strings, optionally changes its
items, then pops it, 3 times, then forces full GCs. The item template doesn't reference the page. Its root view
subscribes to a static event, and releases the subscription either when its handler is disconnected (scenarios 0-4)
or in a `PlatformBehavior`'s `OnDetachedFrom` (scenarios 5-7).

❌ item views leak (on Android, the pages too) · ⚠️ everything collected, but handlers were never disconnected ·
✅ every handler disconnected, everything collected. The counts are item views alive / created.

| # | Scenario | iOS (Items2) | iOS legacy Items | Android |
|---|---|:-:|:-:|:-:|
| 0 | Handler cleanup, no change | ✅ | ✅ | ✅ |
| 1 | Handler cleanup, scrolled to the end and back | ✅ | ✅ | ❌ 87 / 150, pages 3 / 3 |
| 2 | Handler cleanup, `ItemsSource` replaced by a shorter list | ❌ 48 / 57 | ✅ | ❌ 57 / 66, pages 3 / 3 |
| 3 | Handler cleanup, first 10 items removed | ❌ 30 / 87 | ✅ | ❌ 30 / 87, pages 3 / 3 |
| 4 | Handler cleanup, items cleared and refilled | ✅ | ✅ | ❌ 42 / 99, pages 3 / 3 |
| 5 | PlatformBehavior cleanup, no change | ✅ | ✅ | ✅ |
| 6 | PlatformBehavior cleanup, `ItemsSource` replaced by a shorter list | ⚠️ | ✅ | ⚠️ |
| 7 | PlatformBehavior cleanup, first 10 items removed | ⚠️ | ✅ | ⚠️ |

- **Leaked views:** they stay alive as long as the app runs, because they are still subscribed. iOS Release gives the
  same results as Debug.
- **PlatformBehavior:** the behaviors detach on `Unloaded`, so nothing leaks. Their views' handlers are still never
  disconnected.

---

# Steps to Reproduce

1. Create a new .NET MAUI app and set `MainPage = new NavigationPage(new MainPage())`.
2. Add an item view that holds a subscription while it has a handler, and a page that uses it:

   ```csharp
   public static class AppEvents
   {
       public static event EventHandler? Changed;   // any app-lifetime service
   }

   public class ItemView : ContentView
   {
       public static int Connected;                  // item views whose handler is connected

       readonly Label _label = new();

       public ItemView() => Content = _label;

       protected override void OnBindingContextChanged()
       {
           base.OnBindingContextChanged();
           _label.Text = BindingContext as string;
       }

       protected override void OnHandlerChanged()
       {
           base.OnHandlerChanged();
           if (Handler is not null) { Connected++; AppEvents.Changed += OnChanged; }
           else { Connected--; AppEvents.Changed -= OnChanged; }
       }

       void OnChanged(object? sender, EventArgs e) { }
   }

   public class ItemsPage : ContentPage
   {
       public ItemsPage()
       {
           Content = CollectionView = new CollectionView
           {
               ItemsSource = Enumerable.Range(0, 40).Select(i => $"Item {i}").ToList(),
               ItemTemplate = new DataTemplate(() => new ItemView()),
           };
       }

       public CollectionView CollectionView { get; }
   }
   ```

3. From `MainPage`, run this:

   ```csharp
   var page = new ItemsPage();
   await Navigation.PushAsync(page);
   await Task.Delay(500);
   page.CollectionView.ItemsSource = new List<string> { "New 0", "New 1", "New 2" };
   await Task.Delay(500);
   await Navigation.PopAsync();
   await Task.Delay(1000); // the popped page disconnects its handlers once it is unloaded
   Console.WriteLine($"item views still connected: {ItemView.Connected}");
   ```

   On Android, scrolling to the end and back before the pop (instead of replacing `ItemsSource`) also reproduces it.

**Expected outcome:** `item views still connected: 0`. Every item view created for the popped page has its handler
disconnected, as with the legacy iOS handler.

**Actual outcome:** item views keep their handler forever, and with it their subscription. In the repro app, that's
16 views per visit on iOS and 19 on Android when `ItemsSource` is replaced. On Android, the popped pages are never
collected either.

The linked repro automates 8 scenarios and compares 3 modes: stock, the legacy iOS handler, and the workaround below.
Run `./run-ios.sh stock|items1|fix` on a booted simulator or `./run-android.sh stock|fix` on a device. The scripts
print one line per scenario. The app can also be run by hand, with one button per scenario.

---

# Link to public reproduction project repository

<!-- TODO: push the repro and paste the URL here -->

---

# Version with bug

11.0.10

# Is this a regression from previous behavior?

Not sure, did not test other versions

<!-- On iOS, the legacy Items handler (the default before Items2) doesn't have the problem. -->

# Last version that worked well

Unknown/Other

# Affected platforms

iOS, Android

# Affected platform versions

iOS 27.2 simulator (iPhone 17), Android 17 (Pixel 9a). .NET SDK 11.0.100, Microsoft.iOS 27.2, CoreCLR. Not tested: a
physical iOS device, Mac Catalyst (same Items2 handler), Windows, Mono, Shell navigation, other MAUI versions, an
Android Release build.

---

# Did you find any workaround?

A handler that extends the default one on each platform. It records every view added to the CollectionView. When the
CollectionView's handler is disconnected, it disconnects the views that are orphaned or still its children:

```csharp
#if IOS || MACCATALYST || ANDROID
using System.Runtime.CompilerServices;
#if IOS || MACCATALYST
using BaseHandler = Microsoft.Maui.Controls.Handlers.Items2.CollectionViewHandler2;
using PlatformView = UIKit.UIView;
#elif ANDROID
using BaseHandler = Microsoft.Maui.Controls.Handlers.Items.CollectionViewHandler;
using PlatformView = AndroidX.RecyclerView.Widget.RecyclerView;
#endif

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

// MauiProgram
builder.ConfigureMauiHandlers(h => h.AddHandler<CollectionView, DisconnectingCollectionViewHandler>());
```

It fixes every scenario above on iOS and Android.

Limits:
- **Timing:** it only acts when the CollectionView itself is torn down.
- **Android recycled pool:** a view holder dropped from the pool while the page is alive stays connected until then.
- **Other controls:** it doesn't cover `CarouselView`.

On iOS, switching back to the legacy handler (`AddHandler<CollectionView, Items.CollectionViewHandler>()`, now
obsolete) also avoids it.

**Suggested fix in MAUI:** when the ItemsView handler disconnects, disconnect the handlers of every item view it
created, not only the ones still in the logical tree.
- **iOS Items2:** do what the legacy `ItemsViewController.UnbindRealizedTemplatedCells` does.
- **Android:** include the views of recycled view holders, both at teardown and when RecyclerView evicts them from
  the pool.

---

# Relevant log output

<!-- The form renders this field as code: paste the lines below without backticks. -->

```
run #1: mode stock MAUI (CollectionViewHandler2, Items2), Debug build, .NET 11.0.0, iOS 27.2
✅ OK     [Handler cleanup, no change] after GC: Pages alive 0 / 3; Item views alive 0 / 57; No parent + handler, before pop 0; Handler connected after pop 0 (no parent: 0); Handlers connected / disconnected 57 / 57; Still subscribed to AppEvents 0
✅ OK     [Handler cleanup, scrolled to the end and back] after GC: Pages alive 0 / 3; Item views alive 0 / 120; No parent + handler, before pop 0; Handler connected after pop 0 (no parent: 0); Handlers connected / disconnected 120 / 120; Still subscribed to AppEvents 0
❌ LEAK   [Handler cleanup, ItemsSource replaced by a shorter list] after GC: Pages alive 0 / 3; Item views alive 48 / 57; No parent + handler, before pop 48; Handler connected after pop 48 (no parent: 48); Handlers connected / disconnected 57 / 9; Still subscribed to AppEvents 48
❌ LEAK   [Handler cleanup, first 10 items removed] after GC: Pages alive 0 / 3; Item views alive 30 / 87; No parent + handler, before pop 30; Handler connected after pop 30 (no parent: 30); Handlers connected / disconnected 87 / 57; Still subscribed to AppEvents 30
✅ OK     [Handler cleanup, items cleared and refilled] after GC: Pages alive 0 / 3; Item views alive 0 / 57; No parent + handler, before pop 0; Handler connected after pop 0 (no parent: 0); Handlers connected / disconnected 57 / 57; Still subscribed to AppEvents 0
✅ OK     [PlatformBehavior cleanup, no change] after GC: Pages alive 0 / 3; Item views alive 0 / 57; No parent + handler, before pop 0; Handler connected after pop 0 (no parent: 0); Handlers connected / disconnected 57 / 57; Behaviors attached / detached 57 / 57; Still subscribed to AppEvents 0
⚠️ MISSED [PlatformBehavior cleanup, ItemsSource replaced by a shorter list] idle +5s: Pages alive 0 / 3; Item views alive 0 / 57; No parent + handler, before pop 48; Handler connected after pop 48 (no parent: 48); Handlers connected / disconnected 57 / 9; Behaviors attached / detached 57 / 57; Still subscribed to AppEvents 0
⚠️ MISSED [PlatformBehavior cleanup, first 10 items removed] idle +5s: Pages alive 0 / 3; Item views alive 0 / 87; No parent + handler, before pop 30; Handler connected after pop 30 (no parent: 30); Handlers connected / disconnected 87 / 57; Behaviors attached / detached 87 / 87; Still subscribed to AppEvents 0

run #1: mode stock MAUI, Debug build, .NET 11.0.0, Android 17
✅ OK     [Handler cleanup, no change] after GC: Pages alive 0 / 3; Item views alive 0 / 57; No parent + handler, before pop 0; Handler connected after pop 0 (no parent: 0); Handlers connected / disconnected 57 / 57; Still subscribed to AppEvents 0
❌ LEAK   [Handler cleanup, scrolled to the end and back] after GC: Pages alive 3 / 3; Item views alive 87 / 150; No parent + handler, before pop 87; Handler connected after pop 87 (no parent: 87); Handlers connected / disconnected 150 / 63; Still subscribed to AppEvents 87
❌ LEAK   [Handler cleanup, ItemsSource replaced by a shorter list] after GC: Pages alive 3 / 3; Item views alive 57 / 66; No parent + handler, before pop 57; Handler connected after pop 57 (no parent: 57); Handlers connected / disconnected 66 / 9; Still subscribed to AppEvents 57
❌ LEAK   [Handler cleanup, first 10 items removed] after GC: Pages alive 3 / 3; Item views alive 30 / 87; No parent + handler, before pop 30; Handler connected after pop 30 (no parent: 30); Handlers connected / disconnected 87 / 57; Still subscribed to AppEvents 30
❌ LEAK   [Handler cleanup, items cleared and refilled] after GC: Pages alive 3 / 3; Item views alive 42 / 99; No parent + handler, before pop 42; Handler connected after pop 42 (no parent: 42); Handlers connected / disconnected 99 / 57; Still subscribed to AppEvents 42
✅ OK     [PlatformBehavior cleanup, no change] after GC: Pages alive 0 / 3; Item views alive 0 / 57; No parent + handler, before pop 0; Handler connected after pop 0 (no parent: 0); Handlers connected / disconnected 57 / 57; Behaviors attached / detached 57 / 57; Still subscribed to AppEvents 0
⚠️ MISSED [PlatformBehavior cleanup, ItemsSource replaced by a shorter list] after GC: Pages alive 0 / 3; Item views alive 0 / 66; No parent + handler, before pop 57; Handler connected after pop 57 (no parent: 57); Handlers connected / disconnected 66 / 9; Behaviors attached / detached 66 / 66; Still subscribed to AppEvents 0
⚠️ MISSED [PlatformBehavior cleanup, first 10 items removed] after GC: Pages alive 0 / 3; Item views alive 0 / 87; No parent + handler, before pop 30; Handler connected after pop 30 (no parent: 30); Handlers connected / disconnected 87 / 57; Behaviors attached / detached 87 / 87; Still subscribed to AppEvents 0
```
