#if DEBUG
using InventoryMobile.Models.Request;
using InventoryMobile.Models.Response;

namespace InventoryMobile.Repositories.Login;

internal sealed class FakeLoginRepository : ILoginRepository
{
    private const string DemoUsername = "invdemo";
    private const string DemoEmail = $"{DemoUsername}@example.test";
    private const string DemoPassword = "inv123";
    private const string DemoAccessToken = "inventory-mobile-debug-token";

    public Task<LoginResponse> LoginAsync(LoginRequest loginRequest, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var isAuthenticated = loginRequest is not null
            && string.Equals(loginRequest.Email, DemoEmail, StringComparison.OrdinalIgnoreCase)
            && string.Equals(loginRequest.Password, DemoPassword, StringComparison.Ordinal);

        return Task.FromResult(new LoginResponse
        {
            AccessToken = isAuthenticated ? DemoAccessToken : null
        });
    }
}
#endif
