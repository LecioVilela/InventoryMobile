using System.Globalization;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

internal static class InventoryFiles
{
    public static async Task<byte[]> ReadLimited(FileResult file, int limit, CancellationToken token)
    {
        await using var source = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        int read;
        while ((read = await source.ReadAsync(chunk,token)) > 0)
        {
            if (buffer.Length + read > limit) throw new InvalidDataException("File too large.");
            buffer.Write(chunk,0,read);
        }
        return buffer.ToArray();
    }

    public static async Task<List<PurchaseRow>> Orders(OperationsRepository repo,CancellationToken token)
    {
        var data = new Dictionary<Guid,PurchaseRow>();
        for (int page = 1; ; page++)
        {
            var rows = await repo.OrdersAsync(page,token);
            foreach (var row in rows) data.TryAdd(row.Order.Id,row);
            if (rows.Length < 50) return data.Values.ToList();
        }
    }

    public static ReportTable OrderTable(IEnumerable<PurchaseRow> rows,string title) =>
        new(title,["PO","Supplier","Product","Ordered","Received","State","Expected","Currency","Total","Notes"],
            rows.Select(x => new[] { x.Order.GroupId.ToString(),x.Supplier,x.Product,x.Order.Requested.ToString(),
                x.Order.Received.ToString(),x.Order.State,$"{x.Order.Expected:yyyy-MM-dd}",x.Order.Currency,
                x.Order.Total.ToString(CultureInfo.InvariantCulture),x.Order.Notes ?? "" }).ToList());

    public static async Task Export(ContentPage page, ReportTable sheet, string format, CancellationToken token)
    {
        if (sheet.Rows.Count == 0)
        {
            await page.DisplayAlertAsync("Report","No matching records.","OK");
            return;
        }
        var ext = format.ToLowerInvariant();
        var path = Path.Combine(FileSystem.CacheDirectory,$"Inventory-{Guid.NewGuid():N}.{ext}");
        var bytes = await Task.Run(() => sheet.Export(ext),token);
        await File.WriteAllBytesAsync(path,bytes,token);
        token.ThrowIfCancellationRequested();
        await Share.Default.RequestAsync(new ShareFileRequest { Title = sheet.Title, File = new ShareFile(path) });
    }

    public static async Task PurchaseDocuments(ContentPage page, OperationsRepository repo, Guid group, CancellationToken token)
    {
        var folder = Path.Combine(FileSystem.AppDataDirectory,"PurchaseAttachments",group.ToString("N"));
        var paths = Directory.Exists(folder) ? Directory.GetFiles(folder,"*.pdf") : [];
        var options = new[] { "Export purchase PDF", "Attach local PDF" }.Concat(paths.Select(p => Path.GetFileName(p)!)).ToArray();
        var action = await page.DisplayActionSheetAsync("Documents on this device","Cancel",null,options);
        if (action is null or "Cancel") return;
        var orders = (await Orders(repo,token)).Where(x => x.Order.GroupId == group).ToArray();
        if (orders.Length == 0) return;
        if (action == options[0])
        {
            await Export(page,OrderTable(orders,"Purchase order"),"PDF",token);
        }
        else if (action == options[1])
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Pdf });
            if (file is null) return;
            byte[] bytes;
            try { bytes = await ReadLimited(file,10_000_000,token); }
            catch (InvalidDataException)
            {
                await page.DisplayAlertAsync("Attachment","Select a PDF smaller than 10 MB.","OK");
                return;
            }
            if (!bytes.AsSpan().StartsWith("%PDF-"u8))
            {
                await page.DisplayAlertAsync("Attachment","Select a PDF.","OK");
                return;
            }
            Directory.CreateDirectory(folder);
            var name = $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.pdf";
            await File.WriteAllBytesAsync(Path.Combine(folder,name),bytes,token);
            await page.DisplayAlertAsync("Attached on this device",name,"OK");
        }
        else if (paths.FirstOrDefault(p => Path.GetFileName(p) == action) is string selected)
            await Launcher.Default.OpenAsync(new OpenFileRequest("Purchase attachment",new ReadOnlyFile(selected)));
    }
}
