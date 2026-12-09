namespace InventoryMobile.Services;

internal sealed class InMemorySessionService : ISessionService
{
    private string? _accessToken;

    public Task StoreAccessTokenAsync(string accessToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        Interlocked.Exchange(ref _accessToken, accessToken);
        return Task.CompletedTask;
    }

    public Task<string?> GetAccessTokenAsync() =>
        Task.FromResult(Volatile.Read(ref _accessToken));

    public Task<bool> RemoveAccessTokenAsync() =>
        Task.FromResult(Interlocked.Exchange(ref _accessToken, null) is not null);
}
