using System.Net.Http.Json;
using System.Text.Json;
using InventoryMobile.Services;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public sealed class PasswordPage : ContentPage
{
    public PasswordPage(AuthenticatedApiClient? client = null)
    {
        Title = client == null ? "Reset password" : "Recovery code";
        var input = new Entry { IsPassword = true, MaxLength = 1024, Placeholder = client == null ? "Recovery code" : "Current password" };
        var password = new Entry { IsPassword = true, MaxLength = 128, Placeholder = "New password (12–128 characters)", IsVisible = client == null };
        var output = new Editor { IsReadOnly = true, AutoSize = EditorAutoSizeOption.TextChanges };
        var action = new Button { Text = client == null ? "Reset password" : "Generate code" };
        var back = new Button { Text = "Close" };
        back.Clicked += async (_,_) => await Navigation.PopModalAsync();
        action.Clicked += async (_,_) =>
        {
            action.IsEnabled = false;
            output.Text = "";
            try
            {
                if (client != null)
                {
                    using var content = JsonContent.Create(new { password = input.Text });
                    using var result = await client.SendAsync(HttpMethod.Post,"recovery/issue",content);
                    var data = await result.ResponseMessage.Content.ReadFromJsonAsync<JsonElement>();
                    output.Text = data.GetProperty("code").GetString();
                }
                else
                {
                    var settings = Handler!.MauiContext!.Services.GetRequiredService<InventoryMobile.Helpers.ApiSettings>();
                    using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
                    var uri = new Uri(new Uri(settings.BaseUrl),"recovery/redeem");
                    if (uri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException();
                    using var response = await http.PostAsJsonAsync(uri,new { code = input.Text, replacement = password.Text });
                    response.EnsureSuccessStatusCode();
                    await DisplayAlertAsync("Password reset","Sign in with your new password.","OK");
                    await Navigation.PopModalAsync();
                }
            }
            catch (Exception) { output.Text = "Unable to complete recovery. Check your details and try again."; }
            finally { input.Text = password.Text = ""; action.IsEnabled = true; }
        };
        Content = new ScrollView { Content = new VerticalStackLayout { Padding = 24, Spacing = 14, Children =
        {
            new Label { Text = Title, FontSize = 24 },
            new Label { Text = "Keep the code private. It expires after 30 days or when the password changes." },
            input, password, action, output, back
        }}};
    }
}
