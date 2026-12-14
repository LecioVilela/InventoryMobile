using InventoryMobile.ViewModels;

namespace InventoryMobile.Views;

public partial class SignupPage : ContentPage
{
    public SignupPage(SignupViewModel model)
    {
        InitializeComponent();
        BindingContext = model;
    }

    protected override void OnDisappearing()
    {
        if (BindingContext is SignupViewModel model)
        {
            model.RegisterCommand.Cancel();
            model.Password = model.Confirmation = string.Empty;
        }
        base.OnDisappearing();
    }

    private async void OnBackClicked(object? sender, EventArgs e) => await Navigation.PopModalAsync();
}
