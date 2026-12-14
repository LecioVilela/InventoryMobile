#if IOS || MACCATALYST
using LocalAuthentication;
#endif
#if IOS
using UserNotifications;
using Foundation;
#endif
namespace InventoryMobile.Services;

internal static class DeviceAccess
{
    private const string Unlock = "inventory.unlock";
    public static bool Enabled => Preferences.Default.Get(Unlock,false);

#if IOS || MACCATALYST
    private static async Task<bool> Authenticate()
    {
        using var context = new LAContext();
        const LAPolicy policy = LAPolicy.DeviceOwnerAuthenticationWithBiometrics;
        if (!context.CanEvaluatePolicy(policy,out _)) return false;
        try { return (await context.EvaluatePolicyAsync(policy,"Access your inventory")).Item1; }
        catch (Foundation.NSErrorException) { return false; }
    }

    public static async Task Toggle(Page page)
    {
        if (await Authenticate()) Preferences.Default.Set(Unlock,!Enabled);
        await page.DisplayAlertAsync("Unlock on resume",Enabled ? "Biometric lock enabled." : "Biometric lock off.","OK");
    }

    public static void Protect(Window window,ISessionService session,IShellHost host)
    {
        Page? previous = null;
        bool checking = false;
        window.Stopped += (_,_) =>
        {
            if (!Enabled || previous != null || window.Page is not Shell shell || shell.CurrentPage is Views.LoginPage) return;
            previous = window.Page;
            var retry = new Button { Text = "Unlock inventory" };
            retry.Clicked += async (_,_) => await UnlockAsync();
            window.Page = new ContentPage { Content = new VerticalStackLayout { Padding = 32, VerticalOptions = LayoutOptions.Center, Children = { retry } } };
        };
        window.Resumed += async (_,_) => await UnlockAsync();

        async Task UnlockAsync()
        {
            if (previous is null || checking) return;
            checking = true;
            try
            {
                if (await Authenticate())
                {
                    window.Page = previous;
                    previous = null;
                    if (await session.GetAccessTokenAsync() is null) await host.GoToLoginAsync();
                }
            }
            finally { checking = false; }
        }
    }
#endif

#if IOS
    public static async Task Remind(Page page)
    {
        var center = UNUserNotificationCenter.Current;
        const string key = "inventory.daily";
        if (!await page.DisplayAlertAsync("Daily stock review","Schedule a local 9 AM reminder on this device?","Schedule","Turn off"))
        {
            center.RemovePendingNotificationRequests([key]);
            return;
        }
        var granted = await center.RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound);
        if (!granted.Item1) return;
        var content = new UNMutableNotificationContent { Title = "Inventory", Body = "Review stock levels, orders and expiring lots." };
        var trigger = UNCalendarNotificationTrigger.CreateTrigger(new NSDateComponents { Hour = 9, Minute = 0 },true);
        await center.AddNotificationRequestAsync(UNNotificationRequest.FromIdentifier(key,content,trigger));
    }
#endif
}
