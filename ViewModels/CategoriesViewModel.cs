using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Flurl.Http;
using InventoryMobile.Models.Response;
using InventoryMobile.Repositories.Categories;

namespace InventoryMobile.ViewModels;

public sealed partial class CategoriesViewModel : BaseViewModel
{
    private readonly ICategoryRepository _categoryRepository;
    private int _page;

    public ObservableCollection<CategoryItem> Categories { get; } = [];
    public bool CanManageCategories { get; }
    public bool CanEditCategories => CanManageCategories && HasEditableCategories && IsNotBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditCategories))]
    private bool hasEditableCategories;

    [ObservableProperty]
    private string selectedFilter = "All";

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private bool hasMore;

    [ObservableProperty]
    private bool isRefreshing;

    [ObservableProperty]
    private string allFilterText = "All";

    [ObservableProperty]
    private string activeFilterText = "Active";

    [ObservableProperty]
    private string inactiveFilterText = "Inactive";

    public CategoriesViewModel(ICategoryRepository categoryRepository, bool canManageCategories)
    {
        _categoryRepository = categoryRepository;
        CanManageCategories = canManageCategories;
        Title = "Categories";
        if (!CanManageCategories)
        {
            StatusMessage = "Sign in with a real account to manage categories.";
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsBusy))
        {
            OnPropertyChanged(nameof(CanEditCategories));
        }
    }

    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await LoadAsync(1, cancellationToken);
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    [RelayCommand]
    private async Task SelectFilterAsync(string? filter, CancellationToken cancellationToken)
    {
        if (!CanManageCategories || IsBusy || filter is not ("All" or "Active" or "Inactive")
            || filter == SelectedFilter)
        {
            return;
        }

        SelectedFilter = filter;
        Categories.Clear();
        _page = 0;
        HasMore = false;
        await LoadAsync(1, cancellationToken);
    }

    [RelayCommand]
    private Task LoadMoreAsync(CancellationToken cancellationToken) =>
        HasMore ? LoadAsync(_page + 1, cancellationToken) : Task.CompletedTask;

    public Task<CategoryPageResponse> LoadActivePageAsync(int page, CancellationToken cancellationToken = default) =>
        _categoryRepository.GetPageAsync(page, true, cancellationToken);

    // Returns Saved, DuplicateName (the caller shows the alert) or null when nothing was created.
    public async Task<CategoryUpdateStatus?> CreateCategoryAsync(
        string? name, CancellationToken cancellationToken = default)
    {
        if (!CanManageCategories || IsBusy)
        {
            return null;
        }

        if (!NewCategoryViewModel.IsValidName(name))
        {
            StatusMessage = NewCategoryViewModel.InvalidNameMessage;
            return null;
        }

        IsBusy = true;
        var created = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            created = await _categoryRepository.CreateAsync(name.Trim(), cancellationToken);
            if (!created)
            {
                return CategoryUpdateStatus.DuplicateName;
            }

            if (SelectedFilter == "Inactive")
            {
                SelectedFilter = "Active";
                Categories.Clear();
                _page = 0;
                HasMore = false;
            }

            await ReadPageAsync(1, cancellationToken);
            StatusMessage = "Category created.";
            return CategoryUpdateStatus.Saved;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StatusMessage = created ? "Category created. Refresh to update the list." : string.Empty;
        }
        catch (Exception)
        {
            StatusMessage = created
                ? "Category created, but the list could not be refreshed."
                : "Unable to create the category. Please try again.";
        }
        finally
        {
            IsBusy = false;
        }

        return null;
    }

    public async Task<CategorySnapshot?> PrepareEditAsync(CategoryItem category, CancellationToken cancellationToken = default)
    {
        if (!CanManageCategories || IsBusy)
        {
            return null;
        }

        IsBusy = true;
        try
        {
            var snapshot = await _categoryRepository.GetForEditAsync(category.Id, cancellationToken);
            if (snapshot.Category.IsActive != category.IsActive)
            {
                await ReadPageAsync(1, cancellationToken);
                StatusMessage = "The category changed elsewhere. The list was refreshed.";
                return null;
            }

            return snapshot;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (FlurlHttpException exception) when (exception.StatusCode == 404)
        {
            exception.Call.Response?.Dispose();
            StatusMessage = "This category no longer exists. Refresh the list.";
            return null;
        }
        catch (Exception)
        {
            StatusMessage = "Unable to load the category. Please try again.";
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Returns the repository status, or null when nothing was attempted or the call failed.
    public async Task<CategoryUpdateStatus?> ApplyEditAsync(
        CategorySnapshot snapshot, CategoryEditResult edit, CancellationToken cancellationToken = default)
    {
        if (!CanManageCategories || IsBusy || edit.Action == CategoryEditAction.None)
        {
            return null;
        }

        IsBusy = true;
        var saved = false;
        var successMessage = string.Empty;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var category = snapshot.Category;
            CategoryUpdateStatus status;
            if (edit.Action == CategoryEditAction.Rename)
            {
                status = await _categoryRepository.RenameAsync(snapshot, edit.Name!, cancellationToken);
                successMessage = "Category renamed.";
            }
            else
            {
                status = await _categoryRepository.SetStatusAsync(snapshot, !category.IsActive, cancellationToken);
                successMessage = category.IsActive ? "Category deactivated." : "Category activated.";
            }

            if (status == CategoryUpdateStatus.DuplicateName)
            {
                return status;
            }

            saved = status == CategoryUpdateStatus.Saved;
            try
            {
                await ReadPageAsync(1, cancellationToken);
            }
            catch (Exception) when (status == CategoryUpdateStatus.Changed && !cancellationToken.IsCancellationRequested)
            {
                StatusMessage = "The category changed elsewhere. Refresh the list.";
                return status;
            }
            StatusMessage = status switch
            {
                CategoryUpdateStatus.NotFound => "This category no longer exists. The list was refreshed.",
                CategoryUpdateStatus.Changed => "The category changed elsewhere. The list was refreshed.",
                _ => successMessage
            };
            return status;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StatusMessage = saved ? "Category updated. Refresh to update the list." : string.Empty;
        }
        catch (Exception)
        {
            StatusMessage = saved
                ? "Category updated, but the list could not be refreshed."
                : "Unable to update the category. Please try again.";
        }
        finally
        {
            IsBusy = false;
        }

        return null;
    }

    private async Task LoadAsync(int page, CancellationToken cancellationToken)
    {
        if (!CanManageCategories || IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = "Loading categories…";
        try
        {
            await ReadPageAsync(page, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StatusMessage = string.Empty;
        }
        catch (Exception)
        {
            StatusMessage = "Unable to load categories. Please try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ReadPageAsync(int page, CancellationToken cancellationToken)
    {
        bool? active = SelectedFilter switch
        {
            "Active" => true,
            "Inactive" => false,
            _ => null
        };

        var result = await _categoryRepository.GetPageAsync(page, active, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (page == 1)
        {
            Categories.Clear();
        }

        var existingIds = Categories.Select(category => category.Id).ToHashSet();
        foreach (var category in result.Items)
        {
            if (existingIds.Add(category.Id))
            {
                Categories.Add(category);
            }
        }

        _page = result.Page;
        HasMore = result.HasNextPage;
        if (page == 1)
        {
            await ReadSummaryAsync(cancellationToken);
        }

        StatusMessage = string.Empty;
    }

    private async Task ReadSummaryAsync(CancellationToken cancellationToken)
    {
        try
        {
            var summary = await _categoryRepository.GetSummaryAsync(cancellationToken);
            HasEditableCategories = summary.ActiveCount > 0;
            AllFilterText = $"All · {(long)summary.ActiveCount + summary.InactiveCount}";
            ActiveFilterText = $"Active · {summary.ActiveCount}";
            InactiveFilterText = $"Inactive · {summary.InactiveCount}";
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            HasEditableCategories = Categories.Any(category => category.IsActive);
            AllFilterText = "All";
            ActiveFilterText = "Active";
            InactiveFilterText = "Inactive";
        }
    }
}
