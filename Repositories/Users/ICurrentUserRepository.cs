using InventoryMobile.Models.Response;

namespace InventoryMobile.Repositories.Users;

public interface ICurrentUserRepository
{
    Task<CurrentUserResponse> GetAsync(CancellationToken cancellationToken = default);
}
