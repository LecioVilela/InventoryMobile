using System.Text.Json.Serialization;

namespace InventoryMobile.Models.Response;

public sealed record CategorySummaryResponse(
    [property: JsonPropertyName("activeCount")] int ActiveCount,
    [property: JsonPropertyName("inactiveCount")] int InactiveCount);
