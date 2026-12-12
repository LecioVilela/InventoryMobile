using InventoryMobile.ViewModels;
using InventoryMobile.Views;
using InventoryMobile.Repositories.Modules;
using Microsoft.Extensions.DependencyInjection;

namespace InventoryMobile;

public partial class AppShell : Shell
{
	public AppShell(SignOutViewModel signOutViewModel, IServiceProvider services)
	{
		InitializeComponent();
		BindingContext = signOutViewModel;
		ProductsContent.ContentTemplate = ModuleTemplate(InventoryModule.Products);
		StockContent.ContentTemplate = ModuleTemplate(InventoryModule.Stock);
		SuppliersContent.ContentTemplate = ModuleTemplate(InventoryModule.Suppliers);

		DataTemplate ModuleTemplate(InventoryModule module) => new(() =>
		{
			var page = services.GetRequiredService<ModulePage>();
			page.ApplyQueryAttributes(new Dictionary<string, object> { ["module"] = module });
			return page;
		});

		Routing.RegisterRoute(nameof(LoginPage), typeof(LoginPage));
		Routing.RegisterRoute(HomePage.CategoriesRoute, typeof(CategoriesPage));
		Routing.RegisterRoute(nameof(ModulePage), typeof(ModulePage));
		Routing.RegisterRoute(nameof(MovementHistoryPage), typeof(MovementHistoryPage));
	}

#if IOS
	protected override void OnNavigated(ShellNavigatedEventArgs args)
	{
		base.OnNavigated(args);
		// Leave the native back gesture to pages pushed onto the navigation stack.
		if (CurrentPage is not ContentPage { Content: View content } page || page is LoginPage
			|| Navigation.NavigationStack.Count > 1 || content.GestureRecognizers.OfType<SwipeGestureRecognizer>()
				.Any(gesture => gesture.Direction == SwipeDirection.Right))
		{
			return;
		}

		var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Right, Threshold = 60 };
		swipe.Swiped += (_, _) =>
		{
			if (CurrentPage == page && Navigation.ModalStack.Count == 0)
				FlyoutIsPresented = true;
		};
		content.GestureRecognizers.Add(swipe);
	}
#endif

	private void OnThemeToggleClicked(object? sender, EventArgs e)
	{
		if (Application.Current is App app)
		{
			app.ToggleAppearance();
		}
	}
}
