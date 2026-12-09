using InventoryMobile.Models.Response;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class SelectCategoryViewModelTests
{
    private static CategoryItem Item(string name) => new(Guid.NewGuid(), name, true);

    [Test]
    public async Task LoadAsync_AppendsPagesWithoutDuplicates()
    {
        var shared = Item("Books");
        var pages = new Dictionary<int, CategoryPageResponse>
        {
            [1] = new([shared], 1, true),
            [2] = new([shared, Item("Tools")], 2, false)
        };
        var viewModel = new SelectCategoryViewModel((page, _) => Task.FromResult(pages[page]));

        await viewModel.LoadAsync(CancellationToken.None);
        Assert.That(viewModel.HasMore, Is.True);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.That(viewModel.Categories.Select(c => c.Name), Is.EqualTo(new[] { "Books", "Tools" }));
        Assert.That(viewModel.HasMore, Is.False);
        Assert.That(viewModel.StatusMessage, Is.Empty);
    }

    [Test]
    public async Task LoadAsync_NoCategories_ShowsEmptyMessage()
    {
        var viewModel = new SelectCategoryViewModel((page, _) => Task.FromResult(new CategoryPageResponse([], page, false)));

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.That(viewModel.StatusMessage, Is.EqualTo("No active categories to edit."));
    }

    [Test]
    public async Task LoadAsync_Failure_ShowsErrorAndReleasesBusy()
    {
        var viewModel = new SelectCategoryViewModel((_, _) => throw new InvalidOperationException("boom"));

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.That(viewModel.StatusMessage, Is.EqualTo("Unable to load categories. Please try again."));
        Assert.That(viewModel.IsBusy, Is.False);
    }
}
