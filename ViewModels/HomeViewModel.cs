using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InventoryMobile.Repositories.Users;

namespace InventoryMobile.ViewModels;

public sealed partial class HomeViewModel : BaseViewModel
{
    private const string Welcome = "Welcome";
    private readonly ICurrentUserRepository _currentUser;
    private readonly bool _canLoad;

    [ObservableProperty]
    private string greetingText = Welcome;

    public HomeViewModel(ICurrentUserRepository currentUser, bool canLoad)
    {
        _currentUser = currentUser;
        _canLoad = canLoad;
        Title = "Home";
    }

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (IsBusy || !_canLoad)
        {
            return;
        }

        IsBusy = true;
        GreetingText = Welcome;
        try
        {
            var user = await _currentUser.GetAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(user.UserName))
            {
                GreetingText = $"{Welcome}, {user.UserName.Trim()}";
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
        }
        finally
        {
            IsBusy = false;
        }
    }
}
