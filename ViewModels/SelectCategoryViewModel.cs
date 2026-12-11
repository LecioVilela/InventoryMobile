using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InventoryMobile.Models.Response;

namespace InventoryMobile.ViewModels;

public sealed partial class SelectCategoryViewModel(
    Func<int, CancellationToken, Task<CategoryPageResponse>> loadPage,
    string emptyMessage = "No active categories to edit.") : ObservableObject
{
    private int _page;

    public ObservableCollection<CategoryItem> Categories { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    private bool isBusy;

    [ObservableProperty]
    private bool hasMore;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    public bool IsNotBusy => !IsBusy;

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = "Loading categories…";
        try
        {
            var result = await loadPage(_page + 1, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var existingIds = Categories.Select(category => category.Id).ToHashSet();
            foreach (var category in result.Items.Where(category => existingIds.Add(category.Id)))
            {
                Categories.Add(category);
            }

            _page = result.Page;
            HasMore = result.HasNextPage;
            StatusMessage = Categories.Count == 0 ? emptyMessage : string.Empty;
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
}
