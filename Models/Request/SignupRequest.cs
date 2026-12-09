using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace InventoryMobile.Models.Request
{
    public class SignupRequest
    {
        public SignupRequest(string username, string email, string password)
        {
            UserId = Guid.NewGuid();
            Username = username;
            Email = email;
            Password = password;
        }

        public Guid UserId { get; private set; }
        public string Username { get; private set; }
        public string Email { get; private set; }
        public string Password { get; private set; }
    }
}