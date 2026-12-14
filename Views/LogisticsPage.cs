using System.Net.Http.Json;
using System.Text.Json;
using InventoryMobile.Services;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed partial class LogisticsPage : WorkspacePage
{
    private sealed record Position(Guid Id,string Warehouse,string Bin,string Lot,int Quantity,int Reserved,DateOnly? Expires);
    private sealed record Row(Position Position,string Name,Guid Version, Guid ProductId);
    private sealed record CountData(int Count,string Reason);
    private sealed record CountRow(Guid Id,string Name,int Quantity,CountData Input);
    private sealed record Audit(string Action,DateTimeOffset Recorded,Guid TargetId);
    private int _page = 1;
    private string _section = "Inventory";
    private readonly Entry _search = new() { Placeholder = "Product name, barcode or SKU", MaxLength = 80 };

    public LogisticsPage(AuthenticatedApiClient client) : base(client,"Inventory operations")
    {
        var choices = new[] { "Inventory", "Warehouses", "Expiring lots", "Review counts", "Audit", "Reports" };
        var picker = new Picker { ItemsSource = choices, SelectedIndex = 0 };
        picker.SelectedIndexChanged += async (_,_) => await Run(async () =>
        {
            _section = choices[Math.Max(0,picker.SelectedIndex)];
            _page = 1;
            await Refresh();
        });
        Tools.Add(picker);
        Tools.Add(_search);
        Tools.Add(ActionButton("Scan code",async () =>
        {
            picker.SelectedIndex = 0;
            _section = "Inventory";
            _search.IsVisible = true;
            await Scan();
        }));
        Tools.Add(ActionButton("Refresh", async () => { _page = 1; await Refresh(); }));
    }

    protected override async Task Refresh()
    {
        Rows.Clear();
        _search.IsVisible = _section == "Inventory";
        var more = false;
        if (_section == "Inventory")
        {
            var items = await new OperationsRepository(Client).ItemsAsync(_page,false,_search.Text,Token);
            more = items.Length == 50;
            foreach (var i in items.OrderByDescending(i => Preferences.Default.Get("favorite-" + i.Id.ToString("N"),false)))
                Add($"{i.Name} · {i.Quantity} {i.Unit}\n{i.Sku}  {i.Location}",
                    ActionButton("Details and actions ›", () => QuickActions(i)));
        }
        else if (_section == "Review counts")
        {
            foreach (var c in await Read<CountRow[]>("operations/counts"))
                Add($"{c.Name} · {c.Input.Reason}\nOn hand {c.Quantity} · Count {c.Input.Count} · Difference {c.Input.Count - c.Quantity}",
                    ActionButton("Approve adjustment",async () =>
                    {
                        if (await DisplayAlertAsync("Approve count?",c.Name + " → " + c.Input.Count,"Approve","Cancel"))
                            await Post($"counts/{c.Id}/Approve",new {});
                    }),ActionButton("Request recount",() => Post($"counts/{c.Id}/Recount",new {})));
        }
        else if (_section == "Audit")
        {
            var entries = await Read<Audit[]>($"operations/audit?page={_page}");
            more = entries.Length == 50;
            foreach (var e in entries) Add($"{e.Recorded.LocalDateTime:g} · {e.Action}\n{e.TargetId}");
        }
        else if (_section == "Reports")
        {
            await Reports();
        }
        else
        {
            var rows = await Read<Row[]>($"operations/positions?page={_page}" + (_section == "Warehouses" ? "" : "&days=" + Preferences.Default.Get("expiry.window",30)));
            more = rows.Length == 50;
            foreach (var r in rows)
            {
                var p = r.Position;
                Add($"{r.Name} · {p.Warehouse} / {p.Bin}\nLot {p.Lot} · Expiry {p.Expires:yyyy-MM-dd}\n{p.Quantity} units · {p.Reserved} reserved",
                    ActionButton("Manage lot", async () =>
                    {
                        var action = await DisplayActionSheetAsync(r.Name,"Cancel",null,"Transfer","Reserve","Release","Consume","Discard","Unallocate");
                        if (action is not (null or "Cancel")) await Allocate(r.ProductId,r.Version,p.Id,action);
                    }));
            }
        }
        if (Rows.Count == 0) Add("No records.");
        if (_page > 1) Rows.Add(ActionButton("Previous",async () => { _page--; await Refresh(); }));
        if (more) Rows.Add(ActionButton("Next",async () => { _page++; await Refresh(); }));
    }

    private async Task QuickActions(ManagedItem i)
    {
        var action = await DisplayActionSheetAsync(i.Name, "Cancel", null, "Add", "Remove", "History",
            "Record count", "Allocate to a location", "Returns, kits, units and quotes", "Photo, favorite and QR label");
        switch (action)
        {
            case "History":
                var product = await new OperationsRepository(Client).ProductAsync(i.Id,Token);
                await Shell.Current.GoToAsync(nameof(MovementHistoryPage),new ShellNavigationQueryParameters { ["product"] = product });
                break;
            case "Add":
            case "Remove":
                var amount = await Number(action + " · " + i.Name);
                var note = await Ask(action,"Reason (optional)",false);
                if (!await DisplayAlertAsync(i.Name,$"{action} {amount} {i.Unit}?","Confirm","Cancel")) return;
                var request = new PendingMovement(i.Id,i.Name,i.Version,Guid.NewGuid(),action,amount,
                    string.IsNullOrWhiteSpace(note) ? null : note);
                try
                {
                    await new ModuleRepository(Client).Replay(request,await Client.QueueKey());
                }
                catch (ModuleWriteException ex)
                {
                    await DisplayAlertAsync("Check stock",ex.StatusCode is 409 or 412
                        ? "Check version, blocks, available units and allocations."
                        : "Movement not confirmed. Check history before trying again.","OK");
                }
                await Refresh();
                break;
            case "Record count":
                var count = await Number("Physical count",true);
                var reason = await Ask("Count","Reference or reason");
                await Post("counts",new { operationId = Guid.NewGuid(),productId = i.Id,i.Version,count,reason });
                break;
            case "Allocate to a location": await Allocate(i.Id,i.Version,null,"Allocate"); break;
            case "Returns, kits, units and quotes": await ItemActions(i); break;
            case "Photo, favorite and QR label": await Media(i); break;
        }
    }

    private async Task<int> Number(string title, bool allowZero = false)
    {
        var text = await Ask(title,"Whole units");
        return int.TryParse(text,out var n) && n >= (allowZero ? 0 : 1) ? n : throw new FormatException();
    }

    private async Task Allocate(Guid productId, Guid version, Guid? source, string action)
    {
        var quantity = await Number(action);
        string? warehouse = null, bin = null, lot = null;
        DateOnly? expires = null, manufactured = null;
        if (action is "Allocate" or "Transfer")
        {
            warehouse = await Ask(action,"Destination warehouse");
            bin = await Ask(action,"Bin (optional)",false);
        }
        if (action == "Allocate")
        {
            lot = await Ask(action,"Lot (optional)",false);
            var made = await Ask(action,"Manufactured yyyy-MM-dd (optional)",false);
            if (made.Length > 0) manufactured = DateOnly.ParseExact(made,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
            var date = await Ask(action,"Expiration yyyy-MM-dd (optional)",false);
            if (date.Length > 0) expires = DateOnly.ParseExact(date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        }
        if (await DisplayAlertAsync(action + "?",quantity + " units","Confirm","Cancel"))
            await Post("positions", new { productId, version, operationId = Guid.NewGuid(), source, action, quantity, warehouse, bin, lot, manufactured, expires });
    }

    private async Task Reports()
    {
        AddDocumentActions();
        var data = new List<ManagedItem>();
        var repo = new OperationsRepository(Client);
        for (int page = 1; ; page++)
        {
            var batch = await repo.ItemsAsync(page,false,null,Token);
            data.AddRange(batch);
            if (batch.Length < 50) break;
        }
        foreach (var group in data.DistinctBy(i => i.Id).GroupBy(i => i.Currency))
        {
            var items = group.OrderByDescending(i => i.Cost * i.Quantity).ToArray();
            var total = items.Sum(i => i.Cost * i.Quantity) ?? 0;
            Add($"{group.Key} · {items.Length} items · {items.Count(i => i.Supply)} supplies\n" +
                $"Out of stock {items.Count(i => i.Quantity == 0)} · Reorder {items.Count(i => i.Suggested > 0)}\n" +
                (items.All(i => i.Cost is null) ? "" : $"Stock value {total:N2} · Estimated purchases {items.Sum(i => i.Cost * i.Suggested):N2}"));
            decimal cumulative = 0;
            foreach (var i in items)
            {
                var abc = total == 0 ? "—" : cumulative < total * .8m ? "A" : cumulative < total * .95m ? "B" : "C";
                cumulative += i.Quantity * (i.Cost ?? 0);
                Add($"{abc} · {i.Name} · {i.Quantity} {i.Unit}\nTurnover {i.Turnover:N2} · 30-day forecast {i.Forecast:N0} · Suggested {i.Suggested}");
            }
        }
    }
}
