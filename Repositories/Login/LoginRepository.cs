using System.Text.Json;
using Flurl.Http;
using InventoryMobile.Models.Request;
using InventoryMobile.Models.Response;

namespace InventoryMobile.Repositories.Login;

public class LoginRepository(IFlurlClient client) : ILoginRepository
{
    public async Task<LoginResponse> LoginAsync(LoginRequest loginRequest, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await client.Request("users", "login")
                .PutJsonAsync(loginRequest, cancellationToken: cancellationToken);

            if (!response.ResponseMessage.IsSuccessStatusCode)
            {
                throw new AuthenticationRequestException(AuthenticationFailure.UnexpectedResponse);
            }

            var content = await response.ResponseMessage.Content.ReadAsStringAsync(cancellationToken);
            var result = JsonSerializer.Deserialize<LoginResponse>(content);
            return !string.IsNullOrWhiteSpace(result?.AccessToken)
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
    }
}
