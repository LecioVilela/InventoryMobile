using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using InventoryMobile.Models.Request;
using Flurl.Http;

namespace InventoryMobile.Repositories.Signup
{
    public class SignupRepository(IFlurlClient client) : ISignupRepository
    {
        public async Task<bool> CreateAsync(SignupRequest request, CancellationToken token = default)
        {
            using var response = await client.Request("users").WithAutoRedirect(false)
                .PostJsonAsync(request, cancellationToken: token);
            return response.StatusCode == 204;
        }
    }
}