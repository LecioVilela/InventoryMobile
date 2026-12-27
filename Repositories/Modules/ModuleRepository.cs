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
    private const string PhysicalStockAlerts = "includeUnavailableInLowStock=true";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<ModulePageResponse> ListAsync(InventoryModule module, int page, bool? active, CancellationToken token,
        bool outOfStock = false, string? search = null, bool lowStock = false) =>
        ReadAsync<ModulePageResponse>(PathFor(module) + "?page=" + page.ToString(CultureInfo.InvariantCulture)
            + (active is null ? "" : active.Value ? "&isActive=true" : "&isActive=false")
            + (module == InventoryModule.Stock && outOfStock ? "&outOfStock=true" : "")
            + (module == InventoryModule.Stock && lowStock ? "&lowStock=true&" + PhysicalStockAlerts : "")
            + SearchParameter(module, search, "&"), token);

    private static string SearchParameter(InventoryModule module, string? search, string separator) =>
        module != InventoryModule.Stock && !string.IsNullOrWhiteSpace(search)
            ? separator + "search=" + Uri.EscapeDataString(search.Trim()) : "";

    public Task<ModuleSummaryResponse> GetSummaryAsync(InventoryModule module, CancellationToken token, string? search = null) =>
        ReadAsync<ModuleSummaryResponse>(PathFor(module) + "/summary"
            + (module == InventoryModule.Stock ? "?" + PhysicalStockAlerts : SearchParameter(module, search, "?")), token);

    public Task<IReadOnlyList<RecentMovementResponse>> GetRecentStockMovementsAsync(CancellationToken token) =>
        ReadAsync<IReadOnlyList<RecentMovementResponse>>("stock/recent-movements", token);

    public Task<StockHistoryPage> GetStockHistoryAsync(DateTimeOffset? before, Guid? beforeId, CancellationToken token,
        Guid? productId = null)
    {
        if (before.HasValue != beforeId.HasValue || beforeId == Guid.Empty)
        {
            throw new ArgumentException("Both history cursor values are required.");
        }

        var path = "stock/movements";
        if (before is { } time && beforeId is { } id)
        {
            path += "?before=" + Uri.EscapeDataString(time.ToString("O", CultureInfo.InvariantCulture))
                + "&beforeId=" + id.ToString("D");
        }

        if (productId is Guid selectedProduct)
        {
            path += (before.HasValue ? "&" : "?") + $"productId={selectedProduct:D}";
        }

        return ReadAsync<StockHistoryPage>(path, token);
    }

    public Task<ProductLookupMatch[]> SearchCatalogAsync(string query, string scope, CancellationToken token) =>
        ReadAsync<ProductLookupMatch[]>("products/lookup?query=" + Uri.EscapeDataString(query), token, scope);

    public Task<ModuleItem> GetProductAsync(Guid id, string scope, CancellationToken token) =>
        ReadAsync<ModuleItem>($"products/{id:D}", token, scope);

    public Task SaveAsync(InventoryModule module, ModuleItem? item, ModuleDraft draft, CancellationToken token, string? scope = null) =>
        WriteAsync(item is null ? HttpMethod.Post : HttpMethod.Put,
            item is null ? PathFor(module) : $"{PathFor(module)}/{item.Id:D}", draft, item?.Version, token, scope);

    public Task SetStatusAsync(InventoryModule module, ModuleItem item, CancellationToken token) =>
        WriteAsync(HttpMethod.Patch, $"{PathFor(module)}/{item.Id:D}/status",
            new { isActive = module == InventoryModule.Products ? item.IsBlockedManually : !item.IsActive }, item.Version, token);

    public Task<string> QueueKey() => client.QueueKey();

    public Task Replay(PendingMovement item,string scope) =>
        WriteAsync(HttpMethod.Post,$"stock/{item.ProductId:D}/movements",
            new { item.OperationId,item.Version,item.Operation,item.Amount,item.Reason },null,CancellationToken.None,scope);

    public Task MoveStockAsync(ModuleItem item, Guid operationId, string operation, int amount, CancellationToken token, string? reason = null) =>
        WriteAsync(HttpMethod.Post, $"stock/{item.Id:D}/movements",
            new { operationId, version = item.Version, operation, amount, reason }, null, token);

    private async Task<T> ReadAsync<T>(string path, CancellationToken token, string? scope = null)
    {
        using var response = await client.SendAsync(HttpMethod.Get, path, cancellationToken: token, expectedScope: scope);
        return await response.ResponseMessage.Content.ReadFromJsonAsync<T>(JsonOptions, token)
            ?? throw new InvalidOperationException("The server returned an empty response.");
    }

    private async Task WriteAsync(HttpMethod method, string path, object data, Guid? version, CancellationToken token,string? scope = null)
    {
        using var content = JsonContent.Create(data, options: JsonOptions);
        var headers = version is Guid etag ? new Dictionary<string, string> { ["If-Match"] = $"\"{etag:D}\"" } : null;
        try
        {
            using var response = await client.SendAsync(method, path, content, token, headers, scope);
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

public sealed record StockHistoryPage(IReadOnlyList<StockHistoryItem> Items, DateTimeOffset? NextRecordedAt, Guid? NextId);
public sealed record StockHistoryItem(Guid Id, Guid ProductId, string ProductName, string Operation, int Amount,
    int PreviousQuantity, int Quantity, DateTimeOffset RecordedAt, string? Reason = null, string? Department = null)
{
    public string Details => $"{Operation} · {PreviousQuantity} → {Quantity}"
        + (string.IsNullOrWhiteSpace(Department) ? string.Empty : $" · {Department}")
        + (string.IsNullOrWhiteSpace(Reason) ? string.Empty : $" · {Reason}");
    public string LocalTimeText => RecordedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
}

public sealed record ModuleSummaryResponse(int ActiveCount, int InactiveCount, int OutOfStockCount, int LowStockCount = 0);
public sealed record ModulePageResponse(IReadOnlyList<ModuleItem> Items, int Page, bool HasNextPage);
public sealed record ModuleDraft(string Name, string? Presentation, Guid? CategoryId, int? MinimumQuantity = null,
    Guid? SupplierId = null, string? Barcode = null);
public sealed record ProductLookupMatch(string Name, string Barcode, string? Brand, string? ProviderCategory, string? Source,
    Guid? CategoryId, string? CategoryName, Guid? ExistingProductId, string? PackageSize);
public sealed record ModuleItem(Guid Id, string Name, string? Presentation, Guid? CategoryId, string? CategoryName,
    bool IsActive, Guid Version, int Quantity, bool? IsManuallyBlocked = null, bool IsBlockedByCategory = false,
    int? MinimumQuantity = null, Guid? SupplierId = null, string? SupplierName = null)
{
    public InventoryModule Module { get; init; } = InventoryModule.Suppliers;
    public bool IsStock => Module == InventoryModule.Stock;
    public bool IsCatalog => !IsStock;
    public bool IsBlockedManually => IsManuallyBlocked ?? (!IsActive && !IsBlockedByCategory);
    public bool IsBlocked => IsBlockedManually || IsBlockedByCategory;

    public bool ShowRemovalHelp => IsStock && IsBlocked;
    public string RemovalHelp
    {
        get
        {
            if (!ShowRemovalHelp) return string.Empty;
            var category = string.IsNullOrWhiteSpace(CategoryName) ? "the category" : $"“{CategoryName}”";
            var activate = $"Open Categories → Inactive and tap Activate next to {category}.";
            const string unblock = "Open Products and tap Unblock on this product.";
            if (IsBlockedByCategory && IsBlockedManually) return $"{activate} {unblock}";
            return IsBlockedByCategory ? activate : unblock;
        }
    }

    internal int? ResolveRemovalAmount(int input)
    {
        if (IsBlocked || Quantity <= 0 || input < 0 || input > Quantity)
        {
            return null;
        }

        return input == 0 ? Quantity : input;
    }

    public bool HasStock => Module != InventoryModule.Suppliers;
    public bool IsOutOfStock => HasStock && Quantity == 0;
    public bool IsLowStock => HasStock && IsLowAt(Quantity);
    internal bool IsLowAt(int quantity) => quantity > 0 && quantity <= MinimumQuantity;
    public string StockStatus => !HasStock ? string.Empty
        : IsOutOfStock ? "Out of stock" : IsLowStock ? "Low stock" : "In stock";
    public string StockDetails => MinimumQuantity is int minimum
        ? $"{StockStatus} · {Quantity} on hand · Min {minimum}"
        : $"{StockStatus} · {Quantity} on hand";
    public string Details => string.Join(" · ", new[] { Presentation, CategoryName }.Where(value => !string.IsNullOrEmpty(value)));
    public string Heading => IsStock ? $"{Quantity}× {Name}" : Name;

    public string Status => Module == InventoryModule.Suppliers
        ? (IsActive ? "Active" : "Inactive")
        : IsBlockedByCategory ? "Category inactive"
        : IsBlockedManually ? "Blocked" : "Active";

    public string StatusAction => Module == InventoryModule.Products
        ? (IsBlockedManually ? "Unblock" : "Block")
        : (IsActive ? "Deactivate" : "Activate");
}

public sealed class ModuleWriteException(int? statusCode) : Exception("The operation could not be completed.")
{
    public int? StatusCode { get; } = statusCode;
}
