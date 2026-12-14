using Flurl.Http;
using Flurl.Http.Testing;
using InventoryMobile.Repositories.Signup;
using InventoryMobile.ViewModels;

namespace InventoryMobile.Tests;

[TestFixture]
public sealed class SignupTests
{
    [TestCase(204, true)]
    [TestCase(400, false)]
    [TestCase(429, false)]
    public async Task SignupHandlesAnonymousRegistration(int status, bool accepted)
    {
        using var http = new HttpTest();
        using var client = new FlurlClient("https://localhost:7081/api/");
        var model = new SignupViewModel(new SignupRepository(client))
        {
            Username = "New User", Email = "new@example.com",
            Password = "test-password", Confirmation = "test-password"
        };
        http.RespondWith(status: status);
        await model.RegisterCommand.ExecuteAsync(null);
        Assert.That(model.Accepted, Is.EqualTo(accepted));
        Assert.That(model.Message, Is.Not.Empty);
        Assert.That(model.IsBusy, Is.False);
        if (accepted)
        {
            Assert.That(model.Password, Is.Empty);
            Assert.That(model.Confirmation, Is.Empty);
        }
        http.ShouldHaveCalled("https://localhost:7081/api/users").WithVerb(HttpMethod.Post).Times(1);
    }

    [TestCase("New2User", "test-password", "test-password")]
    [TestCase("New User", "short", "short")]
    [TestCase("New User", "test-password", "different-password")]
    public async Task InvalidSignupIsRejectedLocally(string name, string password, string confirmation)
    {
        using var http = new HttpTest();
        using var client = new FlurlClient("https://localhost:7081/api/");
        var model = new SignupViewModel(new SignupRepository(client))
        {
            Username = name, Email = "new@example.com", Password = password, Confirmation = confirmation
        };
        await model.RegisterCommand.ExecuteAsync(null);
        Assert.That(model.Accepted, Is.False);
        Assert.That(model.Message, Is.Not.Empty);
        http.ShouldNotHaveMadeACall();
    }
}
