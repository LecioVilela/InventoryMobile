using InventoryMobile.Models.Response;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class CategoriesViewModelEditTests
{
    private static readonly CategoryItem Active = new(Guid.NewGuid(), "Books", true);

    private FakeRepository _repository = null!;
    private CategoriesViewModel _viewModel = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new FakeRepository();
        _viewModel = new CategoriesViewModel(_repository, canManageCategories: true);
    }

    [Test]
    public async Task ApplyEditAsync_Rename_CallsRepositoryAndRefreshes()
    {
        await _viewModel.ApplyEditAsync(Active, new CategoryEditResult(CategoryEditAction.Rename, "Novels"));

        Assert.That(_repository.Calls, Is.EqualTo(new[] { $"rename:{Active.Id}:Novels", "page:1" }));
        Assert.That(_viewModel.StatusMessage, Is.EqualTo("Category renamed."));
        Assert.That(_viewModel.IsBusy, Is.False);
    }

    [TestCase(true, "Category deactivated.")]
    [TestCase(false, "Category activated.")]
    public async Task ApplyEditAsync_ToggleStatus_FlipsCurrentState(bool isActive, string message)
    {
        var category = Active with { IsActive = isActive };

        await _viewModel.ApplyEditAsync(category, new CategoryEditResult(CategoryEditAction.ToggleStatus));

        Assert.That(_repository.Calls, Does.Contain($"status:{category.Id}:{!isActive}"));
        Assert.That(_viewModel.StatusMessage, Is.EqualTo(message));
    }

    [Test]
    public async Task RefreshAsync_EmptyList_ShowsZeroCountsWithoutStatusMessage()
    {
        _repository.Items = [];

        await _viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.That(_viewModel.Categories, Is.Empty);
        Assert.That(_viewModel.AllFilterText, Is.EqualTo("All · 0"));
        Assert.That(_viewModel.StatusMessage, Is.Empty);
    }

    [Test]
    public async Task EditAvailability_RequiresAnActiveCategoryAndAnIdlePage()
    {
        Assert.That(_viewModel.CanEditCategories, Is.False);

        _repository.Summary = new(0, 3);
        await _viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.That(_viewModel.CanEditCategories, Is.False);

        _repository.Summary = new(1, 2);
        await _viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.That(_viewModel.CanEditCategories, Is.True);

        _viewModel.IsBusy = true;
        Assert.That(_viewModel.CanEditCategories, Is.False);
    }

    [Test]
    public async Task ApplyEditAsync_StatusChange_RefreshesCounts()
    {
        _repository.Summary = new(2, 1);
        await _viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.That(_viewModel.ActiveFilterText, Does.EndWith("2"));

        _repository.Summary = new(1, 2);
        await _viewModel.ApplyEditAsync(Active, new CategoryEditResult(CategoryEditAction.ToggleStatus));

        Assert.That(_viewModel.ActiveFilterText, Does.EndWith("1"));
        Assert.That(_viewModel.InactiveFilterText, Does.EndWith("2"));
        Assert.That(_viewModel.AllFilterText, Does.EndWith("3"));
    }

    [Test]
    public async Task ApplyEditAsync_DuplicateName_ReturnsDuplicateWithoutRefreshing()
    {
        _repository.Result = CategoryUpdateStatus.DuplicateName;

        var status = await _viewModel.ApplyEditAsync(Active, new CategoryEditResult(CategoryEditAction.Rename, "Taken"));

        Assert.That(status, Is.EqualTo(CategoryUpdateStatus.DuplicateName));
        Assert.That(_viewModel.StatusMessage, Is.Empty);
        Assert.That(_repository.Calls, Has.None.EqualTo("page:1"));
        Assert.That(_viewModel.IsBusy, Is.False);
    }

    [Test]
    public async Task CreateCategoryAsync_DuplicateName_ReturnsDuplicate()
    {
        _repository.CreateResult = false;

        var status = await _viewModel.CreateCategoryAsync("Books");

        Assert.That(status, Is.EqualTo(CategoryUpdateStatus.DuplicateName));
        Assert.That(_viewModel.StatusMessage, Is.Empty);
        Assert.That(_repository.Calls, Has.None.EqualTo("page:1"));
    }

    [Test]
    public async Task CreateCategoryAsync_Success_ReturnsSavedAndRefreshes()
    {
        var status = await _viewModel.CreateCategoryAsync(" Books ");

        Assert.That(status, Is.EqualTo(CategoryUpdateStatus.Saved));
        Assert.That(_viewModel.StatusMessage, Is.EqualTo("Category created."));
    }

    [TestCase(CategoryUpdateStatus.Changed, "The category changed elsewhere. The list was refreshed.")]
    [TestCase(CategoryUpdateStatus.NotFound, "This category no longer exists. The list was refreshed.")]
    public async Task ApplyEditAsync_StaleCategory_RefreshesAndExplains(CategoryUpdateStatus status, string message)
    {
        _repository.Result = status;

        await _viewModel.ApplyEditAsync(Active, new CategoryEditResult(CategoryEditAction.ToggleStatus));

        Assert.That(_repository.Calls, Does.Contain("page:1"));
        Assert.That(_viewModel.StatusMessage, Is.EqualTo(message));
    }

    [Test]
    public async Task ApplyEditAsync_RepositoryFailure_ShowsErrorAndReleasesBusy()
    {
        _repository.Failure = new InvalidOperationException("boom");

        await _viewModel.ApplyEditAsync(Active, new CategoryEditResult(CategoryEditAction.Rename, "Novels"));

        Assert.That(_viewModel.StatusMessage, Is.EqualTo("Unable to update the category. Please try again."));
        Assert.That(_viewModel.IsBusy, Is.False);
    }

    [Test]
    public async Task ApplyEditAsync_NoAction_DoesNothing()
    {
        await _viewModel.ApplyEditAsync(Active, new CategoryEditResult(CategoryEditAction.None));

        Assert.That(_repository.Calls, Is.Empty);
    }

    private sealed class FakeRepository : ICategoryRepository
    {
        public Task<CategorySummaryResponse> GetSummaryAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Summary);

        public CategorySummaryResponse Summary { get; set; } = new(0, 0);
        public List<string> Calls { get; } = [];
        public IReadOnlyList<CategoryItem> Items { get; set; } = [Active];
        public CategoryUpdateStatus Result { get; set; } = CategoryUpdateStatus.Saved;
        public Exception? Failure { get; set; }
        public bool CreateResult { get; set; } = true;

        public Task<CategoryPageResponse> GetPageAsync(int page, bool? isActive, CancellationToken cancellationToken)
        {
            Calls.Add($"page:{page}");
            return Task.FromResult(new CategoryPageResponse(Items, page, false));
        }

        public Task<bool> CreateAsync(string name, CancellationToken cancellationToken) => Task.FromResult(CreateResult);

        public Task<CategoryUpdateStatus> RenameAsync(Guid id, string name, CancellationToken cancellationToken)
        {
            Calls.Add($"rename:{id}:{name}");
            return Failure is null ? Task.FromResult(Result) : Task.FromException<CategoryUpdateStatus>(Failure);
        }

        public Task<CategoryUpdateStatus> SetStatusAsync(Guid id, bool isActive, CancellationToken cancellationToken)
        {
            Calls.Add($"status:{id}:{isActive}");
            return Failure is null ? Task.FromResult(Result) : Task.FromException<CategoryUpdateStatus>(Failure);
        }
    }
}

[TestFixture]
public sealed class EditCategoryViewModelTests
{
    private static readonly CategoryItem Category = new(Guid.NewGuid(), "Books", true);

    [Test]
    public void CanSave_UnchangedName_IsFalse() =>
        Assert.That(new EditCategoryViewModel(Category).CanSave, Is.False);

    [Test]
    public void CanSave_ChangedValidName_IsTrue() =>
        Assert.That(new EditCategoryViewModel(Category) { Name = "  Novels " }.CanSave, Is.True);

    [TestCase("")]
    [TestCase("   ")]
    public void CanSave_BlankName_IsFalseAndShowsValidation(string name)
    {
        var viewModel = new EditCategoryViewModel(Category) { Name = name };

        Assert.That(viewModel.CanSave, Is.False);
        Assert.That(viewModel.ShowValidationMessage, Is.True);
    }

    [Test]
    public void DraftName_PrefillsTheEntry()
    {
        var viewModel = new EditCategoryViewModel(Category, "Taken");

        Assert.That(viewModel.Name, Is.EqualTo("Taken"));
        Assert.That(viewModel.CanSave, Is.True);
    }

    [TestCase(true, "Deactivate")]
    [TestCase(false, "Activate")]
    public void StatusActionText_MatchesCurrentState(bool isActive, string expected) =>
        Assert.That(new EditCategoryViewModel(Category with { IsActive = isActive }).StatusActionText,
            Is.EqualTo(expected));
}
