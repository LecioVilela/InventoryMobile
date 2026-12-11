using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class StockCardTests
{
    [Test]
    public void InactiveCategoryBlocksRemovalButDoesNotChangeTheManualAction()
    {
        var item = new ModuleItem(Guid.NewGuid(), "Vial", "10 mL", null, "Supplies", false, Guid.NewGuid(), 8,
            IsManuallyBlocked: false, IsBlockedByCategory: true);
        var stock = item with { Module = InventoryModule.Stock };
        var product = item with { Module = InventoryModule.Products };

        Assert.That(stock.Heading, Is.EqualTo("8× Vial"));
        Assert.That(stock.Status, Is.EqualTo("Inactive · Category inactive"));
        Assert.That(stock.NeedsAttention, Is.True);
        Assert.That(stock.ResolveRemovalAmount(1), Is.Null);
        Assert.That(product.StatusAction, Is.EqualTo("Block"));
    }

    [TestCase(true, 10, false, "Active", false)]
    [TestCase(false, 0, false, "Inactive · Out of stock", true)]
    [TestCase(false, 0, true, "Inactive · Out of stock", true)]
    [TestCase(false, 10, true, "Inactive · Blocked", true)]
    public void StockCardsDistinguishPhysicalUnitsFromAvailability(bool active, int quantity, bool blocked, string status, bool warning)
    {
        var item = new ModuleItem(Guid.NewGuid(), "Vial", "10 mL", null, "Supplies", active, Guid.NewGuid(), quantity, blocked)
        {
            Module = InventoryModule.Stock
        };

        Assert.That(item.Heading, Is.EqualTo($"{quantity}× Vial"));
        Assert.That(item.Details, Is.EqualTo("10 mL · Supplies"));
        Assert.That(item.Status, Is.EqualTo(status));
        Assert.That(item.NeedsAttention, Is.EqualTo(warning));
    }

    [TestCase(5, 5)]
    [TestCase(0, 8)]
    [TestCase(8, 8)]
    public void RemoveResolvesPartialAndFullWithdrawals(int input, int expectedAmount)
    {
        var item = new ModuleItem(Guid.NewGuid(), "Vial", null, null, null, true, Guid.NewGuid(), 8, false)
        {
            Module = InventoryModule.Stock
        };

        Assert.That(item.ResolveRemovalAmount(input), Is.EqualTo(expectedAmount));
    }

    [TestCase(-1, false, 8)]
    [TestCase(9, false, 8)]
    [TestCase(0, true, 8)]
    [TestCase(0, false, 0)]
    public void InvalidOrBlockedRemovalDoesNotResolve(int input, bool blocked, int quantity)
    {
        var item = new ModuleItem(Guid.NewGuid(), "Vial", null, null, null, !blocked, Guid.NewGuid(), quantity, blocked)
        {
            Module = InventoryModule.Stock
        };

        Assert.That(item.ResolveRemovalAmount(input), Is.Null);
    }

    [TestCase(InventoryModule.Products, "Inactive · Out of stock", "Block")]
    [TestCase(InventoryModule.Suppliers, "Inactive", "Activate")]
    public void ZeroQuantityDoesNotReplaceTheAdministrativeAction(InventoryModule module, string status, string action)
    {
        var item = new ModuleItem(Guid.NewGuid(), "Record", null, null, null, false, Guid.NewGuid(), 0, false)
        {
            Module = module
        };

        Assert.That(item.Status, Is.EqualTo(status));
        Assert.That(item.StatusAction, Is.EqualTo(action));
    }
}
