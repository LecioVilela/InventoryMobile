using System.Diagnostics;
using System.Text.Json;

namespace InventoryMobile.Services;

internal sealed class SessionExpirationMonitor : ISessionService, IDisposable
{
    private readonly ISessionService _storage;
    private readonly TimeProvider _clock;
    private readonly Func<Task> _showExpiredAsync;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ITimer _timer;
    private ConfirmedSession? _session;
    private string? _storedToken;
    private bool _invalidated;

    public SessionExpirationMonitor(ISessionService storage, TimeProvider clock, Func<Task> showExpiredAsync)
    {
        _storage = storage;
        _clock = clock;
        _showExpiredAsync = showExpiredAsync;
        _timer = clock.CreateTimer(state => _ = CheckAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public async Task StoreAccessTokenAsync(string accessToken)
    {
        await _gate.WaitAsync();
        try
        {
            StopTimer();
            _invalidated = true;
            _storedToken = null;
            await _storage.StoreAccessTokenAsync(accessToken);
            _storedToken = accessToken;
            _invalidated = false;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string?> GetAccessTokenAsync()
    {
        await CheckAsync();
        await _gate.WaitAsync();
        try
        {
            return _invalidated ? null : await _storage.GetAccessTokenAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveAccessTokenAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var removed = await _storage.RemoveAccessTokenAsync();
            StopTimer();
            _invalidated = true;
            _storedToken = null;
            return removed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task TrackAsync(string token)
    {
        await _gate.WaitAsync();
        try
        {
            if (!_invalidated && token == _storedToken)
            {
                _session = new ConfirmedSession(token, ReadExpiration(token));
                var expiry = _session.ExpiresAt;
                if (expiry.HasValue)
                {
                    Schedule(expiry.Value - _clock.GetUtcNow());
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task CheckAsync() => EndIfRejectedOrExpiredAsync(rejectedToken: null);
    public Task RejectAsync(string token) => EndIfRejectedOrExpiredAsync(token);

    private async Task EndIfRejectedOrExpiredAsync(string? rejectedToken)
    {
        await _gate.WaitAsync();
        try
        {
            if (_session is not { } session)
            {
                return;
            }

            if (rejectedToken is not null)
            {
                if (session.Token != rejectedToken)
                {
                    return;
                }
            }
            else
            {
                if (session.ExpiresAt is not { } expiry)
                {
                    return;
                }

                var remaining = expiry - _clock.GetUtcNow();
                if (remaining > TimeSpan.Zero)
                {
                    Schedule(remaining);
                    return;
                }
            }

            StopTimer();
            _invalidated = true;
            _storedToken = null;
            try
            {
                await _storage.RemoveAccessTokenAsync();
            }
            catch (Exception)
            {
                Debug.WriteLine("Unable to remove the expired session from storage.");
            }
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            await _showExpiredAsync();
        }
        catch (Exception)
        {
            Debug.WriteLine("Unable to display the session expiration alert.");
        }
    }

    private void Schedule(TimeSpan remaining)
    {
        // Bound the delay so a device clock correction is picked up even without a resume event.
        var due = remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
        var maximumDelay = TimeSpan.FromHours(1);
        _timer.Change(due < maximumDelay ? due : maximumDelay, Timeout.InfiniteTimeSpan);
    }

    private void StopTimer()
    {
        _session = null;
        _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    private static DateTimeOffset? ReadExpiration(string token)
    {
        // This is only a local timer hint. Login still validates the credential with the API.
        var parts = token.Split('.');
        if (parts.Length != 3 || parts[1].Length is 0 or > 4096)
        {
            return null;
        }

        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight((payload.Length + 3) & ~3, '=');
            using var json = JsonDocument.Parse(Convert.FromBase64String(payload));
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("exp", out var claim)
                && claim.ValueKind == JsonValueKind.Number
                && claim.TryGetInt64(out var epochSeconds)
                ? DateTimeOffset.FromUnixTimeSeconds(epochSeconds)
                : null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    public void Dispose() => _timer.Dispose();

    private sealed record ConfirmedSession(string Token, DateTimeOffset? ExpiresAt);
}
