using Mem0.History;

namespace Mem0.Core.Tests;

public class HistoryTests
{
    [Fact]
    public void SqliteHistory_PersistsAndOrdersEntries()
    {
        using var store = new SqliteHistoryStore(":memory:");
        var t0 = DateTimeOffset.UtcNow;

        store.Add("m1", null, "first", MemoryEvent.Add, t0);
        store.Add("m1", "first", "second", MemoryEvent.Update, t0.AddSeconds(1), t0.AddSeconds(1));
        store.Add("m2", null, "other", MemoryEvent.Add, t0);

        var history = store.Get("m1");
        Assert.Equal(2, history.Count);
        Assert.Equal(MemoryEvent.Add, history[0].Event);
        Assert.Equal(MemoryEvent.Update, history[1].Event);
        Assert.Equal("first", history[1].OldMemory);

        Assert.Single(store.Get("m2"));
    }

    [Fact]
    public void SqliteHistory_Reset_ClearsAll()
    {
        using var store = new SqliteHistoryStore(":memory:");
        store.Add("m1", null, "x", MemoryEvent.Add, DateTimeOffset.UtcNow);
        store.Reset();
        Assert.Empty(store.Get("m1"));
    }
}
