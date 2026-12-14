using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using InventoryMobile.Models.Request;

namespace InventoryMobile.Repositories.Signup
{
    public interface ISignupRepository
    {
        Task<bool> CreateAsync(SignupRequest request, CancellationToken token = default);
    }
}