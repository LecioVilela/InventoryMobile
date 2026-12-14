using System.Globalization;
using Flurl.Http;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed partial class OperationsPage : ContentPage
{
    private readonly OperationsRepository _operations;
    private readonly ModuleRepository _modules;
    private readonly ICategoryRepository _categories;
    private readonly Picker _mode = new() { ItemsSource = new[] { "Supplies", "All items", "Purchase orders", "Supplier profiles" } };
    private readonly SearchBar _search = new() { Placeholder = "Name, SKU or barcode", MaxLength = 80 };
    private readonly VerticalStackLayout _rows = new() { Spacing = 16 };
    private readonly Label _message = new();
    private readonly ScrollView _scroll = new();
    private readonly VerticalStackLayout _layout = new() { Spacing = 12, Padding = 16, MaximumWidthRequest = 760 };
    private CancellationTokenSource? _active;
    private bool _busy;
    private int _page = 1;

    public OperationsPage(OperationsRepository operations, ModuleRepository modules, ICategoryRepository categories)
    {
        Title = "Inventory operations";
        _operations = operations;
        _modules = modules;
        _categories = categories;
        _mode.SelectedIndex = 0;
        _layout.Add(_mode);
        _layout.Add(_search);
        _layout.Add(_message);
        _layout.Add(_rows);
        _scroll.Content = _layout;
        Content = _scroll;
        _mode.SelectedIndexChanged += async (_, _) =>
        {
            _search.Text = "";
            _search.IsVisible = _mode.SelectedIndex != 2;
            _search.Placeholder = _mode.SelectedIndex == 3 ? "Supplier name" : "Name, SKU or barcode";
            await RunAsync(t => LoadAsync(1, t));
        };
        _search.SearchButtonPressed += async (_, _) => await RunAsync(t => LoadAsync(1, t));
        ToolbarItems.Add(new ToolbarItem("Refresh", null, async () => await RunAsync(t => LoadAsync(1, t))));
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _active = new();
        _layout.IsEnabled = true;
        _busy = false;
        await RunAsync(t => LoadAsync(_page, t));
    }

    protected override void OnDisappearing()
    {
        _active?.Cancel();
        _active?.Dispose();
        _active = null;
        _rows.Clear();
        _message.Text = "";
        base.OnDisappearing();
    }

    private async Task RunAsync(Func<CancellationToken, Task> work)
    {
        if (_active is null || _busy) return;
        var token = _active.Token;
        _busy = true;
        _layout.IsEnabled = false;
        _message.Text = "Working…";
        try
        {
            await work(token);
            if (!token.IsCancellationRequested) _message.Text = "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            var http = error as FlurlHttpException;
            var code = http?.StatusCode;
            http?.Call.Response?.Dispose();
            if (token.IsCancellationRequested) return;
            _message.Text = code switch
            {
                403 => "This action requires additional permissions.",
                400 => "Check the fields, quantities and selected supplier.",
                409 => "Check the current balance, status, SKU and barcode. Refresh before retrying.",
                412 => "Record changed. Refresh to get the latest version.",
                _ => "Request not confirmed. Refresh to check before retrying."
            };
            await _scroll.ScrollToAsync(0, 0, false);
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _busy = false;
                _layout.IsEnabled = true;
            }
        }
    }

    private Button ActionButton(string text, Func<CancellationToken, Task> action)
    {
        var button = new Button { Text = text, MinimumHeightRequest = 44 };
        button.Clicked += async (_, _) => await RunAsync(action);
        return button;
    }

    private static Label Heading(string text) => new() { Text = text, FontFamily = "OpenSansSemibold", FontSize = 18 };

    private async Task LoadAsync(int page, CancellationToken token)
    {
        _rows.Clear();
        _page = page;
        if (page > 1) _rows.Add(ActionButton("‹ Previous page", t => LoadAsync(page - 1, t)));
        _rows.Add(new Label { Text = $"Page {page}" });
        bool more;
        int count;
        switch (_mode.SelectedIndex)
        {
            case 2:
                var orders = await _operations.OrdersAsync(page, token);
                token.ThrowIfCancellationRequested();
                count = orders.Length;
                more = count == 50;
                foreach (var row in orders) RenderOrder(row);
                break;
            case 3:
                var profiles = await _modules.ListAsync(InventoryModule.Suppliers, page, null, token, search: _search.Text);
                token.ThrowIfCancellationRequested();
                count = profiles.Items.Count;
                more = profiles.HasNextPage;
                foreach (var profile in profiles.Items)
                    _rows.Add(ActionButton(profile.Name + " ›", async t =>
                    {
                        var details = await _operations.SupplierAsync(profile.Id, t);
                        t.ThrowIfCancellationRequested();
                        SupplierForm(profile, details);
                    }));
                break;
            default:
                var items = await _operations.ItemsAsync(page, _mode.SelectedIndex == 0, _search.Text, token);
                token.ThrowIfCancellationRequested();
                count = items.Length;
                more = count == 50;
                if (_mode.SelectedIndex == 0)
                    _rows.Add(ActionButton("Configure a product as a supply", _ =>
                    {
                        _mode.SelectedIndex = 1;
                        return LoadAsync(1, token);
                    }));
                _rows.Add(ActionButton("New product", _ => Navigation.PushAsync(
                    new CatalogEditorPage(InventoryModule.Products, null, _modules, _categories))));
                if (items.Any(i => i.Cost.HasValue))
                    _rows.Add(ActionButton("Review replenishment · all matching pages", ReplenishmentAsync));
                foreach (var item in items) RenderItem(item);
                break;
        }
        if (count == 0) _rows.Add(new Label { Text = "No records on this page." });
        if (more) _rows.Add(ActionButton("Next page ›", t => LoadAsync(page + 1, t)));
        await _scroll.ScrollToAsync(0, 0, false);
    }

    private async Task ReplenishmentAsync(CancellationToken token)
    {
        var groups = await _operations.SuggestionsAsync(_mode.SelectedIndex == 0, _search.Text, token);
        token.ThrowIfCancellationRequested();
        BeginForm("Suggested purchases by supplier");
        if (groups.Length == 0)
            _rows.Add(new Label { Text = "No suggestions. Set a supplier, minimum and maximum on items to enable replenishment." });
        foreach (var group in groups)
        {
            var sample = group[0];
            _rows.Add(new Label { Text = $"{sample.Name} and {group.Length - 1} more · {sample.Currency}" });
            _rows.Add(ActionButton($"Review {group.Length} line(s) ›", _ => DraftFormAsync(group)));
        }
    }

    private void RenderItem(ManagedItem item)
    {
        var card = new VerticalStackLayout { Spacing = 6 };
        card.Add(Heading($"{item.Name}  ·  {item.Quantity} {item.Unit}"));
        card.Add(new Label { Text = $"{(item.Supply ? "Supply" : "Product")} · {item.Sku}  {item.Barcode}  {item.Location}\n" +
            $"Min {item.MinimumQuantity ?? 0} · Max {item.Maximum} · Daily {item.Daily:0.##}\nPending {item.Pending} · Suggested {item.Suggested}" });
        if (item.Cost.HasValue)
            card.Add(new Label { Text = $"Cost {item.Currency} {item.Cost:0.######} · Last {item.LastPrice:0.######}" });
        card.Add(ActionButton("Details and actions ›", async token =>
        {
            var choices = new List<string> { "Product, minimum and supplier", "Movement history" };
            if (item.Cost.HasValue) choices.Add("Configure item");
            if (item.Cost.HasValue && item.SupplierId.HasValue && item.PolicyVersion != Guid.Empty) choices.Add("New purchase order");
            if (item.Supply && item.Quantity > 0) choices.Add("Consume");
            var choice = await DisplayActionSheetAsync(item.Name, "Cancel", null, choices.ToArray());
            token.ThrowIfCancellationRequested();
            switch (choice)
            {
                case "Product, minimum and supplier":
                    var product = await _operations.ProductAsync(item.Id, token);
                    token.ThrowIfCancellationRequested();
                    await Navigation.PushAsync(new CatalogEditorPage(InventoryModule.Products, product, _modules, _categories));
                    break;
                case "Movement history":
                    var selected = await _operations.ProductAsync(item.Id, token);
                    token.ThrowIfCancellationRequested();
                    await Shell.Current.GoToAsync(nameof(MovementHistoryPage),
                        new ShellNavigationQueryParameters { ["product"] = selected });
                    break;
                case "Configure item": PolicyForm(item); break;
                case "New purchase order": await DraftFormAsync([item]); break;
                case "Consume": ConsumptionForm(item); break;
            }
        }));
        _rows.Add(new Border { Padding = 12, Content = card });
    }

    private void RenderOrder(PurchaseRow row)
    {
        var order = row.Order;
        var card = new VerticalStackLayout { Spacing = 6 };
        card.Add(Heading($"{row.Product} · {row.Supplier}"));
        card.Add(new Label { Text = $"PO {order.GroupId}\n{order.State} · {order.Received}/{order.Requested} received\n" +
            $"{order.Currency} {order.Total:N2} · Due {order.Expected:d}\n{order.Notes}" });
        card.Add(ActionButton("Order documents", token => InventoryFiles.PurchaseDocuments(this,_operations,order.GroupId,token)));
        if (order.Next is string next)
            card.Add(ActionButton(next == "Receive" ? "Receive units" : $"Set to {next}", token => TransitionAsync(row, next, token)));
        if (order.CanCancel) card.Add(ActionButton("Cancel line", token => TransitionAsync(row, "Cancelled", token)));
        _rows.Add(new Border { Padding = 12, Content = card });
    }

    private async Task TransitionAsync(PurchaseRow row, string state, CancellationToken token)
    {
        var amount = 0;
        if (state == "Receive")
        {
            var text = await DisplayPromptAsync(row.Product, $"Units received (up to {row.Order.Requested - row.Order.Received})", keyboard: Keyboard.Numeric);
            if (text is null) return;
            if (!int.TryParse(text, out amount) || !row.Order.CanReceive(amount))
            {
                await DisplayAlertAsync("Invalid quantity", "Enter a positive quantity within the remaining order.", "OK");
                return;
            }
        }
        if (await DisplayAlertAsync(row.Product, state == "Receive" ? $"Receive {amount} units?" : $"Set this line to {state}?", "Confirm", "Cancel"))
        {
            var id = Guid.NewGuid();
            await SaveAsync(async t =>
            {
                try { await _operations.ChangeAsync(row.Order, id, state, amount, t); }
                catch (FlurlHttpException e) when (!t.IsCancellationRequested && e.StatusCode is null or >= 500)
                {
                    e.Call.Response?.Dispose();
                    if (!await DisplayAlertAsync("Change not confirmed", "Retry the same operation?", "Retry", "Cancel"))
                        throw;
                    await _operations.ChangeAsync(row.Order, id, state, amount, t);
                }
            }, token);
        }
    }
}
