using System.Net.Http.Json;
using System.Text.Json;
using InventoryMobile.Services;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public abstract class WorkspacePage : ContentPage
{
    protected readonly AuthenticatedApiClient Client;
    protected readonly VerticalStackLayout Rows = new() { Spacing = 12 };
    protected readonly VerticalStackLayout Tools = new() { Spacing = 8 };
    private readonly Label _notice = new();
    private CancellationTokenSource? _load;
    protected CancellationToken Token => _load?.Token ?? CancellationToken.None;
    private bool _busy;

    protected WorkspacePage(AuthenticatedApiClient client, string title)
    {
        Client = client;
        Title = title;
        Content = new ScrollView { Content = new VerticalStackLayout
        {
            Padding = 18, Spacing = 12, Children = { Tools, _notice, Rows }
        }};
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _load?.Dispose();
        _load = new();
        await Run(Refresh);
    }

    protected override void OnDisappearing()
    {
        _load?.Cancel();
        Rows.Clear();
        base.OnDisappearing();
    }

    protected abstract Task Refresh();

    protected Button ActionButton(string text, Func<Task> action)
    {
        var button = new Button { Text = text, MinimumHeightRequest = 46 };
        button.Clicked += async (_, _) => await Run(action);
        return button;
    }

    protected void Add(string text, params Button[] actions)
    {
        var stack = new VerticalStackLayout { Spacing = 8 };
        stack.Add(new Label { Text = text, FontSize = 16 });
        foreach (var button in actions) stack.Add(button);
        Rows.Add(new Border { Content = stack, Padding = 14, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 } });
    }

    protected async Task<T> Read<T>(string path)
    {
        using var response = await Client.SendAsync(HttpMethod.Get,path,cancellationToken: Token);
        return await response.ResponseMessage.Content.ReadFromJsonAsync<T>(cancellationToken: Token)
            ?? throw new InvalidOperationException();
    }

    protected async Task Post(string path, object data)
    {
        using var content = JsonContent.Create(data);
        using var response = await Client.SendAsync(HttpMethod.Post,"operations/" + path,content,Token);
        _notice.Text = "Saved.";
        await Refresh();
    }

    protected async Task<string> Ask(string title, string prompt, bool required = true)
    {
        var answer = await DisplayPromptAsync(title,prompt,maxLength: 100);
        if (answer is null || required && string.IsNullOrWhiteSpace(answer)) throw new OperationCanceledException();
        return answer.Trim();
    }

    protected async Task Run(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        Tools.IsEnabled = Rows.IsEnabled = false;
        _notice.Text = "";
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Flurl.Http.FlurlHttpException ex)
        {
            _notice.Text += ex.StatusCode switch
            {
                403 => " Your role does not allow this operation.",
                409 or 412 => " Check quantities and refresh before trying again.",
                400 => " Check the form values.",
                _ => " Unable to confirm. Refresh to check current data."
            };
            ex.Call.Response?.Dispose();
        }
        catch (FormatException) { _notice.Text = "Check numbers and dates."; }
        catch (Exception) { _notice.Text += " Unable to load. Please refresh."; }
        finally { _busy = false; Tools.IsEnabled = Rows.IsEnabled = true; }
    }
}
