using System.Text.Json;

namespace InventoryMobile.Repositories.Modules;

public sealed record PendingMovement(Guid ProductId,string Name,Guid Version,Guid OperationId,string Operation,int Amount,string? Reason);

public sealed class MovementOutbox(Func<string,Task<string?>> read,Func<string,string,Task> write)
{
    private static readonly SemaphoreSlim Gate = new(1,1);

    public async Task<List<PendingMovement>> Read(string key)
    {
        var text = await read(key);
        return text is null ? [] : JsonSerializer.Deserialize<List<PendingMovement>>(text) ?? throw new InvalidDataException();
    }

    public async Task Save(string key, PendingMovement item,bool remove = false)
    {
        await Gate.WaitAsync();
        try
        {
            var items = await Read(key);
            if (remove) items.RemoveAll(x => x.OperationId == item.OperationId);
            else if (!items.Contains(item))
            {
                if (items.Count >= 50 || items.Any(x => x.ProductId == item.ProductId || x.OperationId == item.OperationId))
                    throw new InvalidOperationException("Resolve pending movements first.");
                items.Add(item);
            }
            await write(key,JsonSerializer.Serialize(items));
        }
        finally { Gate.Release(); }
    }
}
