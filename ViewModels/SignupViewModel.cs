using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Flurl.Http;
using InventoryMobile.Models.Request;
using InventoryMobile.Repositories.Signup;

namespace InventoryMobile.ViewModels;

public partial class SignupViewModel(ISignupRepository repository) : BaseViewModel
{
    [ObservableProperty] private string username = string.Empty;
    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string password = string.Empty;
    [ObservableProperty] private string confirmation = string.Empty;
    [ObservableProperty] private string message = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowForm))]
    private bool accepted;

    public bool ShowForm => !Accepted;

    [GeneratedRegex(@"\A[A-Za-z]+( [A-Za-z]+)*\z")]
    private static partial Regex UsernamePattern();

    [RelayCommand]
    private async Task RegisterAsync(CancellationToken token)
    {
        if (Accepted || IsBusy) return;

        var name = Username?.Trim() ?? string.Empty;
        var address = Email?.Trim() ?? string.Empty;
        Message = (name.Length > 80 || !UsernamePattern().IsMatch(name))
            ? "Enter a name with A–Z letters and single spaces only."
            : address.Length > 254 || !new EmailAddressAttribute().IsValid(address)
                ? "Enter a valid email address."
                : string.IsNullOrWhiteSpace(Password) || Password.Length is < 12 or > 128
                    ? "Use a password with 12 to 128 characters."
                    : Password != Confirmation ? "Passwords do not match." : string.Empty;
        if (Message.Length > 0) return;

        IsBusy = true;
        try
        {
            Accepted = await repository.CreateAsync(new SignupRequest(name, address, Password), token);
            if (Accepted)
            {
                Password = Confirmation = string.Empty;
                Message = "Request received. Sign in using your email and password.";
            }
            else
            {
                Message = "Registration was not confirmed. Please try again.";
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Message = "Registration was not confirmed.";
        }
        catch (FlurlHttpException exception)
        {
            exception.Call.Response?.Dispose();
            Message = exception.StatusCode switch
            {
                400 => "Check your name, email and password.",
                429 => "Too many attempts. Please wait and try again.",
                _ => "Registration was not confirmed. Check your connection and try again."
            };
        }
        finally
        {
            IsBusy = false;
        }
    }
}
