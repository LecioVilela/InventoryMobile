using InventoryMobile.ViewModels;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public partial class HomePage : ContentPage
{
    internal const string CategoriesRoute = "CategoriesFromHome";
    private readonly HomeViewModel _viewModel;

    private readonly ModuleRepository _modules;
    private CancellationTokenSource? _dashboardLoad;

    public HomePage(HomeViewModel viewModel, ModuleRepository modules)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _modules = modules;
        BindingContext = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);

        _dashboardLoad?.Cancel();
        var load = new CancellationTokenSource();
        _dashboardLoad = load;
        StockAttention.IsVisible = false;
        RecentMovements.IsVisible = false;
        try
        {
            await Task.WhenAll(LoadStockAttentionAsync(load.Token), LoadRecentMovementsAsync(load.Token));
        }
        finally
        {
            if (_dashboardLoad == load)
            {
                _dashboardLoad = null;
            }
            load.Dispose();
        }
    }

    protected override void OnDisappearing()
    {
        _dashboardLoad?.Cancel();
        base.OnDisappearing();
    }

    private async Task LoadStockAttentionAsync(CancellationToken token)
    {
        try
        {
            var summary = await _modules.GetSummaryAsync(InventoryModule.Stock, token);
            if (!token.IsCancellationRequested && summary.OutOfStockCount > 0)
            {
                OutOfStockShortcut.Text = $"Out of stock · {summary.OutOfStockCount} ›";
                StockAttention.IsVisible = true;
            }
        }
        catch (Exception)
        {
            // Keep the shortcuts available when the summary cannot be loaded.
        }
    }

    private async Task LoadRecentMovementsAsync(CancellationToken token)
    {
        try
        {
            var movements = await _modules.GetRecentStockMovementsAsync(token);
            if (!token.IsCancellationRequested && movements.Count > 0)
            {
                BindableLayout.SetItemsSource(MovementList, movements);
                RecentMovements.IsVisible = true;
            }
        }
        catch (Exception)
        {
            // A failed history request leaves the Home shortcuts available.
        }
    }

    private async void OnOutOfStockClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(ModulePage), new ShellNavigationQueryParameters
        {
            ["module"] = InventoryModule.Stock,
            ["outOfStock"] = true
        });

    private async void OnCategoriesClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(CategoriesRoute);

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
