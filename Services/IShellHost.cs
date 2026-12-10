namespace InventoryMobile.Services;

public interface IShellHost
{
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);
    Task AlertAsync(string title, string message, string cancel);
    Task GoToLoginAsync();
}
