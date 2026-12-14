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
    public async Task ModuleListFilterLoadsTheRequestedPageAndResetsWhenChanged()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repo = CreateRepository(flurl);
        var state = new ModuleListState(repo, InventoryModule.Products, false, false);
        http.RespondWithJson(new
        {
            items = new[] { new { id = Guid.NewGuid(), name = "Vial", isActive = true, version = Guid.NewGuid(), quantity = 1 } },
            page = 1, hasNextPage = true
        });
        http.RespondWithJson(new { activeCount = 1, inactiveCount = 0, outOfStockCount = 0, lowStockCount = 0 });

        state.SelectFilter("Active");
        await state.LoadAsync(1, CancellationToken.None);
        Assert.That(state.Items.Count, Is.EqualTo(1));
        Assert.That(state.HasMore, Is.True);
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/products")
            .WithQueryParam("isActive", "true");
        state.SelectFilter("Inactive");
        Assert.That(state.Items.Count, Is.Zero);
        Assert.That(state.HasMore, Is.False);
    }

    [Test]
    public async Task ModuleListPreservesRowsWhenSummaryFailsAndReportsFailure()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var state = new ModuleListState(CreateRepository(flurl), InventoryModule.Stock, false, false);
        http.RespondWithJson(new
        {
            items = new[] { new { id = Guid.NewGuid(), name = "Vial", isActive = true, version = Guid.NewGuid(), quantity = 1 } },
            page = 1, hasNextPage = false
        });
        http.RespondWith("", 500);

        await state.LoadAsync(1, CancellationToken.None);

        Assert.That(state.Items.Select(item => item.Name), Is.EqualTo(new[] { "Vial" }));
        Assert.That(state.SummaryFailed, Is.True);
    }

    [Test]
    public async Task ModuleListAppendsPagesWithoutDuplicatingExistingItems()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var state = new ModuleListState(CreateRepository(flurl), InventoryModule.Products, false, false);
        var id = Guid.NewGuid();
        var first = new { id, name = "Vial", isActive = true, version = Guid.NewGuid(), quantity = 1 };
        var second = new { id = Guid.NewGuid(), name = "Gauze", isActive = true, version = Guid.NewGuid(), quantity = 2 };
        http.RespondWithJson(new { items = new[] { first }, page = 1, hasNextPage = true });
        http.RespondWithJson(new { activeCount = 2, inactiveCount = 0, outOfStockCount = 0 });
        http.RespondWithJson(new { items = new[] { first, second }, page = 2, hasNextPage = false });

        await state.LoadAsync(1, CancellationToken.None);
        await state.LoadAsync(2, CancellationToken.None);

        Assert.That(state.Items.Select(item => item.Name), Is.EqualTo(new[] { "Vial", "Gauze" }));
        Assert.That(state.HasMore, Is.False);
        Assert.That(state.Page, Is.EqualTo(2));
    }

    [Test]
    public async Task FailedNewSearchDoesNotLeaveOldResultsOrPagination()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var state = new ModuleListState(CreateRepository(flurl), InventoryModule.Products, false, false);
        http.RespondWithJson(new
        {
            items = new[] { new { id = Guid.NewGuid(), name = "Vial", isActive = true, version = Guid.NewGuid(), quantity = 1 } },
            page = 1, hasNextPage = true
        });
        http.RespondWithJson(new { activeCount = 1, inactiveCount = 0, outOfStockCount = 0, lowStockCount = 0 });
        http.RespondWith("", 500);
        await state.LoadAsync(1, CancellationToken.None);

        state.Search = "Gauze";
        _ = Assert.ThrowsAsync<FlurlHttpException>(() => state.LoadAsync(1, CancellationToken.None));

        Assert.That(state.Items, Is.Empty);
        Assert.That(state.HasMore, Is.False);
        Assert.That(state.Page, Is.Zero);
    }

    [Test]
    public async Task ProductSaveSendsMinimumAndSupplier()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        string? body = null;
        flurl.BeforeCall(async call => body = await call.HttpRequestMessage.Content!.ReadAsStringAsync());
        var repo = CreateRepository(flurl);
        var supplierId = Guid.NewGuid();
        http.RespondWith(status: 201);

        await repo.SaveAsync(InventoryModule.Products, null,
            new ModuleDraft("Vial", null, null, 5, supplierId), CancellationToken.None);

        using var json = JsonDocument.Parse(body!);
        Assert.That(json.RootElement.GetProperty("minimumQuantity").GetInt32(), Is.EqualTo(5));
        Assert.That(json.RootElement.GetProperty("supplierId").GetGuid(), Is.EqualTo(supplierId));
    }

    [Test]
    public async Task LowStockFilterRequestsLowStockPage()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repo = CreateRepository(flurl);
        http.RespondWithJson(new { items = Array.Empty<object>(), page = 2, hasNextPage = false });

        await repo.ListAsync(InventoryModule.Stock, 2, null, CancellationToken.None, lowStock: true);

        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/stock")
            .WithQueryParam("page", "2").WithQueryParam("lowStock", "true")
            .WithQueryParam("includeUnavailableInLowStock", "true").Times(1);
    }

    [Test]
    public async Task DashboardDistinguishesEmptyStockFromRequestFailure()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repo = CreateRepository(flurl);
        var loader = new DashboardLoader(repo);
        http.RespondWithJson(new { activeCount = 0, inactiveCount = 0, outOfStockCount = 0, lowStockCount = 0 });
        http.RespondWith("", 500);

        var empty = await loader.LoadStockAsync(CancellationToken.None);
        var error = await loader.LoadStockAsync(CancellationToken.None);

        Assert.That(empty.Status, Is.EqualTo(DashboardStatus.Empty));
        Assert.That(error.Status, Is.EqualTo(DashboardStatus.Error));
    }

    [Test]
    public async Task DashboardShowsLowStockAndSeparatesEmptyMovementsFromErrors()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var loader = new DashboardLoader(CreateRepository(flurl));
        http.RespondWithJson(new { activeCount = 1, inactiveCount = 0, outOfStockCount = 0, lowStockCount = 1 });
        http.RespondWithJson(Array.Empty<object>());
        http.RespondWith("", 500);

        var stock = await loader.LoadStockAsync(CancellationToken.None);
        var empty = await loader.LoadMovementsAsync(CancellationToken.None);
        var error = await loader.LoadMovementsAsync(CancellationToken.None);

        Assert.That(stock.Status, Is.EqualTo(DashboardStatus.Ready));
        Assert.That(stock.Value!.LowStockCount, Is.EqualTo(1));
        Assert.That(empty.Status, Is.EqualTo(DashboardStatus.Empty));
        Assert.That(error.Status, Is.EqualTo(DashboardStatus.Error));
    }

    [Test]
    public async Task DashboardRequestsPhysicalAlertsAndKeepsBothCounts()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var loader = new DashboardLoader(CreateRepository(flurl));
        http.RespondWithJson(new { activeCount = 0, inactiveCount = 3, outOfStockCount = 1, lowStockCount = 2 });

        var result = await loader.LoadStockAsync(CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(DashboardStatus.Ready));
        Assert.That(result.Value!.LowStockCount, Is.EqualTo(2));
        Assert.That(result.Value.OutOfStockCount, Is.EqualTo(1));
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/stock/summary")
            .WithQueryParam("includeUnavailableInLowStock", "true").Times(1);
    }

    [Test]
    public async Task RetryingStockRecoversWithoutQueryingMovements()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var loader = new DashboardLoader(CreateRepository(flurl));
        http.RespondWith(status: 503);
        http.RespondWithJson(new { outOfStockCount = 2 });
        var failed = await loader.LoadStockAsync(CancellationToken.None);
        var recovered = await loader.LoadStockAsync(CancellationToken.None);

        Assert.That(failed.Status, Is.EqualTo(DashboardStatus.Error));
        Assert.That(recovered.Status, Is.EqualTo(DashboardStatus.Ready));
        Assert.That(recovered.Value!.OutOfStockCount, Is.EqualTo(2));
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/stock/summary").Times(2);
        http.ShouldHaveMadeACall().Times(2);
    }

    [Test]
    public void DashboardCancellationDoesNotBecomeARequestError()
    {
        using var flurl = new FlurlClient();
        using var cancellation = new CancellationTokenSource();
        var loader = new DashboardLoader(CreateRepository(flurl));
        cancellation.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(() => loader.LoadStockAsync(cancellation.Token));
        Assert.ThrowsAsync<OperationCanceledException>(() => loader.LoadMovementsAsync(cancellation.Token));
    }

    [Test]
    public async Task StockHistoryUsesReturnedCursorAndReadsAdjustments()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repo = CreateRepository(flurl);
        var cursorTime = DateTimeOffset.Parse("2026-12-12T12:00:00+00:00");
        var cursorId = Guid.NewGuid();
        http.RespondWithJson(new
        {
            items = new[]
            {
                new { id = Guid.NewGuid(), productId = Guid.NewGuid(), productName = "Vial",
                    operation = "Adjust", amount = 2, previousQuantity = 5, quantity = 2, recordedAt = cursorTime }
            },
            nextRecordedAt = (DateTimeOffset?)null,
            nextId = (Guid?)null
        });

        var page = await repo.GetStockHistoryAsync(cursorTime, cursorId, CancellationToken.None);

        Assert.That(page.Items.Single().Details, Is.EqualTo("Adjust · 5 → 2"));
        Assert.That(page.NextId, Is.Null);
        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/stock/movements")
            .WithQueryParam("before", cursorTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture))
            .WithQueryParam("beforeId", cursorId.ToString("D")).Times(1);
    }

    [Test]
    public async Task ProductSearchPreservesLiteralInputAndPageFilter()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repo = CreateRepository(flurl);
        http.RespondWithJson(new { items = Array.Empty<object>(), page = 2, hasNextPage = false });

        await repo.ListAsync(InventoryModule.Products, 2, true, CancellationToken.None, search: "  50% & tape  ");

        http.ShouldHaveMadeACall().WithUrlPattern("https://localhost:7081/api/products")
            .WithQueryParam("page", "2").WithQueryParam("isActive", "true")
            .WithQueryParam("search", "50% & tape").Times(1);
    }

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

    [Test]
    public async Task HistoryKeepsProductOnFirstAndFollowingPages()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var repository = CreateRepository(flurl);
        var productId = Guid.NewGuid();
        http.RespondWithJson(new { items = Array.Empty<object>() });
        await repository.GetStockHistoryAsync(null, null, CancellationToken.None, productId);
        await repository.GetStockHistoryAsync(DateTimeOffset.UnixEpoch, Guid.NewGuid(), CancellationToken.None, productId);
        http.ShouldHaveMadeACall().WithQueryParam("productId", productId.ToString("D")).Times(2);
    }

    [Test]
    public async Task ConfirmedStatusChangeSurvivesFailedRefresh()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var state = new ModuleListState(CreateRepository(flurl), InventoryModule.Products, false, false);
        var item = new ModuleItem(Guid.NewGuid(), "Tape", null, null, null, true, Guid.NewGuid(), 5);
        state.Items.Add(item);
        http.RespondWith(status: 200).RespondWith(status: 503);
        Assert.That(await state.SetStatusAndReloadAsync(item, CancellationToken.None), Is.False);
        Assert.That(state.Items, Is.Empty);
        http.ShouldHaveMadeACall().WithVerb(HttpMethod.Patch).Times(1);
    }

    [TestCase(InventoryModule.Products)]
    [TestCase(InventoryModule.Suppliers)]
    public async Task SearchIsSharedByListAndSummary(InventoryModule module)
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var state = new ModuleListState(CreateRepository(flurl), module, false, false) { Search = "  50% & tape  " };
        http.RespondWithJson(new { items = Array.Empty<object>(), page = 1, hasNextPage = false })
            .RespondWithJson(new { activeCount = 0, inactiveCount = 0 });
        await state.LoadAsync(1, CancellationToken.None);
        http.ShouldHaveMadeACall().WithQueryParam("search", "50% & tape").Times(2);
    }

    [TestCase("Adjust", 10, "1", 1, MovementOutcome.LowStock)]
    [TestCase("Remove", 10, "9", 1, MovementOutcome.LowStock)]
    [TestCase("Remove", 10, "8", 1, MovementOutcome.Saved)]
    [TestCase("Remove", 10, "9", null, MovementOutcome.Saved)]
    [TestCase("Remove", 10, "10", 1, MovementOutcome.Emptied)]
    [TestCase("Add", 0, "1", 1, MovementOutcome.LowStock)]
    public async Task ConfirmedMovementReportsStockLevel(string operation, int quantity, string input,
        int? minimum, MovementOutcome expected)
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var service = new StockMovementService(CreateRepository(flurl));
        var item = new ModuleItem(Guid.NewGuid(), "CoQ10", null, null, null, quantity > 0,
            Guid.NewGuid(), quantity, false, MinimumQuantity: minimum) { Module = InventoryModule.Stock };
        http.RespondWith(status: 204);

        var result = await service.RecordAsync(item, operation, input, () => throw new AssertionException("Unexpected prompt"),
            () => throw new AssertionException("Unexpected retry"), CancellationToken.None);

        Assert.That(result, Is.EqualTo(expected));
    }

    [Test]
    public async Task ConfirmedRetryReusesMovementAndVersion()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var bodies = new List<string>();
        flurl.BeforeCall(async call => { bodies.Add(await call.HttpRequestMessage.Content!.ReadAsStringAsync()); });
        var service = new StockMovementService(CreateRepository(flurl));
        var item = new ModuleItem(Guid.NewGuid(), "Tape", null, null, null, true, Guid.NewGuid(), 5);
        http.RespondWith(status: 503).RespondWith(status: 204);

        var result = await service.RecordAsync(item, "Remove", "0", () => Task.FromResult(true),
            () => Task.FromResult(true), CancellationToken.None, "  Damaged  ");

        Assert.That(result, Is.EqualTo(MovementOutcome.Emptied));
        Assert.That(bodies, Has.Count.EqualTo(2));
        Assert.That(bodies[1], Is.EqualTo(bodies[0]));
        using var json = JsonDocument.Parse(bodies[0]);
        Assert.That(json.RootElement.GetProperty("operationId").GetGuid(), Is.Not.EqualTo(Guid.Empty));
        Assert.That(json.RootElement.GetProperty("amount").GetInt32(), Is.EqualTo(5));
        Assert.That(json.RootElement.GetProperty("reason").GetString(), Is.EqualTo("Damaged"));
    }

    [TestCase(401, MovementOutcome.Unauthorized)]
    [TestCase(409, MovementOutcome.Rejected)]
    [TestCase(412, MovementOutcome.Changed)]
    public async Task DefinitiveMovementFailureDoesNotRetry(int status, MovementOutcome expected)
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var service = new StockMovementService(CreateRepository(flurl));
        var item = new ModuleItem(Guid.NewGuid(), "Tape", null, null, null, true, Guid.NewGuid(), 5);
        http.RespondWith(status: status);
        var result = await service.RecordAsync(item, "Add", "1", () => throw new AssertionException("Unexpected prompt"),
            () => throw new AssertionException("Unexpected retry"), CancellationToken.None);
        Assert.That(result, Is.EqualTo(expected));
        http.ShouldHaveMadeACall().Times(1);
    }

    [TestCase("Adjust", "0", MovementOutcome.Cancelled)]
    [TestCase("Adjust", "-1", MovementOutcome.InvalidAmount)]
    [TestCase("Add", "0", MovementOutcome.InvalidAmount)]
    [TestCase("Remove", "6", MovementOutcome.InvalidAmount)]
    [TestCase("Remove", "0", MovementOutcome.Cancelled)]
    public async Task InvalidOrCancelledMovementDoesNotSend(string operation, string text, MovementOutcome expected)
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var service = new StockMovementService(CreateRepository(flurl));
        var item = new ModuleItem(Guid.NewGuid(), "Tape", null, null, null, true, Guid.NewGuid(), 5);
        var result = await service.RecordAsync(item, operation, text, () => Task.FromResult(false),
            () => Task.FromResult(false), CancellationToken.None);
        Assert.That(result, Is.EqualTo(expected));
        http.ShouldNotHaveMadeACall();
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
