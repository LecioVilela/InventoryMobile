#if IOS || ANDROID
using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace InventoryMobile.Views;

internal static class BarcodeScanner
{
    public static async Task<string?> ScanAsync(ContentPage page)
    {
        if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
        {
            await page.DisplayAlertAsync("Camera", "Allow camera access or enter the code manually.", "OK");
            return null;
        }

        var camera = new CameraBarcodeReaderView { IsDetecting = true };
        var modal = new ContentPage { Title = "Scan item" };
        var cancel = new Button { Text = "Cancel" };
        var grid = new Grid { RowDefinitions = new RowDefinitionCollection { new(GridLength.Star), new(GridLength.Auto) } };
        grid.Add(camera);
        grid.Add(cancel, 0, 1);
        modal.Content = grid;

        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        string? result = null;
        var finished = false;

        async Task FinishAsync(string? value)
        {
            if (finished || !ReferenceEquals(page.Navigation.ModalStack.LastOrDefault(), modal))
            {
                return;
            }

            finished = true;
            result = value;
            camera.IsDetecting = false;
            await page.Navigation.PopModalAsync();
        }

        cancel.Clicked += async (_, _) => await FinishAsync(null);
        camera.BarcodesDetected += (_, args) =>
        {
            if (args.Results.FirstOrDefault()?.Value is { Length: > 0 and <= 80 } value)
            {
                MainThread.BeginInvokeOnMainThread(async () => await FinishAsync(value));
            }
        };
        modal.Disappearing += (_, _) =>
        {
            finished = true;
            camera.IsDetecting = false;
            completion.TrySetResult(result);
        };

        await page.Navigation.PushModalAsync(modal);
        return await completion.Task;
    }
}
#endif
