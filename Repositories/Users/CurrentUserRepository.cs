using System.Net;
using System.Text.Json;
using Flurl.Http;
using InventoryMobile.Models.Response;
using InventoryMobile.Services;

namespace InventoryMobile.Repositories.Users;

public sealed class CurrentUserRepository(AuthenticatedApiClient client) : ICurrentUserRepository
{
    public async Task<CurrentUserResponse> GetAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await client.SendAsync(HttpMethod.Get, "users/me", cancellationToken: cancellationToken);
            if (response.StatusCode != (int)HttpStatusCode.OK)
            {
                throw new AuthenticationRequestException(AuthenticationFailure.UnexpectedResponse);
            }

            var content = await response.ResponseMessage.Content.ReadAsStringAsync(cancellationToken);
            var result = JsonSerializer.Deserialize<CurrentUserResponse>(content);
            return result is not null && result.UserId != Guid.Empty
                ? result
                : throw new AuthenticationRequestException(AuthenticationFailure.UnexpectedResponse);
        }
        catch (FlurlHttpException exception)
        {
            throw AuthenticationRequestException.FromHttp(exception, cancellationToken);
        }
        catch (JsonException)
        {
            throw new AuthenticationRequestException(AuthenticationFailure.UnexpectedResponse);
        }
        catch (InvalidOperationException)
        {
            throw new AuthenticationRequestException(AuthenticationFailure.SessionUnavailable);
        }
    }
}
