using InventoryMobile.Helpers;
using Microsoft.Maui.Storage;

namespace InventoryMobile.Services;

public sealed class SessionService(ISecureStorage secureStorage, ApiSettings apiSettings) : ISessionService
{
    public async Task StoreAccessTokenAsync(string accessToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);

        await secureStorage.SetAsync(apiSettings.AccessTokenStorageKey, accessToken);
        var storedToken = await GetAccessTokenAsync();
        if (!string.Equals(storedToken, accessToken, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Unable to confirm that the access token was saved.");
        }
    }

    public Task<string?> GetAccessTokenAsync() =>
        secureStorage.GetAsync(apiSettings.AccessTokenStorageKey);

    public Task<bool> RemoveAccessTokenAsync() =>
        Task.Run(() => secureStorage.Remove(apiSettings.AccessTokenStorageKey));
}
