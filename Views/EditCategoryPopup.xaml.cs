using CommunityToolkit.Maui.Views;
using InventoryMobile.Models.Response;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Views;

public partial class EditCategoryPopup : Popup<CategoryEditResult>
{
    private readonly EditCategoryViewModel _viewModel;
    private bool _isClosing;

    public EditCategoryPopup(CategoryItem category, string? draftName = null)
    {
        InitializeComponent();
        _viewModel = new EditCategoryViewModel(category, draftName);
        BindingContext = _viewModel;
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_viewModel.CanSave)
        {
            await CloseOnceAsync(new CategoryEditResult(CategoryEditAction.Rename, _viewModel.Name!.Trim()));
        }
    }

    private async void OnToggleStatusClicked(object? sender, EventArgs e) =>
        await CloseOnceAsync(new CategoryEditResult(CategoryEditAction.ToggleStatus));

    private async void OnCancelClicked(object? sender, EventArgs e) =>
        await CloseOnceAsync(new CategoryEditResult(CategoryEditAction.None));

    private async Task CloseOnceAsync(CategoryEditResult result)
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        try
        {
            await CloseAsync(result);
        }
        catch (OperationCanceledException)
        {
            _isClosing = false;
        }
    }
}
