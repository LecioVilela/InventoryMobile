using Flurl.Http;
using Flurl.Http.Testing;
using InventoryMobile.Helpers;
using InventoryMobile.Models.Response;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Services;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class CategoryRepositoryUpdateTests
{
    private static readonly Guid CategoryId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private const string Etag = "\"aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee\"";
    private static readonly string CategoryUrl = $"https://localhost:7081/api/categories/{CategoryId:D}";
    private static readonly CategorySnapshot Snapshot = new(new CategoryItem(CategoryId, "Old", true), Etag);

    private readonly Dictionary<HttpMethod, string> _bodies = [];
    private HttpTest _http = null!;
    private FlurlClient _flurl = null!;
    private CategoryRepository _repository = null!;

    [SetUp]
    public void SetUp()
    {
        _bodies.Clear();
        _http = new HttpTest();
        _flurl = new FlurlClient("https://localhost:7081/api/");
        _flurl.BeforeCall(call =>
        {
            if (call.HttpRequestMessage.Content is { } content)
            {
                _bodies[call.HttpRequestMessage.Method] = content.ReadAsStringAsync().GetAwaiter().GetResult();
            }
        });
        var client = new AuthenticatedApiClient(
            _flurl, new FakeSession("token"), new ApiSettings("https://localhost:7081/api/", "key"), true);
        _repository = new CategoryRepository(client);
    }

    [TearDown]
    public void TearDown()
    {
        _flurl.Dispose();
        _http.Dispose();
    }

    [Test]
    public async Task GetSummaryAsync_ParsesCounts()
    {
        _http.RespondWithJson(new { activeCount = 12, inactiveCount = 3 });

        var summary = await _repository.GetSummaryAsync(CancellationToken.None);

        Assert.That(summary.ActiveCount, Is.EqualTo(12));
        Assert.That(summary.InactiveCount, Is.EqualTo(3));
        _http.ShouldHaveMadeACall().WithVerb(HttpMethod.Get).WithUrlPattern("https://localhost:7081/api/categories/summary");
    }

    [Test]
    public void GetSummaryAsync_NotFound_Throws()
    {
        _http.RespondWith("", 404);

        Assert.ThrowsAsync<FlurlHttpException>(() => _repository.GetSummaryAsync(CancellationToken.None));
    }

    [Test]
    public async Task RenameAsync_DoesNotFetchCategoryAtSaveTime()
    {
        _http.RespondWith("{}", 412);

        var status = await _repository.RenameAsync(Snapshot, "New", CancellationToken.None);

        Assert.That(status, Is.EqualTo(CategoryUpdateStatus.Changed));
        _http.ShouldHaveMadeACall().WithVerb(HttpMethod.Put).WithHeader("If-Match", Etag);
        Assert.That(_http.CallLog.Select(call => call.HttpRequestMessage.Method), Has.None.EqualTo(HttpMethod.Get));
    }

    [Test]
    public async Task RenameAsync_SendsCurrentEtagInIfMatch_ReturnsSaved()
    {
        _http.RespondWithJson(new { id = CategoryId, name = "New", isActive = true }, 200);

        var status = await _repository.RenameAsync(Snapshot, "New", CancellationToken.None);

        Assert.That(status, Is.EqualTo(CategoryUpdateStatus.Saved));
        _http.ShouldHaveMadeACall().WithVerb(HttpMethod.Put).WithUrlPattern(CategoryUrl)
            .WithHeader("If-Match", Etag);
        Assert.That(WrittenBody(HttpMethod.Put), Is.EqualTo("{\"name\":\"New\"}"));
    }

    [Test]
    public async Task SetStatusAsync_PatchesStatusEndpointWithIsActive()
    {
        _http.RespondWithJson(new { id = CategoryId, name = "Old", isActive = false }, 200);

        var status = await _repository.SetStatusAsync(Snapshot, false, CancellationToken.None);

        Assert.That(status, Is.EqualTo(CategoryUpdateStatus.Saved));
        _http.ShouldHaveMadeACall().WithVerb(HttpMethod.Patch).WithUrlPattern(CategoryUrl + "/status")
            .WithHeader("If-Match", Etag);
        Assert.That(WrittenBody(HttpMethod.Patch), Is.EqualTo("{\"isActive\":false}"));
    }

    [TestCase(409, CategoryUpdateStatus.DuplicateName)]
    [TestCase(412, CategoryUpdateStatus.Changed)]
    [TestCase(404, CategoryUpdateStatus.NotFound)]
    public async Task RenameAsync_MapsRejectedWriteToStatus(int httpStatus, CategoryUpdateStatus expected)
    {
        _http.RespondWith("{}", httpStatus);

        var status = await _repository.RenameAsync(Snapshot, "New", CancellationToken.None);

        Assert.That(status, Is.EqualTo(expected));
    }

    [Test]
    public void GetForEditAsync_CategoryMissing_ThrowsWithoutWriting()
    {
        _http.RespondWith("{}", 404);

        Assert.ThrowsAsync<FlurlHttpException>(() => _repository.GetForEditAsync(CategoryId, CancellationToken.None));
        Assert.That(_http.CallLog.Select(call => call.HttpRequestMessage.Method), Has.None.EqualTo(HttpMethod.Put));
    }

    [Test]
    public void GetForEditAsync_ReadWithoutEtag_Throws()
    {
        _http.RespondWithJson(new { id = CategoryId, name = "Old", isActive = true }, 200);

        Assert.ThrowsAsync<InvalidOperationException>(
            () => _repository.GetForEditAsync(CategoryId, CancellationToken.None));
    }

    [Test]
    public async Task GetForEditAsync_ReturnsCategoryAndItsEtagTogether()
    {
        _http.RespondWithJson(new { id = CategoryId, name = "Old", isActive = true }, 200, new { ETag = Etag });

        var snapshot = await _repository.GetForEditAsync(CategoryId, CancellationToken.None);

        Assert.That(snapshot.Category, Is.EqualTo(Snapshot.Category));
        Assert.That(snapshot.ETag, Is.EqualTo(Etag));
    }

    private string? WrittenBody(HttpMethod method) => _bodies.GetValueOrDefault(method);

    private sealed class FakeSession(string token) : ISessionService
    {
        public Task StoreAccessTokenAsync(string accessToken) => Task.CompletedTask;
        public Task<string?> GetAccessTokenAsync() => Task.FromResult<string?>(token);
        public Task<bool> RemoveAccessTokenAsync() => Task.FromResult(true);
    }
}
