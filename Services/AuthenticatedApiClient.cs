using Flurl.Http;
using InventoryMobile.Helpers;

namespace InventoryMobile.Services;

public sealed class AuthenticatedApiClient(
    IFlurlClient client,
    ISessionService sessionService,
    ApiSettings apiSettings,
    bool allowAuthenticatedRequests)
{
    public Guid? Workspace { get; private set; }
    public void SelectWorkspace(Guid? owner) => Workspace = owner;

    public async Task<string> QueueKey() => Scope(await sessionService.GetAccessTokenAsync(),Workspace);

    private string Scope(string? access, Guid? workspace)
    {
        // Use the subject only to partition local data. The API authorizes every replay.
        var segment = access?.Split('.').ElementAtOrDefault(1) ?? throw new InvalidOperationException();
        var json = Convert.FromBase64String(segment.Replace('-','+').Replace('_','/').PadRight((segment.Length+3)/4*4,'='));
        using var payload = System.Text.Json.JsonDocument.Parse(json);
        var actor = payload.RootElement.GetProperty("sub").GetGuid();
        return $"inventory.pending.{_baseUri.Host}.{_baseUri.Port}.{actor:N}.{workspace ?? actor:N}";
    }

    private readonly Uri _baseUri = new(apiSettings.BaseUrl, UriKind.Absolute);

    public async Task<IFlurlResponse> SendAsync(
        HttpMethod method,
        string relativePath,
        HttpContent? content = null,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string>? headers = null, string? expectedScope = null)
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

        var workspace = Workspace;
        if (expectedScope != null && expectedScope != Scope(accessToken,workspace))
            throw new InvalidOperationException("Session or workspace changed.");
        var request = client.Request();
        request.Url = destination.AbsoluteUri;
        request.WithAutoRedirect(false).WithOAuthBearerToken(accessToken);
        if (workspace is Guid owner && !relativePath.StartsWith("operations/team", StringComparison.Ordinal)
            && !relativePath.StartsWith("users/", StringComparison.Ordinal) && relativePath != "operations/password")
            request.WithHeader("X-Workspace",owner.ToString());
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
