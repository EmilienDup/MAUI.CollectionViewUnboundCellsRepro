namespace CollectionViewUnboundCellsRepro;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<App>();
		builder.ConfigureMauiHandlers(h =>
		{
			if (ReproOptions.Mode == ReproMode.Fix)
				h.AddHandler<CollectionView, DisconnectingCollectionViewHandler>();
#if IOS
#pragma warning disable CS0618 // obsolete on iOS: used to compare with Items2
			else if (ReproOptions.Mode == ReproMode.Items1)
				h.AddHandler<CollectionView, Microsoft.Maui.Controls.Handlers.Items.CollectionViewHandler>();
#pragma warning restore CS0618
#endif
		});
		return builder.Build();
	}
}
