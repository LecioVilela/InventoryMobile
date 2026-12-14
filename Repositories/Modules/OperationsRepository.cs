using System.Net.Http.Json;
using InventoryMobile.Services;

namespace InventoryMobile.Repositories.Modules;

public sealed record ManagedItem
{
    public Guid Id { get; init; }
    public Guid Version { get; init; }
    public Guid PolicyVersion { get; init; }
    public Guid? SupplierId { get; init; }
    public string Name { get; init; } = "";
    public bool Supply { get; init; }
    public string? Sku { get; init; }
    public string? Barcode { get; init; }
    public string? Location { get; init; }
    public string Unit { get; init; } = "unit";
    public int Quantity { get; init; }
    public int? MinimumQuantity { get; init; }
    public int Maximum { get; init; }
    public int Safety { get; init; }
    public int LeadDays { get; init; }
    public int MinimumOrder { get; init; }
    public string Currency { get; init; } = "BRL";
    public decimal? Cost { get; init; }
    public decimal? LastPrice { get; init; }
    public decimal Daily { get; init; }
    public decimal? Turnover { get; init; }
    public decimal Forecast { get; init; }
    public long Pending { get; init; }
    public long Suggested { get; init; }
}

public sealed record SupplierDetails(Guid Version, string? LegalName = null, string? TaxNumber = null,
    string? Phone = null, string? Email = null, string? Address = null, string? Contact = null,
    string? Terms = null, int LeadDays = 0, int Rating = 0, string? Notes = null);

public sealed record PurchaseRow(PurchaseLine Order, string Product, string Supplier);

public sealed record PurchaseLine
{
    public Guid Id { get; init; }
    public Guid GroupId { get; init; }
    public Guid Version { get; init; }
    public string State { get; init; } = "";
    public string Currency { get; init; } = "";
    public int Requested { get; init; }
    public int Received { get; init; }
    public decimal Total { get; init; }
    public DateOnly? Expected { get; init; }
    public string? Notes { get; init; }
    public bool CanCancel => State is "Draft" or "PendingApproval" or "Approved" or "Ordered";
    public string? Next => State switch
    {
        "Draft" => "PendingApproval",
        "PendingApproval" => "Approved",
        "Approved" => "Ordered",
        "Ordered" or "PartiallyReceived" => "Receive",
        _ => null
    };
    public bool CanReceive(int amount) => Next == "Receive" && amount > 0 && amount <= Requested - Received;
}

public sealed record OrderLineInput(Guid ProductId, int Quantity, decimal Price, decimal Freight, decimal Discount);
public sealed record OrderInput(Guid OperationId, Guid SupplierId, DateOnly? Expected, string? Notes, OrderLineInput[] Lines);

public sealed record InventoryFinancials(string Currency, decimal Value, decimal Supplies, decimal Purchases,
    decimal Losses, decimal Consumption);

public sealed record InventoryOverview(int Products, int Supplies, int Expired, int Expiring, int Pending,
    InventoryFinancials[] Money, int Unpriced);

public sealed record InventoryHit(Guid Id, string Name, string Kind, int Quantity);

public sealed class OperationsRepository(AuthenticatedApiClient client)
{
    public Task<InventoryOverview> OverviewAsync(int days, CancellationToken token) =>
        ReadAsync<InventoryOverview>($"operations/summary?days={days}", token);

    public Task<InventoryHit[]> SearchAsync(string term, CancellationToken token) =>
        ReadAsync<InventoryHit[]>("operations/search?term=" + Uri.EscapeDataString(term.Trim()), token);

    public Task<ManagedItem[]> ItemsAsync(int page, bool supplies, string? search, CancellationToken token) =>
        ReadAsync<ManagedItem[]>($"operations/items?page={page}" + (supplies ? "&supply=true" : "")
            + (string.IsNullOrWhiteSpace(search) ? "" : "&search=" + Uri.EscapeDataString(search.Trim())), token);

    public async Task<ManagedItem[][]> SuggestionsAsync(bool supplies, string? search, CancellationToken token)
    {
        var eligible = new Dictionary<Guid, ManagedItem>();
        for (int page = 1; ; page++)
        {
            var rows = await ItemsAsync(page, supplies, search, token);
            foreach (var item in rows)
            {
                if (item.SupplierId.HasValue && item.Suggested is > 0 and <= int.MaxValue
                    && item.Cost.HasValue && item.PolicyVersion != Guid.Empty)
                    eligible[item.Id] = item;
            }
            if (rows.Length < 50) break;
        }
        return eligible.Values.GroupBy(i => (i.SupplierId, i.Currency))
            .SelectMany(g => g.Chunk(100)).ToArray();
    }

    public Task<PurchaseRow[]> OrdersAsync(int page, CancellationToken token) =>
        ReadAsync<PurchaseRow[]>($"operations/purchases?page={page}", token);

    public Task<SupplierDetails> SupplierAsync(Guid id, CancellationToken token) =>
        ReadAsync<SupplierDetails>($"operations/suppliers/{id}", token);

    public Task SaveSupplierAsync(Guid id, SupplierDetails profile, CancellationToken token) =>
        SendAsync(HttpMethod.Put, $"operations/suppliers/{id}", profile, token);

    public Task SavePolicyAsync(ManagedItem item, CancellationToken token) =>
        SendAsync(HttpMethod.Put, $"operations/items/{item.Id}", new
        {
            version = item.PolicyVersion, item.Supply, item.Sku, item.Barcode, item.Location, item.Unit,
            item.Maximum, item.Safety, item.LeadDays, item.MinimumOrder, item.Cost, item.Currency
        }, token);

    public Task CreateAsync(OrderInput order, CancellationToken token) =>
        SendAsync(HttpMethod.Post, "operations/purchases", order, token);

    public Task ChangeAsync(PurchaseLine line, Guid operationId, string state, int quantity, CancellationToken token) =>
        SendAsync(HttpMethod.Post, $"operations/purchases/{line.Id}", new { line.Version, operationId, state, quantity }, token);

    public Task ConsumeAsync(ManagedItem item, Guid operationId, int amount, string reason, string department, CancellationToken token) =>
        SendAsync(HttpMethod.Post, $"stock/{item.Id}/movements",
            new { item.Version, operationId, operation = "Remove", amount, reason, department }, token);

    public Task<ModuleItem> ProductAsync(Guid id, CancellationToken token) =>
        ReadAsync<ModuleItem>($"products/{id}", token);

    private async Task<T> ReadAsync<T>(string path, CancellationToken token)
    {
        using var response = await client.SendAsync(HttpMethod.Get, path, cancellationToken: token);
        return await response.ResponseMessage.Content.ReadFromJsonAsync<T>(cancellationToken: token)
            ?? throw new InvalidOperationException("No content.");
    }

    private async Task SendAsync(HttpMethod method, string path, object data, CancellationToken token)
    {
        using var content = JsonContent.Create(data);
        using var response = await client.SendAsync(method, path, content, token);
    }
}
