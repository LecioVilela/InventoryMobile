using System.Text.Json;
using Flurl.Http;
using Flurl.Http.Testing;
using InventoryMobile.Helpers;
using InventoryMobile.Services;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class SessionExpirationTests
{
    private readonly TestClock _clock = new();
    private readonly Storage _storage = new();
    private SessionExpirationMonitor _monitor = null!;
    private int _alerts;

    [SetUp]
    public void Setup()
    {
        _clock.Now = DateTimeOffset.Parse("2026-12-11T12:00:00Z");
        _storage.Token = null;
        _storage.FailRemoval = false;
        _storage.Removal = Task.CompletedTask;
        _alerts = 0;
        _monitor = new SessionExpirationMonitor(_storage, _clock, () =>
        {
            _alerts++;
            return Task.CompletedTask;
        });
    }

    [TearDown]
    public void Cleanup() => _monitor.Dispose();

    [Test]
    public async Task DeadlineClearsSessionAndAlertsOnlyOnce()
    {
        var token = CreateToken(_clock.Now.AddHours(1));
        await _monitor.StoreAccessTokenAsync(token);
        await _monitor.TrackAsync(token);
        Assert.That(_clock.Timer.Due, Is.EqualTo(TimeSpan.FromHours(1)));

        _clock.Now = _clock.Now.AddMinutes(59);
        await _monitor.CheckAsync();
        Assert.That(_alerts, Is.Zero);
        Assert.That(await _monitor.GetAccessTokenAsync(), Is.EqualTo(token));

        _clock.Now = _clock.Now.AddMinutes(1);
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _storage.Removal = cleanup.Task;
        var first = _monitor.CheckAsync();
        var concurrent = Task.WhenAll(_monitor.RejectAsync(token), _monitor.CheckAsync());
        Assert.That(_alerts, Is.Zero);
        cleanup.SetResult();
        await Task.WhenAll(first, concurrent);
        Assert.That(_alerts, Is.EqualTo(1));
        Assert.That(await _monitor.GetAccessTokenAsync(), Is.Null);
        Assert.That(_storage.Token, Is.Null);
    }

    [Test]
    public async Task ScheduledCallbackExpiresSessionWithoutAnHttpRequest()
    {
        var token = CreateToken(_clock.Now.AddHours(1));
        await _monitor.StoreAccessTokenAsync(token);
        await _monitor.TrackAsync(token);
        _clock.Now = _clock.Now.AddHours(1);

        _clock.Timer.Fire();

        Assert.That(_alerts, Is.EqualTo(1));
        Assert.That(_storage.Token, Is.Null);
    }

    [Test]
    public async Task DelayedRejectionFromOldRequestPreservesNewSession()
    {
        var oldToken = CreateToken(_clock.Now.AddMinutes(10));
        var newToken = CreateToken(_clock.Now.AddHours(1));
        await _monitor.StoreAccessTokenAsync(oldToken);
        await _monitor.TrackAsync(oldToken);
        await _monitor.StoreAccessTokenAsync(newToken);
        await _monitor.TrackAsync(newToken);

        await _monitor.RejectAsync(oldToken);

        Assert.That(_alerts, Is.Zero);
        Assert.That(await _monitor.GetAccessTokenAsync(), Is.EqualTo(newToken));
    }

    [Test]
    public async Task ManualSignOutNeverShowsExpiration()
    {
        var token = CreateToken(_clock.Now.AddHours(1));
        await _monitor.StoreAccessTokenAsync(token);
        await _monitor.TrackAsync(token);
        await _monitor.RemoveAccessTokenAsync();
        _clock.Now = _clock.Now.AddHours(1);
        await _monitor.CheckAsync();

        Assert.That(_alerts, Is.Zero);
    }

    [Test]
    public async Task StorageFailureStillInvalidatesTokenInMemory()
    {
        var token = CreateToken(_clock.Now.AddHours(1));
        await _monitor.StoreAccessTokenAsync(token);
        await _monitor.TrackAsync(token);
        _storage.FailRemoval = true;

        await _monitor.RejectAsync(token);

        Assert.That(_alerts, Is.EqualTo(1));
        Assert.That(await _monitor.GetAccessTokenAsync(), Is.Null);
    }

    [Test]
    public async Task Protected401InvalidatesSessionAndDoesNotReplayWrite()
    {
        using var http = new HttpTest();
        using var flurl = new FlurlClient();
        var token = CreateToken(_clock.Now.AddHours(1));
        await _monitor.StoreAccessTokenAsync(token);
        await _monitor.TrackAsync(token);

        http.RespondWith(status: 401);
        var client = new AuthenticatedApiClient(flurl, _monitor, new ApiSettings("https://localhost:7081/api/", "test"), true);

        _ = Assert.ThrowsAsync<FlurlHttpException>(() => client.SendAsync(HttpMethod.Post, "stock/test/movements"));
        http.ShouldHaveMadeACall().WithVerb(HttpMethod.Post).Times(1);
        Assert.That(_alerts, Is.EqualTo(1));
        Assert.That(await _monitor.GetAccessTokenAsync(), Is.Null);
    }

    private static string CreateToken(DateTimeOffset expiration)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { exp = expiration.ToUnixTimeSeconds() });
        return "header." + Convert.ToBase64String(payload).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".signature";
    }

    private sealed class Storage : ISessionService
    {
        public string? Token { get; set; }
        public bool FailRemoval { get; set; }
        public Task Removal { get; set; } = Task.CompletedTask;

        public Task StoreAccessTokenAsync(string accessToken)
        {
            Token = accessToken;
            return Task.CompletedTask;
        }

        public Task<string?> GetAccessTokenAsync() => Task.FromResult(Token);
        public async Task<bool> RemoveAccessTokenAsync()
        {
            await Removal;
            if (FailRemoval)
            {
                throw new InvalidOperationException();
            }

            Token = null;
            return true;
        }
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public TestTimer Timer { get; private set; } = null!;
        public override DateTimeOffset GetUtcNow() => Now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            Timer = new TestTimer(callback, state, dueTime);
    }

    private sealed class TestTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
    {
        public TimeSpan Due { get; private set; } = dueTime;
        public bool Change(TimeSpan due, TimeSpan period)
        {
            Due = due;
            return true;
        }

        public void Fire() => callback(state);
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
