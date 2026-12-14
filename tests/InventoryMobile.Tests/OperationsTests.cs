using Flurl.Http;
using Flurl.Http.Testing;
using InventoryMobile.Helpers;
using InventoryMobile.Repositories.Modules;
using InventoryMobile.Services;

namespace InventoryMobile.Tests;

public sealed class OperationsTests
{
    [TestCase("Draft","PendingApproval",true)]
    [TestCase("PendingApproval","Approved",true)]
    [TestCase("Approved","Ordered",true)]
    [TestCase("Ordered","Receive",true)]
    [TestCase("PartiallyReceived","Receive",false)]
    [TestCase("Received",null,false)]
    [TestCase("Cancelled",null,false)]
    public void PurchaseTransitionsMatchServer(string state, string? next, bool canCancel)
    {
        var order = new PurchaseLine { State = state, Requested = 7, Received = 3 };
        Assert.That(order.Next, Is.EqualTo(next));
        Assert.That(order.CanCancel, Is.EqualTo(canCancel));
        Assert.That(order.CanReceive(4), Is.EqualTo(next == "Receive"));
        Assert.That(order.CanReceive(5), Is.False);
        Assert.That(order.CanReceive(0), Is.False);
    }

    [Test]
    public async Task SuppliesCanBeLocatedByEscapedBarcodeOnLaterPage()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repository = new OperationsRepository(new AuthenticatedApiClient(flurl, new Session(),
            new ApiSettings("https://localhost:7081/api/", "test"), true));
        http.RespondWithJson(new[] { new { name = "Tape", supply = true, suggested = 12 } });
        var result = await repository.ItemsAsync(2, true, " A&B ", CancellationToken.None);
        Assert.That(result.Single().Suggested, Is.EqualTo(12));
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/operations/items")
            .WithQueryParam("page", "2").WithQueryParam("supply", "true").WithQueryParam("search", "A&B");
    }

    [Test]
    public async Task WritesUseCorrectVersionAndPreserveMovementContext()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var requests = new List<System.Text.Json.JsonElement>();
        flurl.BeforeCall(async call =>
        {
            requests.Add(System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
                await call.HttpRequestMessage.Content!.ReadAsStringAsync()));
        });
        var repository = new OperationsRepository(new AuthenticatedApiClient(flurl, new Session(),
            new ApiSettings("https://localhost:7081/api/", "test"), true));
        var item = new ManagedItem { Id = Guid.NewGuid(), Version = Guid.NewGuid(), PolicyVersion = Guid.NewGuid(),
            Cost = 1.25m, Supply = true };
        var operation = Guid.NewGuid();
        var order = new PurchaseLine { Id = Guid.NewGuid(), Version = Guid.NewGuid(), Requested = 12, State = "Ordered" };
        http.RespondWith(status: 200);
        await repository.SavePolicyAsync(item, default);
        await repository.ConsumeAsync(item, operation, 1, "Assembly", "Fabrication", default);
        await repository.ChangeAsync(order, operation, "Receive", 4, default);
        await repository.ChangeAsync(order, operation, "Receive", 4, default);

        Assert.That(requests[0].GetProperty("version").GetGuid(), Is.EqualTo(item.PolicyVersion));
        Assert.That(requests[0].GetProperty("cost").GetDecimal(), Is.EqualTo(1.25m));
        Assert.That(requests[1].GetProperty("version").GetGuid(), Is.EqualTo(item.Version));
        Assert.That(requests[1].GetProperty("reason").GetString(), Is.EqualTo("Assembly"));
        Assert.That(requests[1].GetProperty("department").GetString(), Is.EqualTo("Fabrication"));
        Assert.That(requests[2].GetProperty("version").GetGuid(), Is.EqualTo(order.Version));
        Assert.That(requests[2].GetProperty("quantity").GetInt32(), Is.EqualTo(4));
        Assert.That(requests[2].GetRawText(), Is.EqualTo(requests[3].GetRawText()));
    }

    [Test]
    public void HistoryIncludesDepartmentAndReason()
    {
        var movement = new StockHistoryItem(Guid.NewGuid(), Guid.NewGuid(), "Tape", "Remove", 2, 10, 8,
            DateTimeOffset.UtcNow, "Assembly", "Fabrication");
        Assert.That(movement.Details, Does.Contain("Fabrication").And.Contain("Assembly"));
    }

    [Test]
    public async Task ReplenishmentGroupsDifferentPagesBySupplierAndCurrency()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repository = new OperationsRepository(new AuthenticatedApiClient(flurl, new Session(),
            new ApiSettings("https://localhost:7081/api/", "test"), true));
        var supplier = Guid.NewGuid();
        var sample = new ManagedItem { Id = Guid.NewGuid(), SupplierId = supplier, PolicyVersion = Guid.NewGuid(),
            Currency = "BRL", Cost = 1.5m, Suggested = 2 };
        var page = Enumerable.Range(0, 50).Select(_ => sample with { Id = Guid.NewGuid() }).ToArray();
        http.RespondWithJson(page);
        http.RespondWithJson(new[] { sample, page[5], sample with { Id = Guid.NewGuid(), Currency = "USD" },
            sample with { Id = Guid.NewGuid(), SupplierId = null }, sample with { Id = Guid.NewGuid(), Suggested = 0 } });

        var result = await repository.SuggestionsAsync(false, null, default);

        Assert.That(result.Select(group => group.Length), Is.EquivalentTo(new[] { 51, 1 }));
        http.ShouldHaveMadeACall().WithQueryParam("page", "2").Times(1);
    }

    [Test]
    public async Task HomeOverviewUsesConfiguredWindowAndAcceptsAnEmptyValuation()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repository = new OperationsRepository(new AuthenticatedApiClient(flurl, new Session(),
            new ApiSettings("https://localhost:7081/api/", "test"), true));
        http.RespondWithJson(new { products = 2, supplies = 1, expired = 0, expiring = 1, pending = 0,
            money = Array.Empty<object>(), unpriced = 2 });
        var overview = await repository.OverviewAsync(30, default);
        Assert.That(overview.Products, Is.EqualTo(2));
        Assert.That(overview.Money, Is.Empty);
        Assert.That(overview.Unpriced, Is.EqualTo(2));
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/operations/summary")
            .WithQueryParam("days", "30").Times(1);
    }

    private sealed class Session : ISessionService
    {
        public Task<string?> GetAccessTokenAsync() => Task.FromResult<string?>("test");
        public Task StoreAccessTokenAsync(string accessToken) => throw new NotSupportedException();
        public Task<bool> RemoveAccessTokenAsync() => throw new NotSupportedException();
    }
}
