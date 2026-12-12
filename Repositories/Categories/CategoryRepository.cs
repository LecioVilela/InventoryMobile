using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Flurl.Http;
using InventoryMobile.Models.Response;
using InventoryMobile.Services;

namespace InventoryMobile.Repositories.Categories;

public sealed class CategoryRepository(AuthenticatedApiClient client) : ICategoryRepository
{
    public async Task<CategoryPageResponse> GetPageAsync(
        int page, bool? isActive, CancellationToken cancellationToken)
    {
        var path = "categories?page=" + page.ToString(CultureInfo.InvariantCulture);
        if (isActive is bool active)
        {
            path += active ? "&isActive=true" : "&isActive=false";
        }

        using var response = await client.SendAsync(HttpMethod.Get, path, cancellationToken: cancellationToken);
        if (response.StatusCode != (int)HttpStatusCode.OK)
        {
            throw new InvalidOperationException("The category list could not be loaded.");
        }

        var json = await response.ResponseMessage.Content.ReadAsStringAsync(cancellationToken);
        var result = JsonSerializer.Deserialize<CategoryPageResponse>(json);
        return result is { Items: not null } && result.Page == page
            ? result
            : throw new InvalidOperationException("The server returned an unexpected category page.");
    }

    public async Task<CategorySummaryResponse> GetSummaryAsync(CancellationToken cancellationToken)
    {
        using var response = await client.SendAsync(HttpMethod.Get, "categories/summary", cancellationToken: cancellationToken);
        var json = await response.ResponseMessage.Content.ReadAsStringAsync(cancellationToken);
        return response.StatusCode == (int)HttpStatusCode.OK
            && JsonSerializer.Deserialize<CategorySummaryResponse>(json) is { ActiveCount: >= 0, InactiveCount: >= 0 } summary
            ? summary
            : throw new InvalidOperationException("The category summary could not be loaded.");
    }

    public async Task<bool> CreateAsync(string name, CancellationToken cancellationToken)
    {
        using var content = new StringContent(JsonSerializer.Serialize(new { name }), Encoding.UTF8, "application/json");
        try
        {
            using var response = await client.SendAsync(HttpMethod.Post, "categories", content, cancellationToken);
            if (response.StatusCode != (int)HttpStatusCode.Created)
            {
                throw new InvalidOperationException("The server did not confirm category creation.");
            }

            return true;
        }
        catch (FlurlHttpException exception) when (exception.StatusCode == (int)HttpStatusCode.Conflict)
        {
            exception.Call.Response?.Dispose();
            return false;
        }
    }

    public async Task<CategorySnapshot> GetForEditAsync(Guid id, CancellationToken cancellationToken)
    {
        using var response = await client.SendAsync(HttpMethod.Get, "categories/" + id.ToString("D"),
            cancellationToken: cancellationToken);
        var json = await response.ResponseMessage.Content.ReadAsStringAsync(cancellationToken);
        var category = JsonSerializer.Deserialize<CategoryItem>(json);
        return response.StatusCode == (int)HttpStatusCode.OK
            && category is not null && category.Id == id && !string.IsNullOrWhiteSpace(category.Name)
            && response.Headers.TryGetFirst("ETag", out var etag) && !string.IsNullOrWhiteSpace(etag)
            ? new CategorySnapshot(category, etag)
            : throw new InvalidOperationException("The server did not return a category and its version.");
    }

    public Task<CategoryUpdateStatus> RenameAsync(CategorySnapshot snapshot, string name, CancellationToken cancellationToken) =>
        WriteAsync(HttpMethod.Put, snapshot, "", new { name }, cancellationToken);

    public Task<CategoryUpdateStatus> SetStatusAsync(CategorySnapshot snapshot, bool isActive, CancellationToken cancellationToken) =>
        WriteAsync(HttpMethod.Patch, snapshot, "/status", new { isActive }, cancellationToken);

    private async Task<CategoryUpdateStatus> WriteAsync(
        HttpMethod method, CategorySnapshot snapshot, string suffix, object body, CancellationToken cancellationToken)
    {
        var path = "categories/" + snapshot.Category.Id.ToString("D");
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await client.SendAsync(method, path + suffix, content, cancellationToken,
                new Dictionary<string, string> { ["If-Match"] = snapshot.ETag });
            return response.StatusCode == (int)HttpStatusCode.OK
                ? CategoryUpdateStatus.Saved
                : throw new InvalidOperationException("The server did not confirm the category update.");
        }
        catch (FlurlHttpException exception) when (exception.StatusCode is
            (int)HttpStatusCode.Conflict or (int)HttpStatusCode.NotFound or (int)HttpStatusCode.PreconditionFailed)
        {
            var status = exception.StatusCode switch
            {
                (int)HttpStatusCode.Conflict => CategoryUpdateStatus.DuplicateName,
                (int)HttpStatusCode.NotFound => CategoryUpdateStatus.NotFound,
                _ => CategoryUpdateStatus.Changed
            };
            exception.Call.Response?.Dispose();
            return status;
        }
    }

}
