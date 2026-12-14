using System.Globalization;
using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using Microsoft.VisualBasic.FileIO;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace InventoryMobile.Repositories.Modules;

public sealed record ReportTable(string Title, string[] Headers, List<string[]> Rows)
{
    private static readonly object PdfLock = new();

    public byte[] Export(string extension)
    {
        using var output = new MemoryStream();
        switch (extension)
        {
            case "pdf":
                lock (PdfLock) WritePdf(output);
                break;
            case "csv":
                using (var writer = new StreamWriter(output, new UTF8Encoding(true)))
                {
                    foreach (var row in Rows.Prepend(Headers))
                        writer.WriteLine(string.Join(",", row.Select(CsvField)));
                }
                break;
            case "xlsx":
                using (var workbook = new XLWorkbook())
                {
                    var sheet = workbook.AddWorksheet("Inventory");
                    var line = 1;
                    foreach (var row in Rows.Prepend(Headers))
                    {
                        for (int i = 0; i < row.Length; i++) sheet.Cell(line, i+1).Value = row[i];
                        line++;
                    }
                    sheet.Row(1).Style.Font.Bold = true;
                    sheet.Columns(1, Headers.Length).Width = 22;
                    sheet.SheetView.FreezeRows(1);
                    workbook.SaveAs(output);
                }
                break;
            default: throw new InvalidDataException("Unsupported format.");
        }
        return output.ToArray();
    }

    private static bool Prefix(string value) => value.TrimStart() is ['=' or '-' or '+' or '@' or '\'', ..];

    private static string CsvField(string value) =>
        "\"" + (Prefix(value) ? "'" : "") + value.Replace("\"","\"\"") + "\"";

    public static List<ModuleDraft> Import(byte[] bytes, string extension)
    {
        if (bytes.Length > 2_000_000) throw new InvalidDataException("Select a file up to 2 MB.");
        using var stream = new MemoryStream(bytes);
        var rows = new List<string[]>();
        if (extension == "csv")
        {
            using var csv = new TextFieldParser(stream, new UTF8Encoding(false,true));
            csv.SetDelimiters(",");
            csv.HasFieldsEnclosedInQuotes = true;
            while (!csv.EndOfData && rows.Count <= 501)
                rows.Add(csv.ReadFields()!.Select(v => v.StartsWith('\'') && Prefix(v[1..]) ? v[1..] : v).ToArray());
        }
        else if (extension == "xlsx")
        {
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, true))
                if (archive.Entries.Count > 250 || archive.Entries.Sum(e => e.Length) > 10_000_000)
                    throw new InvalidDataException("Workbook is too large.");
            stream.Position = 0;
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet(1);
            var cols = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            int last = sheet.LastRowUsed()?.RowNumber() ?? 0;
            if (last > 501 || cols > 40) throw new InvalidDataException("Use up to 500 products and 40 columns.");
            for (int i = 1; i <= last; i++)
            {
                var row = new string[cols];
                for (int j = 0; j < cols; j++)
                {
                    var cell = sheet.Cell(i,j+1);
                    if (cell.HasFormula) throw new InvalidDataException("Remove formulas before importing.");
                    row[j] = cell.GetString();
                }
                rows.Add(row);
            }
        }
        else throw new InvalidDataException("Choose a CSV or XLSX file.");
        if (rows.Count is < 2 or > 501) throw new InvalidDataException("Import 1–500 products per file.");
        var columns = rows[0].Select(s => s.Trim().ToUpperInvariant()).ToArray();
        int name = Array.IndexOf(columns,"NAME"), minimum = Array.IndexOf(columns,"MINIMUM");
        if (name < 0 || columns.Distinct().Count() != columns.Length) throw new InvalidDataException("Provide a Name column and unique headers.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<ModuleDraft>();
        foreach (var row in rows.Skip(1))
        {
            var title = row.ElementAtOrDefault(name)?.Trim();
            var minText = minimum < 0 ? null : row.ElementAtOrDefault(minimum)?.Trim();
            int min = 0;
            if (row.Length != columns.Length || title is null or "" or {Length: >80} || title.Any(char.IsControl)
                || !seen.Add(title) || (!string.IsNullOrEmpty(minText) && !int.TryParse(minText,NumberStyles.None,CultureInfo.InvariantCulture,out min)))
                throw new InvalidDataException($"Check row {items.Count + 2} for missing fields, invalid values or duplicates.");
            items.Add(new ModuleDraft(title,null,null,string.IsNullOrEmpty(minText) ? null : min));
        }
        return items;
    }

    private void WritePdf(Stream output)
    {
        GlobalFontSettings.FontResolver ??= new ReportFont();
        using var document = new PdfDocument();
        document.Info.Title = Title;
        var font = new XFont("OpenSans",10);
        var heading = new XFont("OpenSans",16);
        XGraphics? canvas = null;
        int y = 900;
        try
        {
            foreach (var row in Rows)
            {
                var text = string.Join("    ", Headers.Zip(row, (key, value) => key + ": " + value))
                    .Replace('\r',' ').Replace('\n',' ');
                while (text.Length > 0)
                {
                    if (y > 770)
                    {
                        canvas?.Dispose();
                        var page = document.AddPage();
                        page.Size = PdfSharp.PageSize.A4;
                        canvas = XGraphics.FromPdfPage(page);
                        canvas.DrawString(Title,heading,XBrushes.DarkSlateBlue,36,45);
                        canvas.DrawString($"Inventory   /   {document.PageCount}",font,XBrushes.Gray,36,810);
                        y = 75;
                    }
                    var count = Math.Min(110,text.Length);
                    while (count > 1 && canvas!.MeasureString(text[..count],font).Width > 515) count--;
                    if (char.IsHighSurrogate(text[count-1]) && count > 1) count--;
                    canvas!.DrawString(text[..count],font,XBrushes.Black,36,y);
                    text = text[count..];
                    y += 15;
                }
                y += 9;
            }
        }
        finally { canvas?.Dispose(); }
        if (document.PageCount == 0) throw new InvalidDataException("No rows to export.");
        document.Save(output,false);
    }

    private sealed class ReportFont : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new("Inventory.Regular");
        public byte[] GetFont(string faceName)
        {
            using var resource = typeof(ReportTable).Assembly.GetManifestResourceStream("Inventory.Regular.ttf")!;
            using var bytes = new MemoryStream();
            resource.CopyTo(bytes);
            return bytes.ToArray();
        }
    }
}
