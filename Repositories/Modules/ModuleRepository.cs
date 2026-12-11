using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Flurl.Http;
using InventoryMobile.Services;

namespace InventoryMobile.Repositories.Modules;

public enum InventoryModule
{
    Products,
    Stock,
    Suppliers
}

public sealed class ModuleRepository(AuthenticatedApiClient client)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<ModulePageResponse> ListAsync(InventoryModule module, int page, bool? active, CancellationToken token,
        bool outOfStock = false) =>
        ReadAsync<ModulePageResponse>(PathFor(module) + "?page=" + page.ToString(CultureInfo.InvariantCulture)
            + (active is null ? "" : active.Value ? "&isActive=true" : "&isActive=false")
            + (module == InventoryModule.Stock && outOfStock ? "&outOfStock=true" : ""), token);

    public Task<ModuleSummaryResponse> GetSummaryAsync(InventoryModule module, CancellationToken token) =>
        ReadAsync<ModuleSummaryResponse>(PathFor(module) + "/summary", token);

    public Task<IReadOnlyList<RecentMovementResponse>> GetRecentStockMovementsAsync(CancellationToken token) =>
        ReadAsync<IReadOnlyList<RecentMovementResponse>>("stock/recent-movements", token);

    public Task SaveAsync(InventoryModule module, ModuleItem? item, ModuleDraft draft, CancellationToken token) =>
        WriteAsync(item is null ? HttpMethod.Post : HttpMethod.Put,
            item is null ? PathFor(module) : $"{PathFor(module)}/{item.Id:D}", draft, item?.Version, token);

    public Task SetStatusAsync(InventoryModule module, ModuleItem item, CancellationToken token) =>
        WriteAsync(HttpMethod.Patch, $"{PathFor(module)}/{item.Id:D}/status",
            new { isActive = module == InventoryModule.Products ? item.IsBlockedManually : !item.IsActive }, item.Version, token);

    public Task MoveStockAsync(ModuleItem item, Guid operationId, string operation, int amount, CancellationToken token) =>
        WriteAsync(HttpMethod.Post, $"stock/{item.Id:D}/movements",
            new { operationId, version = item.Version, operation, amount }, null, token);

    private async Task<T> ReadAsync<T>(string path, CancellationToken token)
    {
        using var response = await client.SendAsync(HttpMethod.Get, path, cancellationToken: token);
        return await response.ResponseMessage.Content.ReadFromJsonAsync<T>(JsonOptions, token)
            ?? throw new InvalidOperationException("The server returned an empty response.");
    }

    private async Task WriteAsync(HttpMethod method, string path, object data, Guid? version, CancellationToken token)
    {
        using var content = JsonContent.Create(data, options: JsonOptions);
        var headers = version is Guid etag ? new Dictionary<string, string> { ["If-Match"] = $"\"{etag:D}\"" } : null;
        try
        {
            using var response = await client.SendAsync(method, path, content, token, headers);
        }
        catch (FlurlHttpException exception)
        {
            exception.Call.Response?.Dispose();
            throw new ModuleWriteException(exception.StatusCode);
        }
    }

    private static string PathFor(InventoryModule module) => module switch
    {
        InventoryModule.Products => "products",
        InventoryModule.Stock => "stock",
        InventoryModule.Suppliers => "suppliers",
        _ => throw new ArgumentOutOfRangeException(nameof(module))
    };
}

public sealed record RecentMovementResponse(Guid ProductId, string ProductName, int QuantityChange, DateTimeOffset RecordedAt)
{
    public string QuantityText => QuantityChange.ToString("+0;-0;0", CultureInfo.CurrentCulture);
    public string LocalTimeText => RecordedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
}

public sealed record ModuleSummaryResponse(int ActiveCount, int InactiveCount, int OutOfStockCount);
public sealed record ModulePageResponse(IReadOnlyList<ModuleItem> Items, int Page, bool HasNextPage);
public sealed record ModuleDraft(string Name, string? Presentation, Guid? CategoryId);
public sealed record ModuleItem(Guid Id, string Name, string? Presentation, Guid? CategoryId, string? CategoryName,
    bool IsActive, Guid Version, int Quantity, bool? IsManuallyBlocked = null, bool IsBlockedByCategory = false)
{
    public InventoryModule Module { get; init; } = InventoryModule.Suppliers;
    public bool IsStock => Module == InventoryModule.Stock;
    public bool IsCatalog => !IsStock;
    public bool IsBlockedManually => IsManuallyBlocked ?? (!IsActive && !IsBlockedByCategory);
    public bool IsBlocked => IsBlockedManually || IsBlockedByCategory;

    internal int? ResolveRemovalAmount(int input)
    {
        if (IsBlocked || Quantity <= 0 || input < 0 || input > Quantity)
        {
            return null;
        }

        return input == 0 ? Quantity : input;
    }

    public bool NeedsAttention => IsStock && (IsBlocked || Quantity == 0);
    public string Details => string.Join(" · ", new[] { Presentation, CategoryName }.Where(value => !string.IsNullOrEmpty(value)));
    public string Heading => IsStock ? $"{Quantity}× {Name}" : Name;

    public string Status => Module == InventoryModule.Suppliers
        ? (IsActive ? "Active" : "Inactive")
        : Quantity == 0 ? "Inactive · Out of stock"
        : IsBlockedByCategory ? "Inactive · Category inactive"
        : IsBlockedManually ? "Inactive · Blocked" : "Active";

    public string StatusAction => Module == InventoryModule.Products
        ? (IsBlockedManually ? "Unblock" : "Block")
        : (IsActive ? "Deactivate" : "Activate");
}

public sealed class ModuleWriteException(int? statusCode) : Exception("The operation could not be completed.")
{
    public int? StatusCode { get; } = statusCode;
}
