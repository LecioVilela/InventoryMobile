using CommunityToolkit.Mvvm.Input;
using InventoryMobile.Services;

namespace InventoryMobile.ViewModels;

public sealed partial class SignOutViewModel(ISessionService sessionService, IShellHost shellHost) : BaseViewModel
{
    [RelayCommand]
    private async Task SignOutAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var confirmed = await shellHost.ConfirmAsync(
                "Sign out", "Are you sure you want to sign out?", "Sign out", "Cancel");
            if (!confirmed)
            {
                return;
            }

            try
            {
                await sessionService.RemoveAccessTokenAsync();
            }
            catch (Exception)
            {
                await shellHost.AlertAsync("Sign out", "Unable to sign out. Please try again.", "OK");
                return;
            }

            await shellHost.GoToLoginAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }
}
