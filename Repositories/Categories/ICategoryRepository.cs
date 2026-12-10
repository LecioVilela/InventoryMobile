using InventoryMobile.Models.Response;

namespace InventoryMobile.Repositories.Categories;

public interface ICategoryRepository
{
    Task<CategoryPageResponse> GetPageAsync(int page, bool? isActive, CancellationToken cancellationToken);
    Task<CategorySummaryResponse> GetSummaryAsync(CancellationToken cancellationToken);
    // Returns false when the name is already in use.
    Task<bool> CreateAsync(string name, CancellationToken cancellationToken);
    // Writes use the category's current ETag, read just before the change.
    Task<CategoryUpdateStatus> RenameAsync(Guid id, string name, CancellationToken cancellationToken);
    Task<CategoryUpdateStatus> SetStatusAsync(Guid id, bool isActive, CancellationToken cancellationToken);
}
