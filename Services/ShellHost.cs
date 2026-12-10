namespace InventoryMobile.Services;

internal sealed class ShellHost : IShellHost
{
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) =>
        Shell.Current.DisplayAlertAsync(title, message, accept, cancel);

    public Task AlertAsync(string title, string message, string cancel) =>
        Shell.Current.DisplayAlertAsync(title, message, cancel);

    public Task GoToLoginAsync()
    {
        Shell.Current.FlyoutIsPresented = false;
        return Shell.Current.GoToAsync("//LoginPage");
    }
}
