using CommunityToolkit.Maui;
using Flurl.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;
using InventoryMobile.ViewModels;
using InventoryMobile.Views;
using InventoryMobile.Helpers;
using InventoryMobile.Repositories.Categories;
using InventoryMobile.Repositories.Login;
using InventoryMobile.Repositories.Signup;
using InventoryMobile.Repositories.Users;
using InventoryMobile.Services;

namespace InventoryMobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if INVENTORY_API_LOCAL
        var apiSettings = new ApiSettings("https://localhost:7081/api/", "inventory.local.access_token");
#else
        var apiSettings = new ApiSettings("https://products-api-luisdev.azurewebsites.net/api/", "inventory.azure.access_token");
#endif
        builder.Services.AddSingleton(apiSettings);
#if DEBUG && INVENTORY_API_LOCAL && !INVENTORY_LOGIN_MOCK
        builder.Services.AddSingleton<ISessionService, InMemorySessionService>();
#else
        builder.Services.AddSingleton<ISecureStorage>(_ => SecureStorage.Default);
        builder.Services.AddSingleton<ISessionService, SessionService>();
#endif
        builder.Services.AddSingleton<IFlurlClient>(services =>
            new FlurlClient(services.GetRequiredService<ApiSettings>().BaseUrl));

        builder.Services.AddTransient<MainViewModel>();
        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<CategoriesPage>();
        builder.Services.AddTransient<HomePage>();

#if DEBUG && INVENTORY_LOGIN_MOCK
        const bool useRealLogin = false;
        builder.Services.AddScoped<ILoginRepository, FakeLoginRepository>();
#else
        const bool useRealLogin = true;
        builder.Services.AddScoped<ILoginRepository, LoginRepository>();
#endif
        builder.Services.AddSingleton(services => new AuthenticatedApiClient(
            services.GetRequiredService<IFlurlClient>(),
            services.GetRequiredService<ISessionService>(),
            services.GetRequiredService<ApiSettings>(),
            allowAuthenticatedRequests: useRealLogin));
        builder.Services.AddScoped<ICurrentUserRepository, CurrentUserRepository>();
        builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
        builder.Services.AddTransient(services => new HomeViewModel(
            services.GetRequiredService<ICurrentUserRepository>(),
            services.GetRequiredService<ICategoryRepository>(), canLoad: useRealLogin));
        builder.Services.AddTransient(services => new CategoriesViewModel(
            services.GetRequiredService<ICategoryRepository>(), canManageCategories: useRealLogin));
        builder.Services.AddTransient(services => new LoginViewModel(
            services.GetRequiredService<ILoginRepository>(),
            services.GetRequiredService<ICurrentUserRepository>(),
            services.GetRequiredService<ISessionService>(),
            persistSession: useRealLogin));
        builder.Services.AddScoped<ISignupRepository, SignupRepository>();
        builder.Services.AddSingleton<IShellHost, ShellHost>();
        builder.Services.AddSingleton<SignOutViewModel>();
        builder.Services.AddSingleton<AppShell>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
