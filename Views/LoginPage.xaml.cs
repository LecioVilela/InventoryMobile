using InventoryMobile.Repositories.Signup;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Views;

public partial class LoginPage : ContentPage
{
    private readonly ISignupRepository _signup;

    public LoginPage(LoginViewModel viewModel, ISignupRepository signup)
    {
        InitializeComponent();
        BindingContext = viewModel;
        _signup = signup;
#if INVENTORY_LOGIN_MOCK
        CreateAccount.IsVisible = false;
#endif
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Handler?.MauiContext?.Services.GetService<InventoryMobile.Services.AuthenticatedApiClient>()?.SelectWorkspace(null);
    }

    private async void OnRecovery(object? sender, EventArgs args) => await Navigation.PushModalAsync(new PasswordPage());

    private async void OnCreateAccountClicked(object? sender, EventArgs e)
    {
        if (BindingContext is not LoginViewModel model || model.LoginCommand.IsRunning || !CreateAccount.IsEnabled)
            return;
        CreateAccount.IsEnabled = false;
        try
        {
            model.Password = string.Empty;
            await Navigation.PushModalAsync(new SignupPage(new SignupViewModel(_signup) { Email = model.Email ?? string.Empty }));
        }
        finally
        {
            CreateAccount.IsEnabled = true;
        }
    }
}
