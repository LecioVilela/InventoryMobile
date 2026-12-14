using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public partial class HomePage
{
    private async void SearchInventory(object? sender,EventArgs args)
    {
        if (string.IsNullOrWhiteSpace(GlobalSearch.Text) || _dashboardLoad == null) return;
        var token = _dashboardLoad.Token;
        try
        {
            var hits = await _operations.SearchAsync(GlobalSearch.Text, token);
            token.ThrowIfCancellationRequested();
            var labels = hits.Select(x => $"{x.Kind} · {x.Name}" + (x.Kind is "Product" or "Supply" ? $" · {x.Quantity}" : "")).ToArray();
            if (labels.Length == 0) { await DisplayAlertAsync("Search","No matches.","OK"); return; }
            var selected = await DisplayActionSheetAsync("Matching records","Cancel",null,labels);
            var index = Array.IndexOf(labels,selected);
            if (index < 0) return;
            var hit = hits[index];
            if (hit.Kind is "Product" or "Supply")
            {
                var product = await _operations.ProductAsync(hit.Id,token);
                await Shell.Current.GoToAsync(nameof(MovementHistoryPage),new ShellNavigationQueryParameters { ["product"] = product });
            }
            else await Shell.Current.GoToAsync(hit.Kind == "Category" ? "//CategoriesPage" : "//Suppliers");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { if (!token.IsCancellationRequested) await DisplayAlertAsync("Search","Unable to open results.","OK"); }
    }

    private async void OnRetryOverviewClicked(object? sender, EventArgs args) =>
        await LoadSectionAsync(LoadIndicators);

    private async Task LoadIndicators(CancellationToken token)
    {
        RetryOverview.IsVisible = false;
        Indicators.Text = "Loading inventory overview…";
        try
        {
            var days = Preferences.Default.Get("expiry.window", 30);
            var s = await _operations.OverviewAsync(days, token);
            token.ThrowIfCancellationRequested();
            var lines = new List<string>
            {
                $"{s.Products} products   ·   {s.Supplies} supplies   ·   {s.Pending} open orders",
                $"{s.Expiring} lots expiring in {days} days   ·   {s.Expired} expired"
            };
            foreach (var m in s.Money)
            {
                lines.Add($"{m.Currency} {m.Value:N2} on hand · {m.Supplies:N2} in supplies");
                lines.Add($"This month · Received {m.Purchases:N2} · Consumed {m.Consumption:N2} · Losses {m.Losses:N2}");
            }
            if (s.Unpriced != 0) lines.Add($"{s.Unpriced} items excluded from valuation (no cost settings).");
            Indicators.Text = string.Join("\n",lines);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            var status = (error as Flurl.Http.FlurlHttpException)?.StatusCode;
            if (error is Flurl.Http.FlurlHttpException http) http.Call.Response?.Dispose();
            if (token.IsCancellationRequested) return;
            System.Diagnostics.Debug.WriteLine($"Inventory overview failed ({error.GetType().Name}, HTTP {status}).");
            Indicators.Text = status switch
            {
                401 => "Sign in again to see your inventory overview.",
                403 => "You don't have permission to view this inventory.",
                404 => "This server does not support the inventory overview.",
                _ => "Couldn't load your inventory overview."
            };
            RetryOverview.IsVisible = true;
        }
    }
}
