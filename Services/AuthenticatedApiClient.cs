using Flurl.Http;
using InventoryMobile.Helpers;

namespace InventoryMobile.Services;

public sealed class AuthenticatedApiClient(
    IFlurlClient client,
    ISessionService sessionService,
    ApiSettings apiSettings,
    bool allowAuthenticatedRequests)
{
    private readonly Uri _baseUri = new(apiSettings.BaseUrl, UriKind.Absolute);

    public async Task<IFlurlResponse> SendAsync(
        HttpMethod method,
        string relativePath,
        HttpContent? content = null,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!allowAuthenticatedRequests)
        {
            throw new InvalidOperationException("Authenticated requests are unavailable in Mock mode.");
        }

        var destination = ResolveDestination(relativePath);
        string? accessToken;
        try
        {
            accessToken = await sessionService.GetAccessTokenAsync().WaitAsync(cancellationToken);
        }
        catch (Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Unable to retrieve the stored session.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("Sign in before making an authenticated request.");
        }

        if (accessToken.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
        {
            throw new InvalidOperationException("The stored access token cannot be used.");
        }

        var request = client.Request();
        request.Url = destination.AbsoluteUri;
        request.WithAutoRedirect(false).WithOAuthBearerToken(accessToken);
        foreach (var header in headers ?? new Dictionary<string, string>())
        {
            request.WithHeader(header.Key, header.Value);
        }

        try
        {
            return await request.SendAsync(method, content, cancellationToken: cancellationToken);
        }
        catch (FlurlHttpException exception) when (
            cancellationToken.IsCancellationRequested && exception.InnerException is OperationCanceledException)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (FlurlHttpException exception) when (exception.StatusCode == 401
            && sessionService is SessionExpirationMonitor monitor)
        {
            await monitor.RejectAsync(accessToken);
            throw;
        }
    }

    private Uri ResolveDestination(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        var queryStart = relativePath.IndexOf('?');
        var path = queryStart < 0 ? relativePath : relativePath[..queryStart];

        if (path.Length == 0 || path.StartsWith('/') || path.Contains('\\')
            || !Uri.TryCreate(relativePath, UriKind.Relative, out var relativeUri)
            || !Uri.TryCreate(_baseUri, relativeUri, out var destination)
            || destination.Scheme != Uri.UriSchemeHttps
            || !string.Equals(destination.IdnHost, _baseUri.IdnHost, StringComparison.OrdinalIgnoreCase)
            || destination.Port != _baseUri.Port
            || destination.UserInfo.Length != 0
            || destination.Fragment.Length != 0
            || !destination.AbsolutePath.StartsWith(_baseUri.AbsolutePath, StringComparison.Ordinal)
            || destination.AbsolutePath.Contains("%2f", StringComparison.OrdinalIgnoreCase)
            || destination.AbsolutePath.Contains("%5c", StringComparison.OrdinalIgnoreCase)
            || destination.AbsolutePath.Contains("%25", StringComparison.Ordinal))
        {
            throw new ArgumentException("Use a relative path within the configured API.", nameof(relativePath));
        }

        return destination;
    }
}
