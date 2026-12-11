using InventoryMobile.Models.Response;
using InventoryMobile.Repositories.Users;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class HomeViewModelTests
{
    private FakeUser _user = null!;

    [SetUp]
    public void SetUp()
    {
        _user = new FakeUser(new CurrentUserResponse(Guid.NewGuid(), "Ana Silva"));
    }


    private HomeViewModel Create(bool canLoad = true) => new(_user, canLoad);

    [Test]
    public async Task LoadAsync_Success_ShowsName()
    {
        var viewModel = Create();

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(viewModel.GreetingText, Is.EqualTo("Welcome, Ana Silva"));
        Assert.That(viewModel.Title, Is.EqualTo("Home"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task LoadAsync_NameMissing_FallsBackToWelcome(string? name)
    {
        _user = new FakeUser(new CurrentUserResponse(Guid.NewGuid(), name));
        var viewModel = Create();

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(viewModel.GreetingText, Is.EqualTo("Welcome"));
    }

    [Test]
    public async Task LoadAsync_CurrentUserFails_FallsBackToWelcome()
    {
        _user.Fail = true;
        var viewModel = Create();

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(viewModel.GreetingText, Is.EqualTo("Welcome"));
    }

    [Test]
    public async Task LoadAsync_CannotLoad_DoesNotCallRepositories()
    {
        var viewModel = Create(canLoad: false);

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(_user.Calls, Is.Zero);
    }

    [Test]
    public async Task LoadAsync_WhileRunning_SecondCallIgnored()
    {
        var gate = new TaskCompletionSource();
        _user.Gate = gate.Task;
        var viewModel = Create();

        var first = viewModel.LoadCommand.ExecuteAsync(null);
        await viewModel.LoadAsync(CancellationToken.None);
        gate.SetResult();
        await first;

        Assert.That(_user.Calls, Is.EqualTo(1));
    }

    [Test]
    public async Task LoadAsync_SecondUser_ReplacesPreviousName()
    {
        var viewModel = Create();
        await viewModel.LoadCommand.ExecuteAsync(null);

        _user.Response = new CurrentUserResponse(Guid.NewGuid(), "Bruno");
        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(viewModel.GreetingText, Is.EqualTo("Welcome, Bruno"));
    }

    private sealed class FakeUser(CurrentUserResponse response) : ICurrentUserRepository
    {
        public CurrentUserResponse Response { get; set; } = response;
        public bool Fail { get; set; }
        public Task? Gate { get; set; }
        public int Calls { get; private set; }

        public async Task<CurrentUserResponse> GetAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Gate is not null)
            {
                await Gate;
            }
            return Fail ? throw new InvalidOperationException() : Response;
        }
    }
}
