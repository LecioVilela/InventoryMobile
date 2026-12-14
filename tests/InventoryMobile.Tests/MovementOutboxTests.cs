using InventoryMobile.Repositories.Modules;

namespace InventoryMobile.Tests;

public sealed class MovementOutboxTests
{
    [Test]
    public async Task ScopedRetriesPreserveIdentityAndDoNotDuplicate()
    {
        var data = new Dictionary<string,string>();
        var queue = new MovementOutbox(key => Task.FromResult(data.GetValueOrDefault(key)),
            (key,text) => { data[key] = text; return Task.CompletedTask; });
        var record = new PendingMovement(Guid.NewGuid(),"Paper",Guid.NewGuid(),Guid.NewGuid(),"Remove",1,null);
        await queue.Save("one",record);
        await queue.Save("one",record);
        Assert.That(await queue.Read("two"),Is.Empty);
        Assert.That((await queue.Read("one")).Single(),Is.EqualTo(record));
        await Assert.ThatAsync(async () => await queue.Save("one",record with { OperationId = Guid.NewGuid() }),Throws.TypeOf<InvalidOperationException>());
        await queue.Save("one",record,true);
        Assert.That(await queue.Read("one"),Is.Empty);
    }
}
