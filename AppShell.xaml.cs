using InventoryMobile.ViewModels;
using InventoryMobile.Views;

namespace InventoryMobile;

public partial class AppShell : Shell
{
	public AppShell(SignOutViewModel signOutViewModel)
	{
		InitializeComponent();
		BindingContext = signOutViewModel;
		Routing.RegisterRoute(nameof(LoginPage), typeof(LoginPage));
		Routing.RegisterRoute(HomePage.CategoriesRoute, typeof(CategoriesPage));
		Routing.RegisterRoute(nameof(ModulePage), typeof(ModulePage));
	}

	private void OnThemeToggleClicked(object? sender, EventArgs e)
	{
		if (Application.Current is App app)
		{
			app.ToggleAppearance();
		}
	}
}
