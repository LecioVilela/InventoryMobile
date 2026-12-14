using System.Collections.ObjectModel;
using Flurl.Http;

namespace InventoryMobile.Repositories.Modules;

public sealed class ModuleListState(
    ModuleRepository repository, InventoryModule module, bool outOfStock, bool lowStock)
{
    private string? _search;

    public ObservableCollection<ModuleItem> Items { get; } = [];
    public bool? Active { get; private set; }
    public bool OutOfStock { get; private set; } = outOfStock;
    public bool LowStock { get; private set; } = lowStock;
    public string? Search
    {
        get => _search;
        set
        {
            if (_search == value) return;
            _search = value;
            Items.Clear();
            Page = 0;
            HasMore = false;
        }
    }
    public int Page { get; private set; }
    public bool HasMore { get; private set; }
    public ModuleSummaryResponse? Summary { get; private set; }
    public bool SummaryFailed { get; private set; }

    public void SelectFilter(string filter)
    {
        OutOfStock = filter == "OutOfStock";
        LowStock = filter == "LowStock";
        Active = filter switch { "Active" => true, "Inactive" => false, _ => null };
        Items.Clear();
        HasMore = false;
    }

    public async Task<bool> SetStatusAndReloadAsync(ModuleItem item, CancellationToken token)
    {
        await repository.SetStatusAsync(module, item, token);
        try
        {
            await LoadAsync(1, token);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            if (exception is FlurlHttpException http) http.Call.Response?.Dispose();
            Items.Clear();
            HasMore = false;
            Summary = null;
            SummaryFailed = true;
            return false;
        }
    }

    public async Task LoadAsync(int page, CancellationToken token)
    {
        var result = await repository.ListAsync(module, page, Active, token, OutOfStock, Search, LowStock);
        if (page == 1)
        {
            Items.Clear();
            try
            {
                Summary = await repository.GetSummaryAsync(module, token, Search);
                SummaryFailed = false;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                if (exception is FlurlHttpException httpException) httpException.Call.Response?.Dispose();
                Summary = null;
                SummaryFailed = true;
            }
        }

        var ids = Items.Select(item => item.Id).ToHashSet();
        foreach (var item in result.Items)
        {
            if (ids.Add(item.Id))
            {
                Items.Add(item with { Module = module });
            }
        }

        Page = result.Page;
        HasMore = result.HasNextPage;
    }
}
