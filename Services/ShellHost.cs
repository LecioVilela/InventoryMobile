namespace InventoryMobile.Services;

internal sealed class ShellHost : IShellHost
{
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) =>
        Shell.Current.DisplayAlertAsync(title, message, accept, cancel);

    public Task AlertAsync(string title, string message, string cancel) =>
        Shell.Current.DisplayAlertAsync(title, message, cancel);

    public Task ShowSessionExpiredAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        var shell = Shell.Current;
        if (shell is null)
        {
            return;
        }

        while (shell.Navigation.ModalStack.Count > 0)
        {
            await shell.Navigation.PopModalAsync(animated: false);
        }

        await GoToLoginAsync();
        await shell.CurrentPage.DisplayAlertAsync("Your session expired", string.Empty, "OK");
    });

    public Task GoToLoginAsync()
    {
        Shell.Current.FlyoutIsPresented = false;
        return Shell.Current.GoToAsync("//LoginPage");
    }
}
