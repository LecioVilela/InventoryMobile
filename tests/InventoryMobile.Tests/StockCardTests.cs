using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class StockCardTests
{
    [Test]
    public void InactiveCategoryBlocksRemovalButDoesNotChangeTheManualAction()
    {
        var item = new ModuleItem(Guid.NewGuid(), "Vial", "10 mL", null, "Supplies", false, Guid.NewGuid(), 8,
            IsManuallyBlocked: false, IsBlockedByCategory: true, MinimumQuantity: 8);
        var stock = item with { Module = InventoryModule.Stock };
        var product = item with { Module = InventoryModule.Products };

        Assert.That(stock.Heading, Is.EqualTo("8× Vial"));
        Assert.That(stock.Status, Is.EqualTo("Category inactive"));
        Assert.That(stock.IsBlocked, Is.True);
        Assert.That(stock.IsLowStock, Is.True);
        Assert.That(stock.ShowRemovalHelp, Is.True);
        Assert.That(stock.RemovalHelp, Does.Contain("Categories → Inactive").And.Contain("Activate").And.Contain("Supplies"));
        Assert.That(product.ShowRemovalHelp, Is.False);
        Assert.That(stock.ResolveRemovalAmount(1), Is.Null);
        Assert.That(product.StatusAction, Is.EqualTo("Block"));
    }

    [TestCase(true, 10, false, "Active", false)]
    [TestCase(false, 0, false, "Active", true)]
    [TestCase(false, 0, true, "Blocked", true)]
    [TestCase(false, 10, true, "Blocked", true)]
    public void StockCardsDistinguishPhysicalUnitsFromAvailability(bool active, int quantity, bool blocked, string status, bool warning)
    {
        var item = new ModuleItem(Guid.NewGuid(), "Vial", "10 mL", null, "Supplies", active, Guid.NewGuid(), quantity, blocked)
        {
            Module = InventoryModule.Stock
        };

        Assert.That(item.Heading, Is.EqualTo($"{quantity}× Vial"));
        Assert.That(item.Details, Is.EqualTo("10 mL · Supplies"));
        Assert.That(item.Status, Is.EqualTo(status));
        Assert.That(item.IsOutOfStock || item.IsBlocked, Is.EqualTo(warning));
    }

    [TestCase(0, 1, false, "Out of stock", false)]
    [TestCase(1, 1, false, "Low stock", true)]
    [TestCase(1, 3, false, "Low stock", true)]
    [TestCase(2, 1, false, "In stock", false)]
    [TestCase(1, null, false, "In stock", false)]
    [TestCase(1, 0, false, "In stock", false)]
    [TestCase(1, 1, true, "Low stock", true)]
    public void ProductAndStockShowPhysicalStockSeparately(int quantity, int? minimum, bool blocked,
        string expected, bool low)
    {
        var item = new ModuleItem(Guid.NewGuid(), "CoQ10", null, null, null, !blocked && quantity > 0,
            Guid.NewGuid(), quantity, blocked, MinimumQuantity: minimum);
        foreach (var module in new[] { InventoryModule.Stock, InventoryModule.Products })
        {
            var card = item with { Module = module };
            Assert.That(card.StockStatus, Is.EqualTo(expected));
            Assert.That(card.IsLowStock, Is.EqualTo(low));
            Assert.That(card.IsOutOfStock, Is.EqualTo(quantity == 0));
        }
        Assert.That(item.StockStatus, Is.Empty);
    }

    [TestCase(false, false, false)]
    [TestCase(true, false, true)]
    [TestCase(false, true, true)]
    [TestCase(true, true, true)]
    public void RemovalGuidanceMatchesRestrictionsAtMinimum(bool manual, bool category, bool blocked)
    {
        var item = new ModuleItem(Guid.NewGuid(), "CoQ10", null, null, null, !blocked, Guid.NewGuid(),
            1, manual, category, MinimumQuantity: 1) { Module = InventoryModule.Stock };
        Assert.That(item.ShowRemovalHelp, Is.EqualTo(blocked));
        Assert.That(item.RemovalHelp.Contains("Unblock"), Is.EqualTo(manual));
        Assert.That(item.RemovalHelp.Contains("Activate"), Is.EqualTo(category));
        Assert.That(item.ResolveRemovalAmount(1), Is.EqualTo(blocked ? (int?)null : 1));
        Assert.That(item.IsLowStock, Is.True);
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

    [TestCase(InventoryModule.Products, "Active", "Block")]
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
