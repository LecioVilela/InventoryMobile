using InventoryMobile.Services;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class SignOutViewModelTests
{
    private FakeSession _session = null!;
    private FakeHost _host = null!;
    private SignOutViewModel _viewModel = null!;

    [SetUp]
    public void SetUp()
    {
        _session = new FakeSession();
        _host = new FakeHost();
        _viewModel = new SignOutViewModel(_session, _host);
    }

    [Test]
    public async Task SignOutAsync_Confirmed_RemovesTokenThenGoesToLogin()
    {
        await _viewModel.SignOutCommand.ExecuteAsync(null);

        Assert.That(_session.RemoveCalls, Is.EqualTo(1));
        Assert.That(_host.LoginCalls, Is.EqualTo(1));
        Assert.That(_host.Alerts, Is.Empty);
        Assert.That(_host.Confirms, Is.EqualTo(new[]
        {
            ("Sign out", "Are you sure you want to sign out?", "Sign out", "Cancel")
        }));
    }

    [Test]
    public async Task SignOutAsync_Cancelled_KeepsSessionAndStaysPut()
    {
        _host.ConfirmAnswer = false;

        await _viewModel.SignOutCommand.ExecuteAsync(null);

        Assert.That(_session.RemoveCalls, Is.Zero);
        Assert.That(_host.LoginCalls, Is.Zero);
        Assert.That(_viewModel.IsBusy, Is.False);
    }

    [Test]
    public async Task SignOutAsync_RemoveThrows_ShowsErrorAndDoesNotNavigate()
    {
        _session.Throw = true;

        await _viewModel.SignOutCommand.ExecuteAsync(null);

        Assert.That(_host.Alerts, Is.EqualTo(new[]
        {
            ("Sign out", "Unable to sign out. Please try again.", "OK")
        }));
        Assert.That(_host.LoginCalls, Is.Zero);
        Assert.That(_viewModel.IsBusy, Is.False);
    }

    [Test]
    public async Task SignOutAsync_NoStoredToken_StillGoesToLogin()
    {
        _session.RemoveResult = false;

        await _viewModel.SignOutCommand.ExecuteAsync(null);

        Assert.That(_host.LoginCalls, Is.EqualTo(1));
    }

    [Test]
    public async Task SignOutAsync_WhileRunning_SecondCallIgnored()
    {
        var gate = new TaskCompletionSource<bool>();
        _host.ConfirmGate = gate.Task;

        var first = _viewModel.SignOutCommand.ExecuteAsync(null);
        await _viewModel.SignOutCommand.ExecuteAsync(null);
        gate.SetResult(true);
        await first;

        Assert.That(_session.RemoveCalls, Is.EqualTo(1));
        Assert.That(_host.LoginCalls, Is.EqualTo(1));
    }

    private sealed class FakeSession : ISessionService
    {
        public int RemoveCalls { get; private set; }
        public bool RemoveResult { get; set; } = true;
        public bool Throw { get; set; }

        public Task StoreAccessTokenAsync(string accessToken) => Task.CompletedTask;
        public Task<string?> GetAccessTokenAsync() => Task.FromResult<string?>(null);

        public Task<bool> RemoveAccessTokenAsync()
        {
            RemoveCalls++;
            return Throw ? throw new InvalidOperationException("boom") : Task.FromResult(RemoveResult);
        }
    }

    private sealed class FakeHost : IShellHost
    {
        public bool ConfirmAnswer { get; set; } = true;
        public Task<bool>? ConfirmGate { get; set; }
        public int LoginCalls { get; private set; }
        public List<(string, string, string, string)> Confirms { get; } = [];
        public List<(string, string, string)> Alerts { get; } = [];

        public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
        {
            Confirms.Add((title, message, accept, cancel));
            return ConfirmGate ?? Task.FromResult(ConfirmAnswer);
        }

        public Task AlertAsync(string title, string message, string cancel)
        {
            Alerts.Add((title, message, cancel));
            return Task.CompletedTask;
        }

        public Task GoToLoginAsync()
        {
            LoginCalls++;
            return Task.CompletedTask;
        }
    }
}
