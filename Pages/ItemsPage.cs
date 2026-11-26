using System.Collections.ObjectModel;
using CollectionViewUnboundCellsRepro.Harness;

namespace CollectionViewUnboundCellsRepro.Pages;

/// <summary>What happens to the items while the page is shown, before it is popped.</summary>
public enum ItemsChange
{
	None,
	ScrollToEndAndBack,
	ReplaceWithShorterList,
	RemoveFirstItems,
	ClearAndRefill,
}

/// <summary>A page with a CollectionView of 40 items. The item template doesn't reference the page.</summary>
public sealed class ItemsPage : ContentPage
{
	const int ItemCount = 40;

	readonly ObservableCollection<string> _items = new(CreateItems("Item"));
	readonly TaskCompletionSource _loaded = new();

	public ItemsPage(Cleanup cleanup, CellTracker tracker)
	{
		Title = "Items";
		CollectionView = new CollectionView
		{
			ItemsSource = _items,
			ItemTemplate = new DataTemplate(() => new ItemView(cleanup, tracker)),
		};
		Content = CollectionView;
		Loaded += (_, _) => _loaded.TrySetResult();
	}

	public CollectionView CollectionView { get; }

	public Task WhenLoaded => _loaded.Task;

	public async Task ApplyAsync(ItemsChange change)
	{
		switch (change)
		{
			case ItemsChange.ScrollToEndAndBack:
				CollectionView.ScrollTo(ItemCount - 1, position: ScrollToPosition.End, animate: false);
				await Task.Delay(500);
				CollectionView.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
				break;
			case ItemsChange.ReplaceWithShorterList:
				CollectionView.ItemsSource = new List<string> { "New 0", "New 1", "New 2" };
				break;
			case ItemsChange.RemoveFirstItems:
				for (var i = 0; i < 10; i++) _items.RemoveAt(0);
				break;
			case ItemsChange.ClearAndRefill:
				_items.Clear();
				await Task.Delay(300);
				foreach (var item in CreateItems("New")) _items.Add(item);
				break;
		}
		await Task.Delay(500);
	}

	static IEnumerable<string> CreateItems(string prefix) => Enumerable.Range(0, ItemCount).Select(i => $"{prefix} {i}");
}
