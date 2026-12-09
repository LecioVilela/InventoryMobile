using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Flunt.Validations;
using InventoryMobile.Models.Request;

namespace InventoryMobile.Contracts
{
    public class LoginContract : Contract<LoginRequest>
    {
        public LoginContract(LoginRequest request)
        {
            Requires()
                .IsNotNullOrEmpty(request.Email, "Email", "Email is required.")
                .IsEmail(request.Email, "Email", "Email is not valid.")
                .IsNotNullOrEmpty(request.Password, "Password", "Password is required.");
        }
    }
}