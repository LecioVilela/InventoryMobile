using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Tests;

public sealed class CatalogSelectionTests
{
    private const string Ssd = "740617344790";
    private const string Creatine = "7899941206465";

    private static ProductLookupMatch Match(string barcode) =>
        new("SSD Kingston NV3", barcode, "Kingston", null, "UPCitemdb", null, null, null, null);

    [Test]
    public void SearchingAgainForgetsTheBarcodeOfThePreviousProduct()
    {
        var selection = new CatalogSelection();
        selection.StartSearch("Kingston", "scope");
        selection.Select(Match(Ssd));

        selection.StartSearch("another product", "scope");

        Assert.That(selection.Barcode, Is.Null);
        Assert.That(selection.Scope, Is.Null);
    }

    [TestCase(Creatine)]
    [TestCase(" 7899941206465 ")]
    [TestCase("0740617344790")]
    [TestCase("96385074")]
    public void ValidBarcodeThatWasNotFoundIsKeptForManualEntry(string query)
    {
        var selection = new CatalogSelection();
        selection.StartSearch(Ssd, "old");
        selection.Select(Match(Ssd));

        selection.StartSearch(query, "scope");
        selection.KeepSearchedBarcode();

        Assert.That(selection.Barcode, Is.EqualTo(query.Trim()));
        Assert.That(selection.Scope, Is.EqualTo("scope"));
    }

    [TestCase("creatina")]
    [TestCase("7899941206466")]
    [TestCase("00000000")]
    [TestCase("123")]
    [TestCase("https://example.test/7899941206465")]
    public void TextThatIsNotAValidBarcodeIsNotKept(string query)
    {
        var selection = new CatalogSelection();
        selection.StartSearch(query, "scope");
        selection.KeepSearchedBarcode();

        Assert.That(selection.Barcode, Is.Null);
        Assert.That(selection.Scope, Is.Null);
    }

    [Test]
    public void ClearRemovesTheBarcode()
    {
        var selection = new CatalogSelection();
        selection.StartSearch(Ssd, "scope");
        selection.Select(Match(Ssd));

        selection.Clear();

        Assert.That(selection.Barcode, Is.Null);
        Assert.That(selection.Scope, Is.Null);
    }
}
