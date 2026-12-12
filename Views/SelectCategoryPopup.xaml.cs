using CommunityToolkit.Maui.Views;
using InventoryMobile.Models.Response;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Views;

public partial class SelectCategoryPopup : Popup<CategoryItem>
{
    private readonly SelectCategoryViewModel _viewModel;
    private bool _isClosing;

    public SelectCategoryPopup(Func<int, CancellationToken, Task<CategoryPageResponse>> loadPage, string? heading = null,
        string? emptyMessage = null)
    {
        InitializeComponent();
        if (heading is not null)
        {
            PopupHeading.Text = heading;
            PopupInstructions.IsVisible = false;
        }
        _viewModel = heading is null
            ? new SelectCategoryViewModel(loadPage)
            : new SelectCategoryViewModel(loadPage, emptyMessage ?? "No categories available.");
        BindingContext = _viewModel;
        Opened += async (_, _) => await _viewModel.LoadAsync(CancellationToken.None);
    }

    private async void OnCategoryTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: CategoryItem category })
        {
            await CloseOnceAsync(category);
        }
    }

    private async void OnCancelClicked(object? sender, EventArgs e) => await CloseOnceAsync(null);

    private async Task CloseOnceAsync(CategoryItem? result)
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        try
        {
            if (result is null)
            {
                await CloseAsync();
            }
            else
            {
                await CloseAsync(result);
            }
        }
        catch (OperationCanceledException)
        {
            _isClosing = false;
        }
    }
}
