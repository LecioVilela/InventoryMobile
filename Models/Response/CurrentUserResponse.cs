using System.Text.Json.Serialization;

namespace InventoryMobile.Models.Response;

public sealed record CurrentUserResponse([property: JsonPropertyName("userId")] Guid UserId);
