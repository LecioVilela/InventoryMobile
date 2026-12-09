namespace InventoryMobile.Services;

public interface ISessionService
{
    Task StoreAccessTokenAsync(string accessToken);
    Task<string?> GetAccessTokenAsync();
    Task<bool> RemoveAccessTokenAsync();
}
