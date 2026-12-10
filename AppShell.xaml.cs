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
		
	}
}
