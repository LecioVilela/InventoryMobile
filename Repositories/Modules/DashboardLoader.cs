using Flurl.Http;

namespace InventoryMobile.Repositories.Modules;

public enum DashboardStatus
{
    Empty,
    Ready,
    Error
}

public sealed record DashboardResult<T>(DashboardStatus Status, T? Value);

public sealed class DashboardLoader(ModuleRepository repository)
{
    public async Task<DashboardResult<ModuleSummaryResponse>> LoadStockAsync(CancellationToken token)
    {
        try
        {
            var summary = await repository.GetSummaryAsync(InventoryModule.Stock, token);
            return new(summary.OutOfStockCount == 0 && summary.LowStockCount == 0
                ? DashboardStatus.Empty : DashboardStatus.Ready, summary);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            if (exception is FlurlHttpException httpException) httpException.Call.Response?.Dispose();
            return new(DashboardStatus.Error, null);
        }
    }

    public async Task<DashboardResult<IReadOnlyList<RecentMovementResponse>>> LoadMovementsAsync(CancellationToken token)
    {
        try
        {
            var movements = await repository.GetRecentStockMovementsAsync(token);
            return new(movements.Count == 0 ? DashboardStatus.Empty : DashboardStatus.Ready, movements);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            if (exception is FlurlHttpException httpException) httpException.Call.Response?.Dispose();
            return new(DashboardStatus.Error, null);
        }
    }
}
