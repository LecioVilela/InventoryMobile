using System.Collections.ObjectModel;
using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Views;

public partial class MovementHistoryPage : ContentPage, IQueryAttributable
{
    private Guid? _productId;
    private readonly ModuleRepository _repository;
    private readonly ObservableCollection<StockHistoryItem> _items = [];
    private DateTimeOffset? _nextRecordedAt;
    private Guid? _nextId;
    private bool _working;

    public MovementHistoryPage(ModuleRepository repository)
    {
        InitializeComponent();
        _repository = repository;
        Items.ItemsSource = _items;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("product", out var value) && value is ModuleItem product)
        {
            _productId = product.Id;
            Title = $"History · {product.Name}";
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync(refresh: true);
    }

    private async void OnRefreshClicked(object? sender, EventArgs e) => await LoadAsync(refresh: true);
    private async void OnLoadMoreClicked(object? sender, EventArgs e) => await LoadAsync(refresh: false);

    private async Task LoadAsync(bool refresh)
    {
        if (_working || (!refresh && _nextId is null))
        {
            return;
        }

        _working = true;
        Reload.IsEnabled = LoadMore.IsEnabled = false;
        Message.Text = "Loading movements…";
        Message.IsVisible = true;
        try
        {
            var result = await _repository.GetStockHistoryAsync(refresh ? null : _nextRecordedAt,
                refresh ? null : _nextId, CancellationToken.None, _productId);
            if (refresh)
            {
                _items.Clear();
            }

            var ids = _items.Select(item => item.Id).ToHashSet();
            foreach (var item in result.Items)
            {
                if (ids.Add(item.Id))
                {
                    _items.Add(item);
                }
            }

            _nextRecordedAt = result.NextRecordedAt;
            _nextId = result.NextId;
            LoadMore.IsVisible = _nextId.HasValue;
            Message.Text = _items.Count == 0 ? "No stock movements yet." : string.Empty;
            Message.IsVisible = _items.Count == 0;
        }
        catch (Exception)
        {
            Message.Text = "Unable to load stock movements. Please try again.";
            Message.IsVisible = true;
        }
        finally
        {
            _working = false;
            Reload.IsEnabled = LoadMore.IsEnabled = true;
        }
    }
}
