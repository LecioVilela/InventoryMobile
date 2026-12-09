using System.Text.Json.Serialization;

namespace InventoryMobile.Models.Response;

public sealed record CategoryItem(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("isActive")] bool IsActive);

public sealed record CategoryPageResponse(
    [property: JsonPropertyName("items")] IReadOnlyList<CategoryItem> Items,
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("hasNextPage")] bool HasNextPage);
