using InventoryMobile.ViewModels;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public partial class HomePage : ContentPage
{
    internal const string CategoriesRoute = "CategoriesFromHome";
    private const double MinimumWideCardWidth = 150;
    private readonly HomeViewModel _viewModel;

    private readonly OperationsRepository _operations;
    private readonly DashboardLoader _dashboard;
    private CancellationTokenSource? _dashboardLoad;

    public HomePage(HomeViewModel viewModel, ModuleRepository modules, OperationsRepository operations)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _operations = operations;
        _dashboard = new DashboardLoader(modules);
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);

        _dashboardLoad?.Cancel();
        _dashboardLoad?.Dispose();
        _dashboardLoad = new CancellationTokenSource();
        await Task.WhenAll(LoadSectionAsync(LoadIndicators), LoadSectionAsync(LoadStockAttentionAsync), LoadSectionAsync(LoadRecentMovementsAsync));
    }

    protected override void OnDisappearing()
    {
        _dashboardLoad?.Cancel();
        _dashboardLoad?.Dispose();
        _dashboardLoad = null;
        base.OnDisappearing();
    }

    private async void OnOperationsClicked(object? sender, EventArgs e)
    {
        try { await Shell.Current.GoToAsync("//Operations"); }
        catch (Exception) { await DisplayAlertAsync("Inventory", "Unable to open inventory operations.", "OK"); }
    }

    private async void OnRetryStockClicked(object? sender, EventArgs e)
    {
        await LoadSectionAsync(LoadStockAttentionAsync);
    }

    private async void OnRetryMovementsClicked(object? sender, EventArgs e)
    {
        await LoadSectionAsync(LoadRecentMovementsAsync);
    }

    private async Task LoadSectionAsync(Func<CancellationToken, Task> load)
    {
        if (_dashboardLoad is null) return;
        var token = _dashboardLoad.Token;
        try
        {
            await load(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The page disappeared while the request was running.
        }
    }

    private void OnModuleGridSizeChanged(object? sender, EventArgs e)
    {
        var wideLayout = ModuleGrid.Width >= 4 * MinimumWideCardWidth + 3 * ModuleGrid.ColumnSpacing;
        if (wideLayout == (ModuleGrid.ColumnDefinitions.Count == 4))
        {
            return;
        }

        if (wideLayout)
        {
            ModuleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            ModuleGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Grid.SetRow(StockShortcut, 0);
            Grid.SetRow(SuppliersShortcut, 0);
            Grid.SetColumn(StockShortcut, 2);
            Grid.SetColumn(SuppliersShortcut, 3);
            ModuleGrid.RowDefinitions.RemoveAt(1);
        }
        else
        {
            ModuleGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetColumn(StockShortcut, 0);
            Grid.SetColumn(SuppliersShortcut, 1);
            Grid.SetRow(StockShortcut, 1);
            Grid.SetRow(SuppliersShortcut, 1);
            ModuleGrid.ColumnDefinitions.RemoveAt(3);
            ModuleGrid.ColumnDefinitions.RemoveAt(2);
        }
    }

    private async Task LoadStockAttentionAsync(CancellationToken token)
    {
        StockAttention.IsVisible = false;
        var result = await _dashboard.LoadStockAsync(token);
        if (token.IsCancellationRequested || result.Status == DashboardStatus.Empty) return;

        AttentionHeading.IsVisible = result.Status == DashboardStatus.Ready;
        RetryStock.IsVisible = StockStatus.IsVisible = result.Status == DashboardStatus.Error;
        StockStatus.Text = "Stock alerts could not be loaded.";
        OutOfStockShortcut.IsVisible = LowStockShortcut.IsVisible = false;
        if (result.Value is { } summary)
        {
            OutOfStockShortcut.IsVisible = summary.OutOfStockCount > 0;
            OutOfStockShortcut.Text = $"Out of stock · {summary.OutOfStockCount} ›";
            LowStockShortcut.IsVisible = summary.LowStockCount > 0;
            LowStockShortcut.Text = $"Low stock · {summary.LowStockCount} ›";
        }
        StockAttention.IsVisible = true;
    }

    private async Task LoadRecentMovementsAsync(CancellationToken token)
    {
        RetryMovements.IsVisible = false;
        MovementsStatus.Text = "Loading recent movements…";
        MovementsStatus.IsVisible = true;
        BindableLayout.SetItemsSource(MovementList, null);
        var result = await _dashboard.LoadMovementsAsync(token);
        if (token.IsCancellationRequested) return;
        RetryMovements.IsVisible = result.Status == DashboardStatus.Error;
        MovementsStatus.IsVisible = result.Status != DashboardStatus.Ready;
        MovementsStatus.Text = result.Status switch
        {
            DashboardStatus.Empty => "No recent movements.",
            DashboardStatus.Error => "Recent movements could not be loaded.",
            _ => string.Empty
        };
        if (result.Value is { } movements)
        {
            BindableLayout.SetItemsSource(MovementList, movements);
        }
    }

    private async void OnOutOfStockClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ModulePage), new ShellNavigationQueryParameters
        {
            ["module"] = InventoryModule.Stock,
            ["outOfStock"] = true
        });

    private async void OnLowStockClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ModulePage), new ShellNavigationQueryParameters
        {
            ["module"] = InventoryModule.Stock,
            ["lowStock"] = true
        });

    private async void OnCategoriesClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(CategoriesRoute);

    private async void OnStockHistoryClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(MovementHistoryPage));

    private async void OnModuleClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string module } && Enum.TryParse<InventoryModule>(module, out var selection))
        {
            await Shell.Current.GoToAsync(nameof(ModulePage), new ShellNavigationQueryParameters
            {
                ["module"] = selection
            });
        }
    }
}
