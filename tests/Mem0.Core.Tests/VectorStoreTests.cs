using Mem0.VectorStores;

namespace Mem0.Core.Tests;

public class VectorStoreTests
{
    [Fact]
    public void CosineSimilarity_IdenticalVectors_IsOne()
    {
        var v = new[] { 0.1f, 0.2f, 0.3f };
        Assert.Equal(1.0, VectorMath.CosineSimilarity(v, v), 6);
    }

    [Fact]
    public void CosineSimilarity_OrthogonalVectors_IsZero()
    {
        Assert.Equal(0.0, VectorMath.CosineSimilarity(new[] { 1f, 0f }, new[] { 0f, 1f }), 6);
    }

    [Fact]
    public async Task Search_RanksNearestVectorFirst_AndAppliesFilters()
    {
        var store = new InMemoryVectorStore();
        await store.InsertAsync(new[]
        {
            new VectorRecord("a", new[] { 1f, 0f }, new() { ["user_id"] = "u1" }),
            new VectorRecord("b", new[] { 0f, 1f }, new() { ["user_id"] = "u1" }),
            new VectorRecord("c", new[] { 1f, 0f }, new() { ["user_id"] = "u2" }),
        });

        var results = await store.SearchAsync(new[] { 1f, 0f }, limit: 10,
            filters: new Dictionary<string, object?> { ["user_id"] = "u1" });

        Assert.Equal(2, results.Count);         // "c" excluded by filter
        Assert.Equal("a", results[0].Id);       // nearest to the query
        Assert.True(results[0].Score > results[1].Score);
    }

    [Fact]
    public async Task Update_And_Delete_Work()
    {
        var store = new InMemoryVectorStore();
        await store.InsertAsync(new[] { new VectorRecord("a", new[] { 1f, 0f }, new() { ["data"] = "old" }) });

        await store.UpdateAsync("a", new[] { 0f, 1f }, new() { ["data"] = "new" });
        var got = await store.GetAsync("a");
        Assert.Equal("new", got!.Payload["data"]);

        await store.DeleteAsync("a");
        Assert.Null(await store.GetAsync("a"));
    }
}
