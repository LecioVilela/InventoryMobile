using InventoryMobile.ViewModels;

namespace InventoryMobile.Views;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _viewModel;

    public HomePage(HomeViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);
    }

    private async void OnCategoriesClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//CategoriesPage");
}
