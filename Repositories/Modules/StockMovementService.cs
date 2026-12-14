namespace InventoryMobile.Repositories.Modules;

public enum MovementOutcome { Saved, LowStock, Emptied, Cancelled, InvalidAmount, Changed, Rejected, Unauthorized, Unconfirmed, Queued }

public sealed class StockMovementService(ModuleRepository repository)
{
    public async Task<MovementOutcome> RecordAsync(ModuleItem item, string operation, string text,
        Func<Task<bool>> confirmEmpty, Func<Task<bool>> confirmRetry, CancellationToken token, string? reason = null, Func<PendingMovement,Task<bool>>? queue = null)
    {
        if (!int.TryParse(text, out var input))
        {
            return MovementOutcome.InvalidAmount;
        }

        int? quantity = operation switch
        {
            "Remove" => item.ResolveRemovalAmount(input),
            "Add" when input > 0 => input,
            "Adjust" when input >= 0 && (!item.IsBlocked || input >= item.Quantity) => input,
            _ => null
        };
        if (quantity is not int amount) return MovementOutcome.InvalidAmount;
        if (input == 0 && !await confirmEmpty()) return MovementOutcome.Cancelled;

        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (reason is { Length: > 160 } || reason?.Contains('\0') == true) return MovementOutcome.Rejected;

        var operationId = Guid.NewGuid();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await repository.MoveStockAsync(item, operationId, operation, amount, token, reason);
                var balance = operation switch
                {
                    "Adjust" => amount,
                    "Remove" => item.Quantity - amount,
                    _ => item.Quantity + amount
                };
                if (balance == 0) return MovementOutcome.Emptied;
                return item.IsLowAt(balance) ? MovementOutcome.LowStock : MovementOutcome.Saved;
            }
            catch (ModuleWriteException exception)
            {
                token.ThrowIfCancellationRequested();
                switch (exception.StatusCode)
                {
                    case 401 or 403: return MovementOutcome.Unauthorized;
                    case 404 or 412: return MovementOutcome.Changed;
                    case 400 or 405 or 409: return MovementOutcome.Rejected;
                }
            }

            if (!await confirmRetry())
            {
                if (queue != null && await queue(new PendingMovement(item.Id,item.Name,item.Version,operationId,operation,amount,reason)))
                    return MovementOutcome.Queued;
                return MovementOutcome.Unconfirmed;
            }
        }
    }
}
