using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Extensions;
using InventoryMobile.Models.Response;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Views;

public partial class CategoriesPage : ContentPage
{
    private readonly CategoriesViewModel _viewModel;
    private bool _categoryPopupOpen;

    public CategoriesPage(CategoriesViewModel viewModel)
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

    private async void OnEditCategoryClicked(object? sender, EventArgs e)
    {
        if (_categoryPopupOpen || !_viewModel.CanEditCategories)
        {
            return;
        }

        _categoryPopupOpen = true;
        try
        {
            var selection = await this.ShowPopupAsync<CategoryItem>(
                new SelectCategoryPopup((page, token) => _viewModel.LoadActivePageAsync(page, token)),
                PopupOptions.Empty);
            if (selection.Result is { } category)
            {
                await EditCategoryAsync(category);
            }
        }
        catch (OperationCanceledException)
        {
            // A cancelled popup has nothing to edit.
        }
        finally
        {
            _categoryPopupOpen = false;
        }
    }

    private async Task EditCategoryAsync(CategoryItem category)
    {
        var snapshot = await _viewModel.PrepareEditAsync(category);
        if (snapshot is null)
        {
            return;
        }

        string? draftName = null;
        while (true)
        {
            var result = await this.ShowPopupAsync<CategoryEditResult>(
                new EditCategoryPopup(snapshot.Category, draftName), PopupOptions.Empty);
            if (result.Result is not { } edit)
            {
                return;
            }

            var status = await _viewModel.ApplyEditAsync(snapshot, edit);
            if (status == CategoryUpdateStatus.Changed && edit.Action == CategoryEditAction.Rename)
            {
                draftName = edit.Name;
                var latest = await _viewModel.PrepareEditAsync(snapshot.Category);
                if (latest is null)
                {
                    await DisplayAlertAsync("Category changed",
                        $"Unable to reopen this category. Your draft was “{draftName}”.", "OK");
                    return;
                }

                if (!await DisplayAlertAsync("Category changed",
                    $"Current name: {latest.Category.Name}\nYour draft: {draftName}\nReview your draft before saving?",
                    "Review draft", "Discard"))
                {
                    return;
                }
                snapshot = latest;
                continue;
            }
            if (status != CategoryUpdateStatus.DuplicateName) return;

            draftName = edit.Name;
            await ShowDuplicateNameAlertAsync(draftName);
        }
    }

    private async void OnActivateClicked(object? sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: CategoryItem { IsActive: false } category }
            && !_categoryPopupOpen)
        {
            var snapshot = await _viewModel.PrepareEditAsync(category);
            if (snapshot is not null)
            {
                await _viewModel.ApplyEditAsync(snapshot, new CategoryEditResult(CategoryEditAction.ToggleStatus));
            }
        }
    }

    private Task ShowDuplicateNameAlertAsync(string? name) =>
        DisplayAlertAsync("Name already in use", $"A category named \"{name}\" already exists. Choose a different name.", "OK");

    private async void OnNewCategoryClicked(object? sender, EventArgs e)
    {
        if (_categoryPopupOpen || !_viewModel.CanManageCategories || _viewModel.IsBusy)
        {
            return;
        }

        _categoryPopupOpen = true;
        try
        {
            string? draftName = null;
            while (true)
            {
                var result = await this.ShowPopupAsync<string>(new NewCategoryPopup(draftName), PopupOptions.Empty);
                if (result.Result is not { Length: > 0 } name)
                {
                    break;
                }

                if (await _viewModel.CreateCategoryAsync(name) != CategoryUpdateStatus.DuplicateName)
                {
                    break;
                }

                draftName = name;
                await ShowDuplicateNameAlertAsync(name.Trim());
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
