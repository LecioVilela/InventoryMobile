using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Extensions;
using InventoryMobile.Models.Response;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Views;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _viewModel;
    private bool _categoryPopupOpen;

    public HomePage(HomeViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (!_categoryPopupOpen)
        {
            _viewModel.RefreshCommand.Execute(null);
        }
    }

    private async void OnCategoryTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not BindableObject { BindingContext: CategoryItem category }
            || _categoryPopupOpen || !_viewModel.CanManageCategories || _viewModel.IsBusy)
        {
            return;
        }

        _categoryPopupOpen = true;
        try
        {
            var result = await this.ShowPopupAsync<CategoryEditResult>(new EditCategoryPopup(category), PopupOptions.Empty);
            if (result.Result is { } edit)
            {
                await _viewModel.ApplyEditAsync(category, edit);
            }
        }
        catch (OperationCanceledException)
        {
            // A cancelled popup has no edit to apply.
        }
        finally
        {
            _categoryPopupOpen = false;
        }
    }

    private async void OnNewCategoryClicked(object? sender, EventArgs e)
    {
        if (_categoryPopupOpen || !_viewModel.CanManageCategories || _viewModel.IsBusy)
        {
            return;
        }

        _categoryPopupOpen = true;
        try
        {
            var result = await this.ShowPopupAsync<string>(new NewCategoryPopup(), PopupOptions.Empty);
            if (result.Result is { Length: > 0 } name)
            {
                await _viewModel.CreateCategoryCommand.ExecuteAsync(name);
            }
        }
        catch (OperationCanceledException)
        {
            // A cancelled popup has no category to create.
        }
        finally
        {
            _categoryPopupOpen = false;
        }
    }
}
