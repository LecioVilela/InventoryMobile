using System.Text.Json;
using Flurl.Http;
using Flurl.Http.Testing;
using InventoryMobile.Helpers;
using InventoryMobile.Repositories.Modules;
using InventoryMobile.Services;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class ModuleHomeDataTests
{
    [Test]
    public async Task ReadsZeroBalanceSummaryAndRequestsSecondPageOfZeroBalances()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repo = CreateRepository(flurl);
        http.RespondWithJson(new { activeCount = 4, inactiveCount = 22, outOfStockCount = 21 });
        http.RespondWithJson(new { items = Array.Empty<object>(), page = 2, hasNextPage = false });

        var summary = await repo.GetSummaryAsync(InventoryModule.Stock, CancellationToken.None);
        var page = await repo.ListAsync(InventoryModule.Stock, 2, null, CancellationToken.None, outOfStock: true);

        Assert.That(summary.OutOfStockCount, Is.EqualTo(21));
        Assert.That(page.Page, Is.EqualTo(2));
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/stock/summary").Times(1);
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/stock")
            .WithQueryParam("page", "2").WithQueryParam("outOfStock", "true").Times(1);
    }

    [Test]
    public async Task ReadsRecentMovementsWithSignedQuantities()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repo = CreateRepository(flurl);
        http.RespondWithJson(new[]
        {
            new { productId = Guid.NewGuid(), productName = "Vial", quantityChange = -3, recordedAt = DateTimeOffset.UtcNow },
            new { productId = Guid.NewGuid(), productName = "Case", quantityChange = 20, recordedAt = DateTimeOffset.UtcNow }
        });

        var history = await repo.GetRecentStockMovementsAsync(CancellationToken.None);

        Assert.That(history.Select(item => item.ProductName), Is.EqualTo(new[] { "Vial", "Case" }));
        Assert.That(history.Select(item => item.QuantityText), Is.EqualTo(new[] { "-3", "+20" }));
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/stock/recent-movements").Times(1);
    }

    [TestCase(3, 3)]
    [TestCase(0, 10)]
    public async Task SendsRemovalWithResolvedAmountAndCurrentCardVersion(int input, int expectedAmount)
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        string? requestBody = null;
        flurl.BeforeCall(async call =>
        {
            requestBody = await call.HttpRequestMessage.Content!.ReadAsStringAsync();
        });
        var repo = CreateRepository(flurl);
        var item = new ModuleItem(Guid.NewGuid(), "Creatine", null, null, null, true, Guid.NewGuid(), 10, false);
        var operationId = Guid.NewGuid();
        http.RespondWith(status: 204);

        var amount = item.ResolveRemovalAmount(input);
        Assert.That(amount, Is.EqualTo(expectedAmount));
        await repo.MoveStockAsync(item, operationId, "Remove", amount!.Value, CancellationToken.None);

        http.ShouldHaveMadeACall().WithVerb(HttpMethod.Post)
            .WithUrlPattern($"https://localhost:7081/api/stock/{item.Id:D}/movements")
            .Times(1);
        using var json = JsonDocument.Parse(requestBody!);
        Assert.That(json.RootElement.GetProperty("operationId").GetGuid(), Is.EqualTo(operationId));
        Assert.That(json.RootElement.GetProperty("version").GetGuid(), Is.EqualTo(item.Version));
        Assert.That(json.RootElement.GetProperty("operation").GetString(), Is.EqualTo("Remove"));
        Assert.That(json.RootElement.GetProperty("amount").GetInt32(), Is.EqualTo(expectedAmount));
    }

    private static ModuleRepository CreateRepository(IFlurlClient flurl) =>
        new(new AuthenticatedApiClient(flurl, new FakeSession(), new ApiSettings("https://localhost:7081/api/", "test"), true));

    private sealed class FakeSession : ISessionService
    {
        public Task<string?> GetAccessTokenAsync() => Task.FromResult<string?>("test-token");
        public Task StoreAccessTokenAsync(string accessToken) => throw new NotSupportedException();
        public Task<bool> RemoveAccessTokenAsync() => throw new NotSupportedException();
    }
}
