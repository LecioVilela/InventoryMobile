using InventoryMobile.Models.Response;

namespace InventoryMobile.Repositories.Categories;

public sealed record CategorySnapshot(CategoryItem Category, string ETag);

public interface ICategoryRepository
{
    Task<CategoryPageResponse> GetPageAsync(int page, bool? isActive, CancellationToken cancellationToken);
    Task<CategorySummaryResponse> GetSummaryAsync(CancellationToken cancellationToken);
    Task<CategorySnapshot> GetForEditAsync(Guid id, CancellationToken cancellationToken);
    // Returns false when the name is already in use.
    Task<bool> CreateAsync(string name, CancellationToken cancellationToken);
    Task<CategoryUpdateStatus> RenameAsync(CategorySnapshot snapshot, string name, CancellationToken cancellationToken);
    Task<CategoryUpdateStatus> SetStatusAsync(CategorySnapshot snapshot, bool isActive, CancellationToken cancellationToken);
}
