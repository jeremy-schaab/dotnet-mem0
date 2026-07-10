using Mem0.Embeddings;
using Mem0.History;
using Mem0.Llm;
using Mem0.Models;
using Mem0.VectorStores;

namespace Mem0.Core.Tests;

/// <summary>
/// Live integration tests against SQL Server 2025/2026. They run only when the
/// MEM0_SQL_TEST_CONNECTION environment variable points at a reachable server
/// with the native VECTOR type; otherwise they no-op so the offline suite stays green.
/// </summary>
public class SqlServerIntegrationTests
{
    private static string? Conn => Environment.GetEnvironmentVariable("MEM0_SQL_TEST_CONNECTION");
    private static bool Enabled => !string.IsNullOrWhiteSpace(Conn);

    private static VectorStoreConfig StoreConfig(string table) => new()
    {
        Provider = "sqlserver",
        ConnectionString = Conn,
        CollectionName = table,
        Dimensions = 512
    };

    [Fact]
    public async Task VectorStore_Insert_Search_Update_Delete_RoundTrip()
    {
        if (!Enabled) return;

        var store = new SqlServerVectorStore(StoreConfig("mem0_itest_vec"));
        await store.ResetAsync();

        var embedder = new HashEmbedder(512);
        var v1 = await embedder.EmbedAsync("the user loves playing tennis");
        var v2 = await embedder.EmbedAsync("quarterly financial report deadlines");

        await store.InsertAsync(new[]
        {
            new VectorRecord("1", v1, new() { ["data"] = "loves tennis", ["user_id"] = "alice" }),
            new VectorRecord("2", v2, new() { ["data"] = "finance stuff", ["user_id"] = "alice" }),
            new VectorRecord("3", v1, new() { ["data"] = "other user", ["user_id"] = "bob" }),
        });

        // Scoped cosine search returns the nearest alice record first.
        var query = await embedder.EmbedAsync("what sport does the user enjoy tennis");
        var hits = await store.SearchAsync(query, 10, new Dictionary<string, object?> { ["user_id"] = "alice" });

        Assert.Equal(2, hits.Count);                 // bob excluded by filter
        Assert.Equal("1", hits[0].Id);               // tennis is nearest
        Assert.True(hits[0].Score > hits[1].Score);
        Assert.Equal("loves tennis", hits[0].Payload["data"]);

        // Get + Update.
        var got = await store.GetAsync("1");
        Assert.NotNull(got);
        Assert.Equal(512, got!.Vector.Length);       // vector round-tripped through VECTOR column

        await store.UpdateAsync("1", v2, new Dictionary<string, object?> { ["data"] = "now likes finance", ["user_id"] = "alice" });
        Assert.Equal("now likes finance", (await store.GetAsync("1"))!.Payload["data"]);

        // Delete.
        await store.DeleteAsync("1");
        Assert.Null(await store.GetAsync("1"));

        await store.ResetAsync();
        Assert.Empty(await store.ListAsync(new Dictionary<string, object?> { ["user_id"] = "alice" }));
    }

    [Fact]
    public void HistoryStore_PersistsAndOrders()
    {
        if (!Enabled) return;

        var store = new SqlServerHistoryStore(Conn!, "mem0_itest_hist");
        store.Reset();
        var t0 = DateTimeOffset.UtcNow;

        store.Add("m1", null, "first", MemoryEvent.Add, t0);
        store.Add("m1", "first", "second", MemoryEvent.Update, t0.AddSeconds(1), t0.AddSeconds(1));

        var history = store.Get("m1");
        Assert.Equal(2, history.Count);
        Assert.Equal(MemoryEvent.Add, history[0].Event);
        Assert.Equal(MemoryEvent.Update, history[1].Event);
        Assert.Equal("first", history[1].OldMemory);
        store.Reset();
    }

    [Fact]
    public async Task FullMemoryPipeline_OnSqlServer()
    {
        if (!Enabled) return;

        var config = new MemoryConfig
        {
            Version = "v3",
            HistoryConnectionString = Conn,
            VectorStore = StoreConfig("mem0_itest_full")
        };
        var store = new SqlServerVectorStore(config.VectorStore);
        await store.ResetAsync();

        var llm = new MockLanguageModel
        {
            Responder = (messages, _) =>
                "{\"facts\":[\"User enjoys hiking\",\"User lives in Seattle\"]}"
        };

        var memory = new Memory(config, llm, new HashEmbedder(512), store,
            new SqlServerHistoryStore(Conn!, "mem0_itest_full_hist"));

        var session = MemorySession.ForUser("carol");
        var result = await memory.AddAsync("I enjoy hiking and live in Seattle", session);
        Assert.Equal(2, result.Results.Count);

        var hits = await memory.SearchAsync("where does the user live Seattle", session, limit: 1);
        Assert.Single(hits);
        Assert.Contains("Seattle", hits[0].Memory);

        await memory.DeleteAllAsync(session);
        Assert.Empty(await memory.GetAllAsync(session));
    }
}
