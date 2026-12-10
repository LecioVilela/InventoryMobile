using InventoryMobile.Models.Response;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Users;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class HomeViewModelTests
{
    private FakeUser _user = null!;
    private FakeCategories _categories = null!;

    [SetUp]
    public void SetUp()
    {
        _user = new FakeUser(new CurrentUserResponse(Guid.NewGuid(), "Ana Silva"));
        _categories = new FakeCategories(new CategorySummaryResponse(12, 3));
    }

    private HomeViewModel Create(bool canLoad = true) => new(_user, _categories, canLoad);

    [Test]
    public async Task LoadAsync_Success_ShowsNameAndCounts()
    {
        var viewModel = Create();

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(viewModel.GreetingText, Is.EqualTo("Welcome, Ana Silva"));
        Assert.That(viewModel.ActiveCountText, Is.EqualTo("12"));
        Assert.That(viewModel.InactiveCountText, Is.EqualTo("3"));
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
    public async Task LoadAsync_SummaryFails_KeepsDashesAndGreeting()
    {
        _categories.Fail = true;
        var viewModel = Create();

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(viewModel.GreetingText, Is.EqualTo("Welcome, Ana Silva"));
        Assert.That(viewModel.ActiveCountText, Is.EqualTo("--"));
        Assert.That(viewModel.InactiveCountText, Is.EqualTo("--"));
        Assert.That(viewModel.IsBusy, Is.False);
    }

    [Test]
    public async Task LoadAsync_CurrentUserFails_StillLoadsCounts()
    {
        _user.Fail = true;
        var viewModel = Create();

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(viewModel.GreetingText, Is.EqualTo("Welcome"));
        Assert.That(viewModel.ActiveCountText, Is.EqualTo("12"));
    }

    [Test]
    public async Task LoadAsync_CannotLoad_DoesNotCallRepositories()
    {
        var viewModel = Create(canLoad: false);

        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(_user.Calls, Is.Zero);
        Assert.That(_categories.Calls, Is.Zero);
        Assert.That(viewModel.ActiveCountText, Is.EqualTo("--"));
    }

    [Test]
    public async Task LoadAsync_WhileRunning_SecondCallIgnored()
    {
        var gate = new TaskCompletionSource();
        _categories.Gate = gate.Task;
        var viewModel = Create();

        var first = viewModel.LoadCommand.ExecuteAsync(null);
        await viewModel.LoadAsync(CancellationToken.None);
        gate.SetResult();
        await first;

        Assert.That(_categories.Calls, Is.EqualTo(1));
        Assert.That(_user.Calls, Is.EqualTo(1));
    }

    [Test]
    public async Task LoadAsync_SecondUser_ReplacesPreviousName()
    {
        var viewModel = Create();
        await viewModel.LoadCommand.ExecuteAsync(null);

        _user.Response = new CurrentUserResponse(Guid.NewGuid(), "Bruno");
        _categories.Fail = true;
        await viewModel.LoadCommand.ExecuteAsync(null);

        Assert.That(viewModel.GreetingText, Is.EqualTo("Welcome, Bruno"));
        Assert.That(viewModel.ActiveCountText, Is.EqualTo("--"));
    }

    private sealed class FakeUser(CurrentUserResponse response) : ICurrentUserRepository
    {
        public CurrentUserResponse Response { get; set; } = response;
        public bool Fail { get; set; }
        public int Calls { get; private set; }

        public Task<CurrentUserResponse> GetAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Fail ? Task.FromException<CurrentUserResponse>(new InvalidOperationException()) : Task.FromResult(Response);
        }
    }

    private sealed class FakeCategories(CategorySummaryResponse summary) : ICategoryRepository
    {
        public bool Fail { get; set; }
        public Task? Gate { get; set; }
        public int Calls { get; private set; }

        public async Task<CategorySummaryResponse> GetSummaryAsync(CancellationToken cancellationToken)
        {
            Calls++;
            if (Gate is not null)
            {
                await Gate;
            }

            return Fail ? throw new InvalidOperationException() : summary;
        }

        public Task<CategoryPageResponse> GetPageAsync(int page, bool? isActive, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> CreateAsync(string name, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CategoryUpdateStatus> RenameAsync(Guid id, string name, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CategoryUpdateStatus> SetStatusAsync(Guid id, bool isActive, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
