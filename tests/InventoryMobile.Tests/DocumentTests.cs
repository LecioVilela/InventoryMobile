using InventoryMobile.Repositories.Modules;
using System.Text;

namespace InventoryMobile.Tests;

public class DocumentTests
{
    private static ReportTable Sheet() => new("Stock", ["Name","Minimum"], [["Açúcar, \"Doce\"", "4"],["=2+2","0"]]);

    [TestCase("csv")]
    [TestCase("xlsx")]
    public void ImportHandlesEscapingAndNumbers(string extension)
    {
        var file = Sheet().Export(extension);
        var rows = ReportTable.Import(file, extension);
        Assert.That(rows[0].Name, Is.EqualTo("Açúcar, \"Doce\""));
        Assert.That(rows[0].MinimumQuantity, Is.EqualTo(4));
        Assert.That(rows[1].Name, Is.EqualTo("=2+2"));
        if (extension == "csv") Assert.That(Encoding.UTF8.GetString(file), Does.Contain("'=2+2"));
    }

    [TestCase("Name,Minimum\nTea,1\ntea,2")]
    [TestCase("Name,Minimum\nTea,-1")]
    [TestCase("Name,Minimum\nTea,1.5")]
    [TestCase("Other\nTea")]
    public void InvalidImportIsRejectedBeforeSendingAnyRequests(string content) =>
        Assert.Throws<InvalidDataException>(() => ReportTable.Import(Encoding.UTF8.GetBytes(content), "csv"));

    [Test]
    public void GeneratesPdfAcrossPages()
    {
        var sheet = Sheet();
        for (var n = 0; n < 100; n++) sheet.Rows.Add(["Café", n.ToString()]);
        using var file = new MemoryStream(sheet.Export("pdf"));
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(file, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.That(pdf.PageCount, Is.GreaterThan(1));
    }
}
