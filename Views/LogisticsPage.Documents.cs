using System.Globalization;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed partial class LogisticsPage
{
    private void AddDocumentActions()
    {
        Rows.Add(ActionButton("Export report", ExportReport));
        Rows.Add(ActionButton("Import new products", ImportProducts));
    }

    private async Task ImportProducts()
    {
        if (!await DisplayAlertAsync("Import new products",
            "Choose CSV or XLSX with Name and optional Minimum columns. Other columns are ignored. Existing products are never overwritten.",
            "Choose file", "Cancel")) return;
        var file = await FilePicker.Default.PickAsync();
        if (file is null) return;
        List<ModuleDraft> drafts;
        try
        {
            var bytes = await InventoryFiles.ReadLimited(file,2_000_000,Token);
            var ext = Path.GetExtension(file.FileName).TrimStart('.').ToLowerInvariant();
            drafts = await Task.Run(() => ReportTable.Import(bytes,ext),Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception error)
        {
            await DisplayAlertAsync("Invalid file",error is InvalidDataException ? error.Message :
                "Use a valid CSV or XLSX with a Name header.","OK");
            return;
        }
        if (!await DisplayAlertAsync($"Create {drafts.Count} products?",
            string.Join("\n",drafts.Take(5).Select(x => x.Name)) + (drafts.Count > 5 ? "\n…" : ""), "Import","Cancel")) return;
        var repo = new ModuleRepository(Client);
        int created = 0, skipped = 0;
        foreach (var draft in drafts)
        {
            try
            {
                await repo.SaveAsync(InventoryModule.Products,null,draft,Token);
                created++;
            }
            catch (ModuleWriteException e) when (e.StatusCode == 409) { skipped++; }
            catch (OperationCanceledException) { return; }
            catch (Exception)
            {
                await DisplayAlertAsync("Import interrupted",
                    $"{created} created, {skipped} duplicates. Check {draft.Name} before retrying.", "OK");
                return;
            }
        }
        await DisplayAlertAsync("Import complete",$"{created} created, {skipped} duplicates.","OK");
        await Refresh();
    }

    private async Task ExportReport()
    {
        var type = await DisplayActionSheetAsync("Report","Cancel",null,
            "Stock","Low stock","Out of stock","No outflow in 30 days","Replenishment","Turnover","Movements","Consumption",
            "Losses","Purchases","Supplier performance","Lots and expiry");
        if (type is null or "Cancel") return;
        var format = await DisplayActionSheetAsync("Format","Cancel",null,"PDF","XLSX","CSV");
        if (format is null or "Cancel") return;
        var filter = await Ask(type,"Product name contains (optional)",false);
        var repo = new OperationsRepository(Client);
        var rows = new List<string[]>();
        string[] headers;
        bool Match(string value) => value.Contains(filter,StringComparison.OrdinalIgnoreCase);
        if (type is "Purchases" or "Supplier performance")
        {
            var orders = await InventoryFiles.Orders(repo,Token);
            var supplier = await Ask(type,"Supplier contains (optional)",false);
            var matching = orders.Where(x => Match(x.Product) && x.Supplier.Contains(supplier,StringComparison.OrdinalIgnoreCase)).ToArray();
            if (type == "Purchases")
            {
                await InventoryFiles.Export(this,InventoryFiles.OrderTable(matching,"Purchases"),format,Token);
                return;
            }
            headers = ["Supplier","Currency","Orders","Overdue lines","Received units","Ordered total"];
            foreach (var g in matching.Where(x => x.Order.State is "Ordered" or "PartiallyReceived" or "Received")
                .GroupBy(x => (x.Supplier,x.Order.Currency)))
            {
                var today = DateOnly.FromDateTime(DateTime.Now);
                rows.Add([g.Key.Supplier,g.Key.Currency,g.Select(x => x.Order.GroupId).Distinct().Count().ToString(),
                    g.Count(x => x.Order.Expected < today && x.Order.State != "Received").ToString(),
                    g.Sum(x => (long)x.Order.Received).ToString(),g.Sum(x => x.Order.Total).ToString(CultureInfo.InvariantCulture)]);
            }
        }
        else if (type == "Lots and expiry")
        {
            var warehouse = await Ask(type,"Warehouse contains (optional)",false);
            headers = ["Product","Warehouse","Bin","Lot","Quantity","Reserved","Expires"];
            for (int page = 1; ; page++)
            {
                var positions = await Read<Row[]>($"operations/positions?page={page}");
                foreach (var r in positions.Where(x => Match(x.Name) && x.Position.Warehouse.Contains(warehouse,StringComparison.OrdinalIgnoreCase)))
                {
                    var p = r.Position;
                    rows.Add([r.Name,p.Warehouse,p.Bin,p.Lot,p.Quantity.ToString(),p.Reserved.ToString(),$"{p.Expires:yyyy-MM-dd}"]);
                }
                if (positions.Length < 50) break;
            }
        }
        else if (type is "Movements" or "Consumption" or "Losses")
        {
            headers = ["Time","Product","Operation","Before","After","Reason","Department"];
            var period = await Ask(type,"Number of days (1–3650)");
            if (!int.TryParse(period,out int days) || days is < 1 or > 3650) throw new FormatException();
            var since = DateTimeOffset.UtcNow.AddDays(-days);
            var stock = new ModuleRepository(Client);
            StockHistoryPage? page = null;
            do
            {
                page = await stock.GetStockHistoryAsync(page?.NextRecordedAt,page?.NextId,Token);
                foreach (var m in page.Items.Where(x => x.RecordedAt >= since && Match(x.ProductName)))
                {
                    if (type == "Consumption" && (m.Operation != "Remove" ||
                        (string.IsNullOrWhiteSpace(m.Department) && m.Reason?.StartsWith("Consume ",StringComparison.OrdinalIgnoreCase) != true))) continue;
                    if (type == "Losses" && (m.Operation != "Remove" || m.Reason?.StartsWith("Discard ",StringComparison.OrdinalIgnoreCase) != true)) continue;
                    rows.Add([m.RecordedAt.ToString("O"),m.ProductName,m.Operation,m.PreviousQuantity.ToString(),
                        m.Quantity.ToString(),m.Reason ?? "",m.Department ?? ""]);
                }
            } while (page.NextRecordedAt >= since && page.NextId.HasValue);
        }
        else
        {
            var key = await DisplayActionSheetAsync("Additional filter","Cancel",null,"All","Category","Supplier","Location");
            if (key is null or "Cancel") return;
            var term = key == "All" ? "" : await Ask(type,key + " contains");
            var catalog = new ModuleRepository(Client);
            var allowed = new HashSet<Guid>();
            if (key is "Category" or "Supplier")
            {
                for (int page = 1; ; page++)
                {
                    var chunk = await catalog.ListAsync(InventoryModule.Products,page,null,Token);
                    foreach (var product in chunk.Items)
                    {
                        var field = key == "Supplier" ? product.SupplierName : product.CategoryName;
                        if (field?.Contains(term,StringComparison.OrdinalIgnoreCase) == true) allowed.Add(product.Id);
                    }
                    if (!chunk.HasNextPage) break;
                }
            }
            var openings = new Dictionary<Guid,int>();
            var removals = new Dictionary<Guid,long>();
            if (type == "Turnover")
            {
                var since = DateTimeOffset.UtcNow.AddDays(-30);
                StockHistoryPage? cursor = null;
                do
                {
                    cursor = await catalog.GetStockHistoryAsync(cursor?.NextRecordedAt,cursor?.NextId,Token);
                    foreach (var m in cursor.Items.Where(m => m.RecordedAt >= since))
                    {
                        openings[m.ProductId] = m.PreviousQuantity;
                        if (m.Operation == "Remove") removals[m.ProductId] = removals.GetValueOrDefault(m.ProductId) + m.Amount;
                    }
                } while (cursor.NextRecordedAt >= since && cursor.NextId.HasValue);
            }
            headers = type == "Turnover" ? ["Name","Unit","Opening","Closing","30-day removals","Turnover"] :
                ["Name","SKU","Barcode","Unit","Quantity","Minimum","Maximum","Currency","Unit cost","Stock value","Pending","Suggested"];
            var seen = new HashSet<Guid>();
            for (int page = 1; ; page++)
            {
                var items = await repo.ItemsAsync(page,false,filter,Token);
                foreach (var i in items.Where(i => seen.Add(i.Id)))
                {
                    if ((key is "Category" or "Supplier") && !allowed.Contains(i.Id)
                        || key == "Location" && i.Location?.Contains(term,StringComparison.OrdinalIgnoreCase) != true) continue;
                    if (type == "Turnover")
                    {
                        int opening = openings.GetValueOrDefault(i.Id,i.Quantity);
                        decimal average = (opening + (decimal)i.Quantity) / 2;
                        var removed = removals.GetValueOrDefault(i.Id);
                        rows.Add([i.Name,i.Unit,opening.ToString(),i.Quantity.ToString(),removed.ToString(),
                            average == 0 ? "" : (removed / average).ToString("0.####",CultureInfo.InvariantCulture)]);
                        continue;
                    }
                    if (type == "Low stock" && !(i.Quantity > 0 && i.Quantity <= i.MinimumQuantity)
                        || type == "Out of stock" && i.Quantity != 0
                        || type == "No outflow in 30 days" && i.Daily != 0
                        || type == "Replenishment" && i.Suggested == 0) continue;
                    rows.Add([i.Name,i.Sku ?? "",i.Barcode ?? "",i.Unit,i.Quantity.ToString(),i.MinimumQuantity?.ToString() ?? "",
                        i.Maximum.ToString(),i.Currency,i.Cost?.ToString(CultureInfo.InvariantCulture) ?? "",
                        (i.Cost*i.Quantity)?.ToString(CultureInfo.InvariantCulture) ?? "",i.Pending.ToString(),i.Suggested.ToString()]);
                }
                if (items.Length < 50) break;
            }
        }
        await InventoryFiles.Export(this,new ReportTable(type,headers,rows),format,Token);
    }
}
