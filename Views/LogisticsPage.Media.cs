using System.Net.Http.Json;
using System.Text.Json;
using InventoryMobile.Services;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

public sealed partial class LogisticsPage
{
    private async Task Scan()
    {
#if IOS || ANDROID
        if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
        {
            await DisplayAlertAsync("Camera","Allow camera access or enter the code manually.","OK");
            return;
        }
        var camera = new CameraBarcodeReaderView { IsDetecting = true };
        var modal = new ContentPage { Title = "Scan item" };
        var cancel = new Button { Text = "Cancel" };
        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        grid.Add(camera);
        grid.Add(cancel,0,1);
        modal.Content = grid;
        var done = 0;
        async Task Finish(string? result)
        {
            if (Interlocked.Exchange(ref done,1) != 0) return;
            camera.IsDetecting = false;
            if (result is { Length: > 0 and <= 80 })
            {
                _search.Text = result;
                _page = 1;
            }
            if (Navigation.ModalStack.LastOrDefault() == modal) await Navigation.PopModalAsync();
        }
        cancel.Clicked += async (_,_) => await Finish(null);
        camera.BarcodesDetected += (_,e) =>
        {
            var result = e.Results.FirstOrDefault()?.Value;
            if (result != null) MainThread.BeginInvokeOnMainThread(async () => await Finish(result));
        };
        modal.Disappearing += (_,_) => camera.IsDetecting = false;
        await Navigation.PushModalAsync(modal);
#else
        _search.Focus();
        await DisplayAlertAsync("Barcode","Use a connected scanner or enter a SKU or barcode in the search field.","OK");
#endif
    }

    private async Task Media(ManagedItem item)
    {
        string key = "favorite-" + item.Id.ToString("N");
        var favorite = Preferences.Default.Get(key,false);
        var path = Path.Combine(FileSystem.AppDataDirectory,item.Id.ToString("N") + ".photo");
        var choice = await DisplayActionSheetAsync(item.Name,"Cancel",null,
            favorite ? "Unfavorite" : "Favorite","Choose photo","Show photo","QR label");
        switch (choice)
        {
            case "Favorite":
            case "Unfavorite":
                Preferences.Default.Set(key,!favorite);
                await Refresh();
                break;
            case "Choose photo":
                var files = await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 });
                if (files.FirstOrDefault() is not { } photo) return;
                await using (var input = await photo.OpenReadAsync())
                {
                    if (!input.CanSeek || input.Length > 10000000)
                    {
                        await DisplayAlertAsync("Photo","Select a smaller image (10 MB maximum).","OK");
                        return;
                    }
                    await using var output = File.Create(path);
                    await input.CopyToAsync(output);
                }
                break;
            case "Show photo":
                if (File.Exists(path))
                    await Navigation.PushAsync(new ContentPage { Title = item.Name, Content = new Image { Source = ImageSource.FromStream(() => File.OpenRead(path)) } });
                else await DisplayAlertAsync("Photo","No photo on this device.","OK");
                break;
            case "QR label":
                var value = item.Barcode ?? item.Sku ?? item.Id.ToString();
                var file = Path.Combine(FileSystem.CacheDirectory,$"label-{item.Id:N}.png");
                await BarcodeGenerator.WriteToFileAsync(value,file,new BarcodeGeneratorOptions
                {
                    Format = BarcodeFormat.QrCode, Width = 512, Height = 512, Margin = 4
                });
                await Share.Default.RequestAsync(new ShareFileRequest(item.Name,new ShareFile(file)));
                break;
        }
    }
}
