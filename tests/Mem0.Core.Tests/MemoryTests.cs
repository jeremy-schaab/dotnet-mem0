using Mem0.Embeddings;
using Mem0.Graph;
using Mem0.History;
using Mem0.Llm;
using Mem0.Prompts;
using Mem0.VectorStores;

namespace Mem0.Core.Tests;

public class MemoryTests
{
    /// <summary>
    /// Build a Memory whose LLM is scripted per prompt kind, with fully in-memory stores.
    /// </summary>
    private static (Memory memory, MockLanguageModel llm) Build(
        MemoryConfig? config = null,
        Func<string, string>? extractFacts = null,
        Func<string, string>? reconcile = null,
        Func<string, string>? graph = null)
    {
        config ??= new MemoryConfig { HistoryDbPath = ":memory:" };
        var llm = new MockLanguageModel
        {
            Responder = (messages, _) =>
            {
                var system = messages[0].Content;
                var user = messages.Count > 1 ? messages[1].Content : "";

                if (system.StartsWith("You are a Personal Information Organizer"))
                    return extractFacts?.Invoke(user) ?? DefaultFacts(user);
                if (system.StartsWith("You are a smart memory manager"))
                    return reconcile?.Invoke(user) ?? "{\"memory\":[]}";
                if (system.StartsWith("Extract entities"))
                    return graph?.Invoke(user) ?? "{\"entities\":[]}";
                return "{}";
            }
        };

        var memory = new Memory(
            config,
            llm,
            new HashEmbedder(512),
            new InMemoryVectorStore(),
            new InMemoryHistoryStore(),
            config.Graph.Enabled ? new InMemoryGraphStore() : null);

        return (memory, llm);
    }

    private static string DefaultFacts(string conversation)
    {
        var facts = conversation.Split('\n')
            .Select(l => l.Contains(':') ? l[(l.IndexOf(':') + 1)..].Trim() : l.Trim())
            .Where(l => l.Length > 0)
            .Select(l => System.Text.Json.JsonSerializer.Serialize(l));
        return $"{{\"facts\":[{string.Join(",", facts)}]}}";
    }

    private static string Facts(params string[] facts) =>
        $"{{\"facts\":[{string.Join(",", facts.Select(f => System.Text.Json.JsonSerializer.Serialize(f)))}]}}";

    [Fact]
    public async Task Add_V3_ExtractsAndStoresFacts()
    {
        var (memory, _) = Build(extractFacts: _ => Facts("Loves hiking", "Lives in Seattle"));
        var session = MemorySession.ForUser("alice");

        var result = await memory.AddAsync("I love hiking and live in Seattle", session);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, r => Assert.Equal(MemoryEvent.Add, r.Event));

        var all = await memory.GetAllAsync(session);
        Assert.Equal(2, all.Count);
        Assert.Contains(all, m => m.Memory == "Loves hiking");
    }

    [Fact]
    public async Task Add_V3_SkipsExactDuplicates()
    {
        var (memory, _) = Build(extractFacts: _ => Facts("Loves hiking"));
        var session = MemorySession.ForUser("alice");

        await memory.AddAsync("I love hiking", session);
        var second = await memory.AddAsync("I love hiking", session);

        Assert.Single(second.Results);
        Assert.Equal(MemoryEvent.None, second.Results[0].Event);
        Assert.Single(await memory.GetAllAsync(session));
    }

    [Fact]
    public async Task Add_RecordsHistory()
    {
        var (memory, _) = Build(extractFacts: _ => Facts("Loves hiking"));
        var session = MemorySession.ForUser("alice");

        var result = await memory.AddAsync("I love hiking", session);
        var id = result.Results[0].Id;

        var history = await memory.HistoryAsync(id);
        Assert.Single(history);
        Assert.Equal(MemoryEvent.Add, history[0].Event);
        Assert.Equal("Loves hiking", history[0].NewMemory);
    }

    [Fact]
    public async Task Search_FindsRelevantMemory()
    {
        var (memory, _) = Build(extractFacts: _ => Facts("User enjoys playing tennis", "User dislikes cold weather"));
        var session = MemorySession.ForUser("bob");
        await memory.AddAsync("...", session);

        var hits = await memory.SearchAsync("what sports does the user enjoy playing tennis", session, limit: 1);

        Assert.Single(hits);
        Assert.Equal("User enjoys playing tennis", hits[0].Memory);
        Assert.NotNull(hits[0].Score);
    }

    [Fact]
    public async Task Memories_AreScopedByUser()
    {
        var (memory, _) = Build(extractFacts: _ => Facts("Secret for alice"));
        await memory.AddAsync("x", MemorySession.ForUser("alice"));

        var bobMemories = await memory.GetAllAsync(MemorySession.ForUser("bob"));
        Assert.Empty(bobMemories);
    }

    [Fact]
    public async Task Update_ChangesTextAndRecordsHistory()
    {
        var (memory, _) = Build(extractFacts: _ => Facts("Likes coffee"));
        var session = MemorySession.ForUser("alice");
        var id = (await memory.AddAsync("x", session)).Results[0].Id;

        var updated = await memory.UpdateAsync(id, "Likes espresso");
        Assert.Equal(MemoryEvent.Update, updated.Event);
        Assert.Equal("Likes coffee", updated.PreviousMemory);

        var got = await memory.GetAsync(id);
        Assert.Equal("Likes espresso", got!.Memory);

        var history = await memory.HistoryAsync(id);
        Assert.Equal(2, history.Count);
        Assert.Equal(MemoryEvent.Update, history[1].Event);
    }

    [Fact]
    public async Task Delete_RemovesMemory()
    {
        var (memory, _) = Build(extractFacts: _ => Facts("Temporary fact"));
        var session = MemorySession.ForUser("alice");
        var id = (await memory.AddAsync("x", session)).Results[0].Id;

        await memory.DeleteAsync(id);
        Assert.Null(await memory.GetAsync(id));
    }

    [Fact]
    public async Task DeleteAll_ClearsSession()
    {
        var (memory, _) = Build(extractFacts: _ => Facts("Fact one", "Fact two"));
        var session = MemorySession.ForUser("alice");
        await memory.AddAsync("x", session);

        var deleted = await memory.DeleteAllAsync(session);
        Assert.Equal(2, deleted);
        Assert.Empty(await memory.GetAllAsync(session));
    }

    [Fact]
    public async Task Add_WithoutInference_StoresRawMessage()
    {
        var (memory, llm) = Build();
        var session = MemorySession.ForUser("alice");

        var result = await memory.AddAsync("just store this verbatim", session, inferFacts: false);

        Assert.Single(result.Results);
        Assert.Equal("just store this verbatim", result.Results[0].Memory);
        Assert.Empty(llm.Calls); // no LLM call when inference is disabled
    }

    [Fact]
    public async Task Add_V11_ReconcilesWithUpdateEvent()
    {
        var config = new MemoryConfig { Version = "v1.1", HistoryDbPath = ":memory:" };
        var (memory, _) = Build(config, extractFacts: _ => Facts("Name is Alice"));
        var session = MemorySession.ForUser("alice");

        // First add establishes the memory (reconcile with empty existing -> ADD).
        var (memory2, _) = Build(config,
            extractFacts: _ => Facts("Name is Alice"),
            reconcile: user =>
            {
                // If no existing memory, ADD; otherwise UPDATE the first id we see.
                if (user.Contains("(none)"))
                    return "{\"memory\":[{\"id\":\"\",\"text\":\"Name is Alice\",\"event\":\"ADD\"}]}";
                var id = ExtractFirstId(user);
                return $"{{\"memory\":[{{\"id\":\"{id}\",\"text\":\"Name is Alice Smith\",\"event\":\"UPDATE\"}}]}}";
            });

        var first = await memory2.AddAsync("x", session);
        Assert.Equal(MemoryEvent.Add, first.Results[0].Event);

        var second = await memory2.AddAsync("x", session);
        Assert.Equal(MemoryEvent.Update, second.Results[0].Event);

        var all = await memory2.GetAllAsync(session);
        Assert.Single(all);
        Assert.Equal("Name is Alice Smith", all[0].Memory);
    }

    [Fact]
    public async Task Graph_ExtractsAndStoresRelations()
    {
        var config = new MemoryConfig { HistoryDbPath = ":memory:", Graph = new GraphStore { Enabled = true } };
        var (memory, _) = Build(config,
            extractFacts: _ => Facts("Alice works at Acme"),
            graph: _ => "{\"entities\":[{\"source\":\"alice\",\"relationship\":\"works_at\",\"destination\":\"acme\"}]}");
        var session = MemorySession.ForUser("alice");

        var result = await memory.AddAsync("Alice works at Acme", session);

        Assert.Single(result.Relations);
        Assert.Equal("works_at", result.Relations[0].Relationship);
    }

    private static string ExtractFirstId(string updatePrompt)
    {
        // Lines look like: "- id: <guid> | memory: ..."
        foreach (var line in updatePrompt.Split('\n'))
        {
            var idx = line.IndexOf("id: ", StringComparison.Ordinal);
            if (idx >= 0)
            {
                var rest = line[(idx + 4)..].Trim();
                var end = rest.IndexOf(' ');
                return end > 0 ? rest[..end] : rest;
            }
        }
        return "";
    }
}
