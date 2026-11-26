# CollectionView: recycled / unbound cell views are never disconnected

.NET MAUI 11.0.10, .NET SDK 11.0.100 (CoreCLR), Microsoft.iOS 27.2, iOS 27.2 simulator (iPhone 17), Pixel 9a
(Android 17). Default handlers: `Items2.CollectionViewHandler2` on iOS, `Items.CollectionViewHandler` on Android.
Stock `NavigationPage`.

When a CollectionView cell is unbound (iOS) or recycled (Android), MAUI removes the cell's view from the
CollectionView's logical children but keeps the view's handler connected, so that the cell can be reused. When the
page is popped, MAUI disconnects the handlers of the page's logical tree only. These cell views are no longer in it,
so their handlers are never disconnected.

Any cleanup tied to a handler disconnect therefore never runs for these views. That is the cleanup MAUI recommends
for platform resources and event subscriptions, and the one many controls and libraries rely on. If such a view holds
a subscription to a long-lived object, it leaks:
- **iOS:** the item views leak.
- **Android:** the item views leak, and so do the page and everything it references.

The legacy iOS handler (`Items.CollectionViewHandler`) disconnects these views and doesn't have the problem.

## Mechanism

| | Removes the view from the logical tree, keeps its handler | Teardown |
|---|---|---|
| iOS Items2 | `TemplatedCell2.Unbind()`, called from `ItemsViewController2.CellDisplayingEndedFromDelegate` when a cell ends display and its item no longer matches the items source | `ItemsViewHandler2.DisconnectHandler` doesn't disconnect the cell views |
| Android Items | `TemplatedItemViewHolder.Recycle()`, called from `ItemsViewAdapter.OnViewRecycled`, whenever a view holder goes to the recycled pool | `ItemsViewHandler.DisconnectHandler` doesn't disconnect the cell views |
| iOS Items (legacy) | `TemplatedCell.Bind` calls `DisconnectHandlers()` on the view it replaces | `ItemsViewController.UnbindRealizedTemplatedCells` calls `DisconnectHandlers()` on every realized cell view |

Page teardown (`Page` / `NavigationPage` → `ViewExtensions.DisconnectHandlers(page)`) builds its list of views from
`IVisualTreeElement.GetVisualChildren()`, which returns the logical children. An unbound or recycled cell view isn't
among them.

So on iOS Items2, cells are left out when the items change (replaced, removed, reset) while cells are displayed. On
Android, any cell scrolled off screen is left out too.

## The repro

Each scenario pushes a page with a CollectionView of 40 strings, optionally changes its items, then pops it, 3 times.
It then forces full GCs and checks again after a few seconds. The item template doesn't reference the page. Its root
view (`Pages/ItemView.cs`) subscribes to a static event (`Pages/AppEvents.cs`), which stands for any app-lifetime
service, and releases the subscription in one of two ways:
- **Handler cleanup:** it subscribes when it gets a handler and unsubscribes in `OnHandlerChanged` when `Handler`
  becomes null.
- **PlatformBehavior cleanup:** a `PlatformBehavior` subscribes in `OnAttachedTo` and unsubscribes in `OnDetachedFrom`.

For each scenario, the app reports:
- item views alive after GC;
- item views with no parent but a connected handler, just before the pop;
- item views whose handler is still connected after the pop;
- handlers connected vs disconnected, and behaviors attached vs detached;
- remaining subscriptions;
- pages alive.

## Results

❌ item views leak (on Android, the pages too) · ⚠️ everything collected, but handlers were never disconnected ·
✅ every handler disconnected, everything collected. The counts are item views alive / created, over 3 cycles.

| # | Scenario | iOS stock (Items2) | iOS legacy Items | iOS + fix | Android stock | Android + fix |
|---|---|:-:|:-:|:-:|:-:|:-:|
| 0 | Handler cleanup, no change | ✅ | ✅ | ✅ | ✅ | ✅ |
| 1 | Handler cleanup, scrolled to the end and back | ✅ | ✅ | ✅ | ❌ 87 / 150, pages 3 / 3 | ✅ |
| 2 | Handler cleanup, ItemsSource replaced by a shorter list | ❌ 48 / 57 | ✅ | ✅ | ❌ 57 / 66, pages 3 / 3 | ✅ |
| 3 | Handler cleanup, first 10 items removed | ❌ 30 / 87 | ✅ | ✅ | ❌ 30 / 87, pages 3 / 3 | ✅ |
| 4 | Handler cleanup, items cleared and refilled | ✅ | ✅ | ✅ | ❌ 42 / 99, pages 3 / 3 | ✅ |
| 5 | PlatformBehavior cleanup, no change | ✅ | ✅ | ✅ | ✅ | ✅ |
| 6 | PlatformBehavior cleanup, ItemsSource replaced by a shorter list | ⚠️ ¹ | ✅ | ✅ | ⚠️ | ✅ |
| 7 | PlatformBehavior cleanup, first 10 items removed | ⚠️ ¹ | ✅ | ✅ | ⚠️ | ✅ |

All in Debug. iOS stock in Release (scenarios 0, 2, 3, 6) gives the same results. The leaked views stay alive
however long the app runs: they are still subscribed.

¹ The behaviors detach (on `Unloaded`), so the views are collected. On iOS they are only collected a few seconds after
the pop: they were still alive at the first check, right after the GCs.

What the counters show for scenario 2 on iOS stock: of 57 item views, 48 have no parent but a connected handler
before the pop. The same 48 still have their handler after the pop. Handlers connected / disconnected: 57 / 9.

## Workaround

[`DisconnectingCollectionViewHandler.cs`](DisconnectingCollectionViewHandler.cs) extends the default handler on both
platforms:
- in `ConnectHandler`, it records every view added to the CollectionView (`ChildAdded`) in a `ConditionalWeakTable`,
  so it never keeps a view alive;
- in `DisconnectHandler`, after `base` (no cell can be bound again then), it calls `DisconnectHandlers()` on the
  recorded views that are orphaned or still children of this CollectionView. A view moved to another parent since,
  such as a reused Header or EmptyView instance, is left alone.

```csharp
builder.ConfigureMauiHandlers(h => h.AddHandler<CollectionView, DisconnectingCollectionViewHandler>());
```

It fixes every scenario on both platforms.

Limits:
- **Timing:** it only acts when the CollectionView itself is torn down. A cell view that is unbound or recycled
  stays connected while the page is alive, because its cell can still be reused.
- **Android recycled pool:** a view holder that RecyclerView drops from its recycled pool while the page is alive is
  not disconnected until then. On a long-lived page, such as a root tab, these views accumulate.
- **Other controls:** it doesn't cover `CarouselView`, which uses the same cells.
- **Mac Catalyst:** it compiles for Mac Catalyst (Items2) but wasn't tested there.

## Suggested fix in MAUI

When the ItemsView handler disconnects, disconnect the handlers of all the item views it created, not only the ones
still in the logical tree:
- iOS Items2: like the legacy `ItemsViewController.UnbindRealizedTemplatedCells`;
- Android: including the views of the view holders in the recycled pool.

## Running

```sh
./run-ios.sh [stock|items1|fix] [simulator udid]   # default: first booted simulator
./run-android.sh [stock|fix] [adb serial]          # default: first adb device
# options (env): SCENARIOS=2,3 (indices, Harness/Scenarios.cs)  IDLE=10,30  CONFIG=Debug|Release  LOG=path  SKIP_BUILD=1
```

The scripts build and install the app, run the selected scenarios automatically, and print the `[REPRO]` lines. On
Android, the options are passed as `debug.cvcells.*` system properties, and the assemblies are embedded in the APK.
Run manually, the app shows one button per scenario and a "GC + re-check" button.

| Path | Content |
|---|---|
| `Pages/ItemsPage.cs` | The page: CollectionView and the item changes |
| `Pages/ItemView.cs` | Item template root, handler cleanup |
| `Pages/SubscribingBehavior.cs` | PlatformBehavior cleanup |
| `Pages/AppEvents.cs` | The long-lived event |
| `Harness/` | Scenarios, counters (`CellTracker`), result cards |
| `MainPage.cs` | Push / change / pop / GC loop, auto-run, logging |
| `DisconnectingCollectionViewHandler.cs` | The workaround (`fix` mode) |

## Not tested

Physical iOS device, Mono runtime, Shell navigation, other MAUI versions, Android Release build, Windows / Mac
Catalyst.
