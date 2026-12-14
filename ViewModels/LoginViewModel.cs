using System.Text;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InventoryMobile.Contracts;
using InventoryMobile.Models.Request;
using InventoryMobile.Repositories;
using InventoryMobile.Repositories.Login;
using InventoryMobile.Repositories.Users;
using InventoryMobile.Services;

namespace InventoryMobile.ViewModels
{
    public partial class LoginViewModel : BaseViewModel
    {
        private readonly ILoginRepository _loginRepository;
        private readonly ICurrentUserRepository _currentUserRepository;
        private readonly ISessionService _sessionService;
        private readonly bool _persistSession;

        [ObservableProperty]
        private string email = string.Empty;

        [ObservableProperty]
        private string password = string.Empty;

        public LoginViewModel(
            ILoginRepository loginRepository,
            ICurrentUserRepository currentUserRepository,
            ISessionService sessionService,
            bool persistSession)
        {
            _loginRepository = loginRepository;
            _currentUserRepository = currentUserRepository;
            _sessionService = sessionService;
            _persistSession = persistSession;
        }

        [RelayCommand]
        public async Task LoginAsync(CancellationToken cancellationToken = default)
        {
            var loginRequest = new LoginRequest(Email, Password);

            var contract = new LoginContract(loginRequest);

            if (!contract.IsValid)
            {
                var messages = contract.Notifications.Select(n => n.Message);

                var sb = new StringBuilder();

                foreach (var message in messages)
                {
                    sb.AppendLine($"{message}\n");
                }

                await Shell.Current.DisplayAlertAsync("Atention", sb.ToString(), "OK");
                return;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await _loginRepository.LoginAsync(loginRequest, cancellationToken);
                if (string.IsNullOrWhiteSpace(result.AccessToken))
                {
                    await ShowMessageAsync("Login failed. Please check your credentials and try again.");
                    return;
                }

                if (_persistSession && !await ConfirmSessionAsync(result.AccessToken, cancellationToken))
                {
                    return;
                }

                cancellationToken.ThrowIfCancellationRequested();
                await Shell.Current.GoToAsync("//HomePage");
            }
            catch (AuthenticationRequestException exception)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    await ShowMessageAsync(exception.Failure switch
                    {
                        AuthenticationFailure.Unauthorized => "Login failed. Please check your credentials and try again.",
                        AuthenticationFailure.Forbidden => "Access denied.",
                        AuthenticationFailure.ServerUnavailable => "The server is unavailable. Please try again later.",
                        AuthenticationFailure.Timeout => "The request timed out. Please try again.",
                        AuthenticationFailure.Network => "Unable to reach the server. Check your network connection.",
                        AuthenticationFailure.Tls => "Unable to establish a secure connection (TLS).",
                        AuthenticationFailure.SessionUnavailable => "Unable to read the saved session. Please sign in again.",
                        _ => "The server returned an unexpected response. Please try again."
                    });
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Cancellation leaves the app on the current page.
            }
        }

        private async Task<bool> ConfirmSessionAsync(string accessToken, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await _sessionService.StoreAccessTokenAsync(accessToken);
            }
            catch (Exception exception)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await ShowSessionSaveErrorAsync(exception);
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await _currentUserRepository.GetAsync(cancellationToken);
                if (_sessionService is SessionExpirationMonitor monitor)
                {
                    await monitor.TrackAsync(accessToken);
                }
                return true;
            }
            catch (AuthenticationRequestException exception) when (exception.Failure == AuthenticationFailure.Unauthorized)
            {
                var cleared = await ClearRejectedSessionAsync(accessToken);
                cancellationToken.ThrowIfCancellationRequested();
                await ShowMessageAsync(cleared
                    ? "Your session was rejected. Please sign in again."
                    : "Your session was rejected, but it could not be cleared. Please try again.");
                return false;
            }
        }

        private async Task<bool> ClearRejectedSessionAsync(string rejectedToken)
        {
            try
            {
                var storedToken = await _sessionService.GetAccessTokenAsync();
                return storedToken != rejectedToken || await _sessionService.RemoveAccessTokenAsync();
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static Task ShowSessionSaveErrorAsync(Exception exception)
        {
            const string message = "Unable to save your session. Please try again.";
#if DEBUG
            // Only show known diagnostics. Never display the raw storage exception.
            var diagnostic = exception.Message switch
            {
                "Error adding record: MissingEntitlement" or "Error adding record: -34018" or
                "Error removing record: MissingEntitlement" or "Error removing record: -34018"
                    => "Keychain: missing entitlement (-34018).",
                "Error adding record: InteractionNotAllowed" or "Error adding record: -25308" or
                "Error removing record: InteractionNotAllowed" or "Error removing record: -25308"
                    => "Keychain: interaction not allowed (-25308).",
                "Unable to confirm that the access token was saved."
                    => "SecureStorage: read-back verification failed.",
                _ => $"SecureStorage: {exception.GetType().Name}."
            };
            return ShowMessageAsync(message + " " + diagnostic);
#else
            return ShowMessageAsync(message);
#endif
        }

        private static Task ShowMessageAsync(string message) =>
            Toast.Make(message, CommunityToolkit.Maui.Core.ToastDuration.Long).Show();
    }
}
