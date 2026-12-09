using CommunityToolkit.Maui.Views;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Views;

public partial class NewCategoryPopup : Popup<string>
{
    private readonly NewCategoryViewModel _viewModel = new();
    private bool _isClosing;

    public NewCategoryPopup()
    {
        InitializeComponent();
        BindingContext = _viewModel;
    }

    private async void OnCreateClicked(object? sender, EventArgs e)
    {
        if (_viewModel.Name is { } name && _viewModel.CanCreate)
        {
            await CloseOnceAsync(name);
        }
    }

    private async void OnCancelClicked(object? sender, EventArgs e) =>
        await CloseOnceAsync(string.Empty);

    private async Task CloseOnceAsync(string result)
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
