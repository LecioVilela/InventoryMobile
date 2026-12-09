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
        public async Task<bool> CreateAsync(SignupRequest request)
        {
            var response = await client.Request("users")
                .PostJsonAsync(request);
            return response.ResponseMessage.IsSuccessStatusCode;
        }
    }
}