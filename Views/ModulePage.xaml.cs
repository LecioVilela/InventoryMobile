using System.Collections.ObjectModel;
using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Extensions;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed partial class ModulePage : ContentPage, IQueryAttributable
{
    private readonly ModuleRepository _repository;
    private readonly ICategoryRepository _categories;
    private readonly ObservableCollection<ModuleItem> _items = [];
    private InventoryModule _module;
    private bool? _active;
    private bool _outOfStock;
    private int _page;
    private bool _hasMore;
    private bool _working;
    private bool _openingEditor;

    public ModulePage(ModuleRepository repository, ICategoryRepository categories)
    {
        InitializeComponent();
        _repository = repository;
        _categories = categories;
        Items.ItemsSource = _items;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue("module", out var value) || value is not InventoryModule module)
        {
            return;
        }

        _module = module;
        Title = PageHeading.Text = _module.ToString();
        NewButton.IsVisible = _module != InventoryModule.Stock;
        OutOfStockFilter.IsVisible = _module == InventoryModule.Stock;
        _outOfStock = _module == InventoryModule.Stock && query.TryGetValue("outOfStock", out var filter) && filter is true;
        var newRecordLabel = _module == InventoryModule.Products ? "New product" : "New supplier";
        SemanticProperties.SetDescription(NewButton, newRecordLabel);
        ToolTipProperties.SetText(NewButton, newRecordLabel);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RunAsync(() => LoadAsync(1));
    }

    private async void OnRefreshing(object? sender, EventArgs e)
    {
        await RunAsync(() => LoadAsync(1));
        Refresh.IsRefreshing = false;
    }

    private async void OnReloadClicked(object? sender, EventArgs e) => await RunAsync(() => LoadAsync(1));
    private async void OnLoadMoreClicked(object? sender, EventArgs e) =>
        await RunAsync(() => _hasMore ? LoadAsync(_page + 1) : Task.CompletedTask);

    private async void OnFilterClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string filter } || _working)
        {
            return;
        }

        _outOfStock = filter == "OutOfStock";
        _active = filter switch { "Active" => true, "Inactive" => false, _ => null };
        _items.Clear();
        _hasMore = false;
        LoadMoreButton.IsVisible = false;
        await RunAsync(() => LoadAsync(1));
    }

    private async Task LoadAsync(int page)
    {
        var result = await _repository.ListAsync(_module, page, _active, CancellationToken.None, _outOfStock);
        if (page == 1)
        {
            _items.Clear();
            await LoadSummaryAsync();
        }

        var ids = _items.Select(item => item.Id).ToHashSet();
        foreach (var item in result.Items)
        {
            if (ids.Add(item.Id))
            {
                _items.Add(item with { Module = _module });
            }
        }

        _page = result.Page;
        _hasMore = result.HasNextPage;
        LoadMoreButton.IsVisible = _hasMore;
        SetMessage(string.Empty);
    }

    private async Task LoadSummaryAsync()
    {
        ModuleSummaryResponse? summary;
        try
        {
            summary = await _repository.GetSummaryAsync(_module, CancellationToken.None);
        }
        catch (Exception)
        {
            summary = null;
        }

        SetFilter(AllFilter, "All", summary is null ? null : (long)summary.ActiveCount + summary.InactiveCount, _active is null && !_outOfStock);
        SetFilter(ActiveFilter, "Active", summary?.ActiveCount, _active is true);
        SetFilter(InactiveFilter, "Inactive", summary?.InactiveCount, _active is false);
        if (OutOfStockFilter.IsVisible)
        {
            SetFilter(OutOfStockFilter, "Out of stock", summary?.OutOfStockCount, _outOfStock);
        }
    }

    private void SetFilter(Button button, string title, long? count, bool selected)
    {
        button.Text = count is null ? title : $"{title} · {count}";
        button.BackgroundColor = selected ? (Color)Application.Current!.Resources["Primary"] : Colors.Transparent;
        button.SetAppThemeColor(Button.TextColorProperty, selected ? Colors.White : Colors.Black, Colors.White);
    }

    private async void OnNewClicked(object? sender, EventArgs e) => await OpenEditorAsync(null);

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (sender is ImageButton { BindingContext: ModuleItem item })
        {
            await OpenEditorAsync(item);
        }
    }

    private async Task OpenEditorAsync(ModuleItem? item)
    {
        if (_working || _openingEditor)
        {
            return;
        }

        _openingEditor = true;
        try
        {
            await Navigation.PushAsync(new CatalogEditorPage(_module, item, _repository, _categories));
        }
        finally
        {
            _openingEditor = false;
        }
    }

    private async void OnStockMovementClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: ModuleItem item })
        {
            await RunAsync(() => RecordMovementAsync(item));
        }
    }

    private async Task RecordMovementAsync(ModuleItem item)
    {
        string[] choices = !item.IsBlocked && item.Quantity > 0 ? ["Add", "Remove"] : ["Add"];
        var operation = await DisplayActionSheetAsync("Update stock", "Cancel", null, choices);
        if (operation is null || !choices.Contains(operation))
        {
            return;
        }

        var removing = operation == "Remove";
        var prompt = removing
            ? $"Enter units to remove (available: {item.Quantity}). Enter 0 to remove all."
            : "Enter the number of units to add.";
        var text = await DisplayPromptAsync(operation, prompt, "Save", "Cancel",
            keyboard: Keyboard.Numeric, maxLength: 10);
        if (text is null)
        {
            return;
        }
        if (!int.TryParse(text, out var input) || input < 0 || (!removing && input == 0))
        {
            SetMessage(removing ? "Enter a whole number from 0 to the available quantity."
                : "Enter a positive whole quantity.");
            return;
        }

        var amount = input;
        if (removing)
        {
            if (item.ResolveRemovalAmount(input) is not int removalAmount)
            {
                SetMessage("Check the available quantity before removing stock.");
                return;
            }

            if (input == 0 && !await DisplayAlertAsync("Empty stock?",
                    $"Remove all {removalAmount} units of {item.Name}?", "Remove all", "Cancel"))
            {
                return;
            }

            amount = removalAmount;
        }

        var operationId = Guid.NewGuid();
        while (true)
        {
            try
            {
                await _repository.MoveStockAsync(item, operationId, operation, amount, CancellationToken.None);
                break;
            }
            catch (ModuleWriteException exception) when (exception.StatusCode is 400 or 401 or 403 or 405 or 409)
            {
                SetMessage(exception.StatusCode == 409
                    ? "Movement rejected. Check available units and the product and category status, then refresh."
                    : "Movement rejected. Check the quantity and your account.");
                return;
            }
            catch (ModuleWriteException exception) when (exception.StatusCode is 404 or 412)
            {
                SetMessage("Stock changed. Refresh before recording another movement.");
                return;
            }
            catch (Exception)
            {
                if (!await DisplayAlertAsync("Movement not confirmed",
                    "Retry this same movement, or refresh the stock before starting another one.", "Retry", "Cancel"))
                {
                    SetMessage("Movement not confirmed. Refresh to check the current quantity.");
                    return;
                }
            }
        }

        try
        {
            await LoadAsync(1);
            SetMessage(removing && amount == item.Quantity
                ? "Stock is now zero. See Out of stock."
                : "Movement recorded.");
        }
        catch (Exception)
        {
            SetMessage("Movement recorded. Refresh to see the current quantity.");
        }
    }

    private async void OnStatusClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: ModuleItem item })
        {
            await RunAsync(async () =>
            {
                if (await DisplayAlertAsync(item.StatusAction, $"{item.StatusAction} {item.Name}?", item.StatusAction, "Cancel"))
                {
                    await _repository.SetStatusAsync(_module, item, CancellationToken.None);
                    await LoadAsync(1);
                }
            });
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_working)
        {
            return;
        }

        _working = true;
        NewButton.IsEnabled = Filters.IsEnabled = ReloadButton.IsEnabled = LoadMoreButton.IsEnabled = false;
        try
        {
            await action();
        }
        catch (ModuleWriteException exception) when (exception.StatusCode is 404 or 412)
        {
            SetMessage("The record changed. Refresh and try again.");
        }
        catch (Exception)
        {
            SetMessage("Unable to complete the request. Please try again.");
        }
        finally
        {
            _working = false;
            NewButton.IsEnabled = Filters.IsEnabled = ReloadButton.IsEnabled = LoadMoreButton.IsEnabled = true;
        }
    }

    private void SetMessage(string text)
    {
        Message.Text = text;
        Message.IsVisible = text.Length > 0;
    }
}
