using System.Net.Http.Json;
using System.Text.Json;
using InventoryMobile.Services;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

using System.Globalization;

public sealed partial class LogisticsPage
{
    private sealed record Part(Guid ProductId,int Units);

    private sealed record Offer(Guid SupplierId,decimal Price,string Currency);
    private sealed record Quote(string Supplier,Offer Offer,DateTimeOffset Recorded);

    private async Task ItemActions(ManagedItem item)
    {
        var action = await DisplayActionSheetAsync(item.Name,"Cancel",null,"Return in","Return to supplier",
            "Discard","Convert units","Assemble kits","Supplier prices");
        switch (action)
        {
            case "Supplier prices":
                var offers = await Read<Quote[]>($"operations/offers/{item.Id}");
                var list = offers.DistinctBy(x => x.Offer.SupplierId).OrderBy(x => x.Offer.Price)
                    .Select(x => $"{x.Supplier} · {x.Offer.Currency} {x.Offer.Price:N2} · {x.Recorded:d}");
                if (!await DisplayAlertAsync("Latest prices",offers.Length == 0 ? "No offers" : string.Join("\n",list),"Add offer","Close")) return;
                var term = await Ask("Supplier","Search by name");
                var suppliers = await new ModuleRepository(Client).ListAsync(InventoryModule.Suppliers,1,true,Token,search:term);
                var name = await DisplayActionSheetAsync("Supplier","Cancel",null,suppliers.Items.Select(x => x.Name).ToArray());
                var supplier = suppliers.Items.FirstOrDefault(x => x.Name == name);
                if (supplier == null) return;
                var price = DecimalValue(await Ask("Unit price",item.Currency));
                await Post($"offers/{item.Id}",new { supplierId=supplier.Id, price, item.Currency });
                return;
            case "Assemble kits":
                var parts = (await Read<Part[]>($"operations/kits/{item.Id}")).ToList();
                if (parts.Count > 0 && !await DisplayAlertAsync(item.Name,"Use previous composition?","Reuse","Replace")) parts.Clear();
                if (parts.Count == 0)
                {
                    do
                    {
                        var sku = await Ask("Component","Scan or enter an exact SKU");
                        var candidates = await new OperationsRepository(Client).ItemsAsync(1,false,sku,Token);
                        var part = candidates.FirstOrDefault(x => x.Id != item.Id && string.Equals(x.Sku,sku,StringComparison.OrdinalIgnoreCase));
                        if (part is null || parts.Any(x => x.ProductId == part.Id))
                        {
                            await DisplayAlertAsync("Component","Choose another configured SKU.","OK");
                            return;
                        }
                        parts.Add(new Part(part.Id,await Number(part.Name + " per kit")));
                    } while (parts.Count < 50 && await DisplayAlertAsync("Composition","Add another component?","Yes","Done"));
                }
                var quantity = await Number("Kits to assemble");
                if (await DisplayAlertAsync(item.Name,$"Build {quantity} and consume components?","Build","Cancel"))
                    await Post($"kits/{item.Id}",new { operationId=Guid.NewGuid(),item.Version,quantity,parts });
                return;
            case "Return in":
            case "Return to supplier":
            case "Discard":
            case "Convert units":
            {
                var operation = action == "Return in" ? "Add" : "Remove";
                int amount;
                if (action == "Convert units")
                {
                    operation = await DisplayActionSheetAsync("Movement","Cancel",null,"Add","Remove");
                    if (operation is not ("Add" or "Remove")) return;
                    var multiplier = await Number($"Base units ({item.Unit}) per package");
                    var converted = multiplier * DecimalValue(await Ask("Packages","Fractional quantities are accepted"));
                    if (converted <= 0 || converted > int.MaxValue || converted != decimal.Truncate(converted))
                    {
                        await DisplayAlertAsync("Quantity","Choose a smaller base unit. The result must be whole base units.","OK");
                        return;
                    }
                    amount = (int)converted;
                }
                else amount = await Number(action);
                var reason = action + " " + await Ask(action,"Reference or reason");
                if (!await DisplayAlertAsync(item.Name,$"{operation} {amount} {item.Unit}?","Confirm","Cancel")) return;
                using var body = JsonContent.Create(new { operationId=Guid.NewGuid(),item.Version,operation,amount,reason,purpose=action });
                using var response = await Client.SendAsync(HttpMethod.Post,$"stock/{item.Id}/movements",body,Token);
                await Refresh();
                return;
            }
        }
    }

    private static decimal DecimalValue(string value) =>
        decimal.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out var n) && n is >= 0 and <= 1000000000
        ? n : throw new FormatException();
}
