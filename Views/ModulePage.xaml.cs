using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Extensions;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed partial class ModulePage : ContentPage, IQueryAttributable
{
    private readonly ModuleRepository _repository;
    private readonly ICategoryRepository _categories;
    private ModuleListState _state;
    private InventoryModule _module;
    private bool _working;
    private bool _openingEditor;

    public ModulePage(ModuleRepository repository, ICategoryRepository categories)
    {
        InitializeComponent();
        _repository = repository;
        _categories = categories;
        _state = new ModuleListState(repository, _module, false, false);
        Items.ItemsSource = _state.Items;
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
        HistoryButton.IsVisible = _module == InventoryModule.Stock;
        OutOfStockFilter.IsVisible = _module == InventoryModule.Stock;
        LowStockFilter.IsVisible = _module == InventoryModule.Stock;
        ProductSearch.IsVisible = _module == InventoryModule.Products;
        var outOfStock = _module == InventoryModule.Stock && query.TryGetValue("outOfStock", out var filter) && filter is true;
        var lowStock = _module == InventoryModule.Stock && query.TryGetValue("lowStock", out var lowFilter) && lowFilter is true;
        _state = new ModuleListState(_repository, _module, outOfStock, lowStock);
        Items.ItemsSource = _state.Items;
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
    private async void OnSearchPressed(object? sender, EventArgs e)
    {
        if (_working)
        {
            return;
        }

        _state.Search = ProductSearch.Text;
        LoadMoreButton.IsVisible = false;
        await RunAsync(() => LoadAsync(1));
    }

    private async void OnLoadMoreClicked(object? sender, EventArgs e) =>
        await RunAsync(() => _state.HasMore ? LoadAsync(_state.Page + 1) : Task.CompletedTask);

    private async void OnFilterClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string filter } || _working)
        {
            return;
        }

        _state.SelectFilter(filter);
        LoadMoreButton.IsVisible = false;
        await RunAsync(() => LoadAsync(1));
    }

    private async Task LoadAsync(int page)
    {
        await _state.LoadAsync(page, CancellationToken.None);
        if (page == 1)
        {
            RenderSummary();
        }

        LoadMoreButton.IsVisible = _state.HasMore;
        SetMessage(_state.SummaryFailed ? "Filter counts could not be loaded." : string.Empty);
    }

    private void RenderSummary()
    {
        var summary = _state.Summary;
        SetFilter(AllFilter, "All", summary is null ? null : (long)summary.ActiveCount + summary.InactiveCount,
            _state.Active is null && !_state.OutOfStock && !_state.LowStock);
        SetFilter(ActiveFilter, _module == InventoryModule.Suppliers ? "Active" : "Available", summary?.ActiveCount, _state.Active is true);
        SetFilter(InactiveFilter, _module == InventoryModule.Suppliers ? "Inactive" : "Unavailable", summary?.InactiveCount, _state.Active is false);
        if (OutOfStockFilter.IsVisible)
        {
            SetFilter(OutOfStockFilter, "Out of stock", summary?.OutOfStockCount, _state.OutOfStock);
            SetFilter(LowStockFilter, "Low stock", summary?.LowStockCount, _state.LowStock);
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

    private async void OnHistoryClicked(object? sender, EventArgs e)
    {
        var parameters = new ShellNavigationQueryParameters();
        if (sender is Button { BindingContext: ModuleItem product })
        {
            parameters["product"] = product;
        }
        await RunAsync(() => Shell.Current.GoToAsync(nameof(MovementHistoryPage), parameters));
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
        string[] choices = item.Quantity > 0 ? ["Add", "Remove"] : ["Add"];
        var operation = await DisplayActionSheetAsync("Update stock", "Cancel", null, choices);
        if (operation is null || !choices.Contains(operation))
        {
            return;
        }

        var removing = operation == "Remove";
        if (removing && item.IsBlocked)
        {
            await DisplayAlertAsync("Removal unavailable", item.RemovalHelp, "OK");
            return;
        }

        var prompt = removing
            ? $"Enter units to remove (available: {item.Quantity}). Enter 0 to remove all."
            : "Enter the number of units to add.";
        var text = await DisplayPromptAsync(operation, prompt, "Save", "Cancel",
            keyboard: Keyboard.Numeric, maxLength: 10);
        if (text is null)
        {
            return;
        }
        var outcome = await new StockMovementService(_repository).RecordAsync(item, operation, text,
            () => DisplayAlertAsync("Empty stock?", $"Remove all {item.Quantity} units of {item.Name}?", "Remove all", "Cancel"),
            () => DisplayAlertAsync("Movement not confirmed",
                "Retry this same movement, or refresh the stock before starting another one.", "Retry", "Cancel"),
            CancellationToken.None);
        if (outcome == MovementOutcome.Cancelled) return;
        if (outcome is not (MovementOutcome.Saved or MovementOutcome.Emptied or MovementOutcome.LowStock))
        {
            SetMessage(outcome switch
            {
                MovementOutcome.InvalidAmount => removing ? "Enter a whole number from 0 to the available quantity."
                    : "Enter a positive whole quantity.",
                MovementOutcome.Changed => "Stock changed. Refresh before recording another movement.",
                MovementOutcome.Rejected => "Movement rejected. Check the quantity and product and category status.",
                MovementOutcome.Unauthorized => "Check your session and account permissions.",
                _ => "Movement not confirmed. Refresh to check the current quantity."
            });
            return;
        }

        try
        {
            await LoadAsync(1);
            SetMessage(outcome switch
            {
                MovementOutcome.Emptied => $"{item.Name} · Out of stock",
                MovementOutcome.LowStock => $"{item.Name} · Low stock · Min {item.MinimumQuantity}",
                _ => "Movement recorded."
            }, outcome);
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

    private void SetMessage(string text, MovementOutcome? outcome = null)
    {
        var low = outcome == MovementOutcome.LowStock;
        if (low || outcome == MovementOutcome.Emptied)
        {
            Message.SetAppThemeColor(BackgroundColorProperty,
                Color.FromArgb(low ? "#FFF2BF" : "#FFF0F0"), Color.FromArgb(low ? "#44360C" : "#3D2529"));
            Message.SetAppThemeColor(Label.TextColorProperty,
                Color.FromArgb(low ? "#704900" : "#88232C"), Color.FromArgb(low ? "#FFE38B" : "#FFD0D4"));
            Message.Padding = new Thickness(12, 8);
        }
        else
        {
            Message.ClearValue(BackgroundColorProperty);
            Message.ClearValue(Label.TextColorProperty);
            Message.Padding = 0;
        }
        Message.Text = text;
        Message.IsVisible = text.Length > 0;
    }
}
