using Microsoft.Extensions.DependencyInjection;

namespace InventoryMobile;

public partial class App : Application
{
	private const string AppearancePreference = "inventory.appearance";

	public App()
	{
		InitializeComponent();
		UserAppTheme = Preferences.Default.Get(AppearancePreference, "") switch
		{
			nameof(AppTheme.Light) => AppTheme.Light,
			nameof(AppTheme.Dark) => AppTheme.Dark,
			_ => AppTheme.Unspecified
		};
	}

	internal void ToggleAppearance()
	{
		var theme = RequestedTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
		Preferences.Default.Set(AppearancePreference, theme.ToString());
		UserAppTheme = theme;
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var services = IPlatformApplication.Current!.Services;
		var window = new Window(services.GetRequiredService<AppShell>());
		var session = services.GetRequiredService<InventoryMobile.Services.SessionExpirationMonitor>();
		window.Resumed += async (_, _) => await session.CheckAsync();
		window.Activated += async (_, _) => await session.CheckAsync();
		#if IOS || MACCATALYST
        InventoryMobile.Services.DeviceAccess.Protect(window,session,services.GetRequiredService<InventoryMobile.Services.IShellHost>());
#endif
        return window;
	}
}