using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Users;

namespace InventoryMobile.ViewModels;

public sealed partial class HomeViewModel : BaseViewModel
{
    private const string Welcome = "Welcome";
    private const string Placeholder = "--";

    private readonly ICurrentUserRepository _currentUser;
    private readonly ICategoryRepository _categories;
    private readonly bool _canLoad;

    [ObservableProperty]
    private string greetingText = Welcome;

    [ObservableProperty]
    private string activeCountText = Placeholder;

    [ObservableProperty]
    private string inactiveCountText = Placeholder;

    public HomeViewModel(ICurrentUserRepository currentUser, ICategoryRepository categories, bool canLoad)
    {
        _currentUser = currentUser;
        _categories = categories;
        _canLoad = canLoad;
        Title = "Home";
    }

    // Each call is independent: a failure in one leaves Home usable with the other's result.
    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (IsBusy || !_canLoad)
        {
            return;
        }

        IsBusy = true;
        GreetingText = Welcome;
        ActiveCountText = Placeholder;
        InactiveCountText = Placeholder;
        try
        {
            await Task.WhenAll(LoadNameAsync(cancellationToken), LoadCountsAsync(cancellationToken));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadNameAsync(CancellationToken cancellationToken)
    {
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
    }

    private async Task LoadCountsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var summary = await _categories.GetSummaryAsync(cancellationToken);
            ActiveCountText = summary.ActiveCount.ToString(CultureInfo.CurrentCulture);
            InactiveCountText = summary.InactiveCount.ToString(CultureInfo.CurrentCulture);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
        }
    }
}
