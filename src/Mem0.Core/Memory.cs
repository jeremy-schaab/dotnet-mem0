using System.Security.Cryptography;
using System.Text;
using Mem0.Configuration;
using Mem0.Embeddings;
using Mem0.Graph;
using Mem0.History;
using Mem0.Internal;
using Mem0.Llm;
using Mem0.Models;
using Mem0.Prompts;
using Mem0.VectorStores;

namespace Mem0;

/// <summary>
/// The mem0 memory layer. Coordinates an <see cref="ILanguageModel"/>,
/// <see cref="IEmbedder"/>, <see cref="IVectorStore"/>, <see cref="IHistoryStore"/>
/// and an optional <see cref="IGraphStore"/> to extract, store and retrieve memories.
/// </summary>
public sealed class Memory : IMemory
{
    private const string KeyData = "data";
    private const string KeyHash = "hash";
    private const string KeyCreatedAt = "created_at";
    private const string KeyUpdatedAt = "updated_at";
    private const string KeyActorId = "actor_id";
    private const string KeyRole = "role";

    private static readonly HashSet<string> ReservedKeys = new(StringComparer.Ordinal)
    {
        KeyData, KeyHash, KeyCreatedAt, KeyUpdatedAt, KeyActorId, KeyRole,
        "user_id", "agent_id", "run_id"
    };

    private readonly MemoryConfig _config;
    private readonly ILanguageModel _llm;
    private readonly IEmbedder _embedder;
    private readonly IVectorStore _vectorStore;
    private readonly IHistoryStore _history;
    private readonly IGraphStore? _graph;

    public Memory(
        MemoryConfig config,
        ILanguageModel llm,
        IEmbedder embedder,
        IVectorStore vectorStore,
        IHistoryStore history,
        IGraphStore? graph = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _llm = llm ?? throw new ArgumentNullException(nameof(llm));
        _embedder = embedder ?? throw new ArgumentNullException(nameof(embedder));
        _vectorStore = vectorStore ?? throw new ArgumentNullException(nameof(vectorStore));
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _graph = config.Graph.Enabled ? graph : null;
    }

    /// <summary>Build a fully in-memory, offline <see cref="Memory"/> for tests and demos.</summary>
    public static Memory CreateInMemory(MemoryConfig? config = null)
    {
        config ??= new MemoryConfig { HistoryDbPath = ":memory:" };
        var embedder = new HashEmbedder(config.Embedder.Dimensions > 0 ? config.Embedder.Dimensions : 256);
        return new Memory(
            config,
            new MockLanguageModel(),
            embedder,
            new InMemoryVectorStore(),
            new InMemoryHistoryStore(),
            config.Graph.Enabled ? new InMemoryGraphStore() : null);
    }

    public Task<AddResult> AddAsync(string content, MemorySession session, bool inferFacts = true, CancellationToken cancellationToken = default)
        => AddAsync(new[] { Message.User(content) }, session, inferFacts, cancellationToken);

    public async Task<AddResult> AddAsync(
        IReadOnlyList<Message> messages,
        MemorySession session,
        bool inferFacts = true,
        CancellationToken cancellationToken = default)
    {
        session.Validate();
        var now = DateTimeOffset.UtcNow;

        List<string> facts = inferFacts
            ? await ExtractFactsAsync(messages, cancellationToken).ConfigureAwait(false)
            : messages.Where(m => !string.IsNullOrWhiteSpace(m.Content)).Select(m => m.Content.Trim()).ToList();

        var results = facts.Count == 0
            ? new List<MemoryActionResult>()
            : await ApplyFactsAsync(facts, session, now, cancellationToken).ConfigureAwait(false);

        var relations = _graph is not null
            ? await UpdateGraphAsync(messages, facts, session, cancellationToken).ConfigureAwait(false)
            : Array.Empty<GraphRelation>();

        return new AddResult { Results = results, Relations = relations };
    }

    private async Task<List<string>> ExtractFactsAsync(IReadOnlyList<Message> messages, CancellationToken ct)
    {
        var conversation = string.Join("\n", messages.Select(m => $"{m.Role}: {m.Content}"));
        var systemPrompt = _config.CustomFactExtractionPrompt ?? MemoryPrompts.FactExtraction;
        var prompt = new List<Message>
        {
            Message.System(systemPrompt),
            Message.User(conversation)
        };
        var raw = await _llm.GenerateAsync(prompt, jsonMode: true, ct).ConfigureAwait(false);
        return LlmJson.ParseFacts(raw);
    }

    private async Task<List<MemoryActionResult>> ApplyFactsAsync(
        List<string> facts,
        MemorySession session,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var filters = session.ToFilters();

        // Gather existing candidate memories relevant to the new facts.
        var candidates = new Dictionary<string, string>(); // id -> text
        foreach (var fact in facts)
        {
            var vector = await _embedder.EmbedAsync(fact, "add", ct).ConfigureAwait(false);
            var hits = await _vectorStore.SearchAsync(vector, _config.ReconcileTopK, filters, ct).ConfigureAwait(false);
            foreach (var hit in hits)
                candidates[hit.Id] = hit.Payload.TryGetValue(KeyData, out var d) ? d?.ToString() ?? "" : "";
        }

        return _config.Version.StartsWith("v3", StringComparison.OrdinalIgnoreCase)
            ? await ApplyAddOnlyAsync(facts, candidates, session, now, ct).ConfigureAwait(false)
            : await ApplyReconcileAsync(facts, candidates, session, now, ct).ConfigureAwait(false);
    }

    /// <summary>v3 algorithm: single-pass, ADD-only. Facts accumulate; exact duplicates are skipped.</summary>
    private async Task<List<MemoryActionResult>> ApplyAddOnlyAsync(
        List<string> facts,
        Dictionary<string, string> candidates,
        MemorySession session,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var existingNormalized = new HashSet<string>(candidates.Values.Select(Normalize));
        var results = new List<MemoryActionResult>();

        foreach (var fact in facts.Distinct())
        {
            if (existingNormalized.Contains(Normalize(fact)))
            {
                results.Add(new MemoryActionResult { Memory = fact, Event = MemoryEvent.None });
                continue;
            }
            existingNormalized.Add(Normalize(fact));
            results.Add(await CreateMemoryAsync(fact, session, now, ct).ConfigureAwait(false));
        }
        return results;
    }

    /// <summary>v1.1 algorithm: a second LLM call decides ADD/UPDATE/DELETE/NONE per fact.</summary>
    private async Task<List<MemoryActionResult>> ApplyReconcileAsync(
        List<string> facts,
        Dictionary<string, string> candidates,
        MemorySession session,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var systemPrompt = _config.CustomUpdateMemoryPrompt ?? MemoryPrompts.UpdateMemory;
        var userPrompt = MemoryPrompts.BuildUpdatePrompt(
            candidates.Select(kv => (kv.Key, kv.Value)), facts);

        var raw = await _llm.GenerateAsync(
            new[] { Message.System(systemPrompt), Message.User(userPrompt) }, jsonMode: true, ct).ConfigureAwait(false);

        var actions = LlmJson.ParseMemoryActions(raw);
        var results = new List<MemoryActionResult>();

        foreach (var action in actions)
        {
            switch (action.Event)
            {
                case "ADD":
                    if (!string.IsNullOrWhiteSpace(action.Text))
                        results.Add(await CreateMemoryAsync(action.Text, session, now, ct).ConfigureAwait(false));
                    break;

                case "UPDATE":
                    if (!string.IsNullOrWhiteSpace(action.Id) && candidates.ContainsKey(action.Id))
                        results.Add(await UpdateMemoryInternalAsync(action.Id, action.Text, now, ct).ConfigureAwait(false));
                    break;

                case "DELETE":
                    if (!string.IsNullOrWhiteSpace(action.Id) && candidates.TryGetValue(action.Id, out var old))
                    {
                        await DeleteInternalAsync(action.Id, old, now, ct).ConfigureAwait(false);
                        results.Add(new MemoryActionResult { Id = action.Id, Memory = old, Event = MemoryEvent.Delete });
                    }
                    break;

                default:
                    results.Add(new MemoryActionResult { Id = action.Id, Memory = action.Text, Event = MemoryEvent.None });
                    break;
            }
        }
        return results;
    }

    private async Task<MemoryActionResult> CreateMemoryAsync(string text, MemorySession session, DateTimeOffset now, CancellationToken ct)
    {
        var id = Guid.NewGuid().ToString();
        var vector = await _embedder.EmbedAsync(text, "add", ct).ConfigureAwait(false);
        var payload = BuildPayload(id, text, session, now, now);

        await _vectorStore.InsertAsync(new[] { new VectorRecord(id, vector, payload) }, ct).ConfigureAwait(false);
        _history.Add(id, null, text, MemoryEvent.Add, now, null, false, session.ActorId);

        return new MemoryActionResult { Id = id, Memory = text, Event = MemoryEvent.Add };
    }

    private async Task<MemoryActionResult> UpdateMemoryInternalAsync(string id, string text, DateTimeOffset now, CancellationToken ct)
    {
        var existing = await _vectorStore.GetAsync(id, ct).ConfigureAwait(false);
        var old = existing?.Payload.TryGetValue(KeyData, out var d) == true ? d?.ToString() : null;

        var vector = await _embedder.EmbedAsync(text, "update", ct).ConfigureAwait(false);
        var payload = existing is not null
            ? new Dictionary<string, object?>(existing.Payload)
            : new Dictionary<string, object?>();
        payload[KeyData] = text;
        payload[KeyHash] = Hash(text);
        payload[KeyUpdatedAt] = now.ToString("o");

        await _vectorStore.UpdateAsync(id, vector, payload, ct).ConfigureAwait(false);
        _history.Add(id, old, text, MemoryEvent.Update, now, now);

        return new MemoryActionResult { Id = id, Memory = text, Event = MemoryEvent.Update, PreviousMemory = old };
    }

    private async Task DeleteInternalAsync(string id, string? old, DateTimeOffset now, CancellationToken ct)
    {
        await _vectorStore.DeleteAsync(id, ct).ConfigureAwait(false);
        _history.Add(id, old, null, MemoryEvent.Delete, now, now, isDeleted: true);
    }

    public async Task<IReadOnlyList<MemoryItem>> SearchAsync(
        string query,
        MemorySession session,
        int limit = 10,
        double? scoreThreshold = null,
        CancellationToken cancellationToken = default)
    {
        session.Validate();
        var vector = await _embedder.EmbedAsync(query, "search", cancellationToken).ConfigureAwait(false);
        var hits = await _vectorStore.SearchAsync(vector, limit, session.ToFilters(), cancellationToken).ConfigureAwait(false);

        return hits
            .Where(h => scoreThreshold is null || (h.Score ?? 0) >= scoreThreshold)
            .Select(ToMemoryItem)
            .ToList();
    }

    public async Task<MemoryItem?> GetAsync(string memoryId, CancellationToken cancellationToken = default)
    {
        var record = await _vectorStore.GetAsync(memoryId, cancellationToken).ConfigureAwait(false);
        return record is null ? null : ToMemoryItem(record);
    }

    public async Task<IReadOnlyList<MemoryItem>> GetAllAsync(MemorySession session, int limit = 100, CancellationToken cancellationToken = default)
    {
        session.Validate();
        var records = await _vectorStore.ListAsync(session.ToFilters(), limit, cancellationToken).ConfigureAwait(false);
        return records.Select(ToMemoryItem).ToList();
    }

    public async Task<MemoryActionResult> UpdateAsync(string memoryId, string text, CancellationToken cancellationToken = default)
    {
        _ = await _vectorStore.GetAsync(memoryId, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Memory '{memoryId}' was not found.");
        return await UpdateMemoryInternalAsync(memoryId, text, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string memoryId, CancellationToken cancellationToken = default)
    {
        var existing = await _vectorStore.GetAsync(memoryId, cancellationToken).ConfigureAwait(false);
        var old = existing?.Payload.TryGetValue(KeyData, out var d) == true ? d?.ToString() : null;
        await DeleteInternalAsync(memoryId, old, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> DeleteAllAsync(MemorySession session, CancellationToken cancellationToken = default)
    {
        session.Validate();
        var now = DateTimeOffset.UtcNow;
        var records = await _vectorStore.ListAsync(session.ToFilters(), int.MaxValue, cancellationToken).ConfigureAwait(false);
        foreach (var record in records)
        {
            var old = record.Payload.TryGetValue(KeyData, out var d) ? d?.ToString() : null;
            await DeleteInternalAsync(record.Id, old, now, cancellationToken).ConfigureAwait(false);
        }

        if (_graph is not null)
            await _graph.DeleteAllAsync(session.ToFilters(), cancellationToken).ConfigureAwait(false);

        return records.Count;
    }

    public Task<IReadOnlyList<HistoryEntry>> HistoryAsync(string memoryId, CancellationToken cancellationToken = default)
        => Task.FromResult(_history.Get(memoryId));

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await _vectorStore.ResetAsync(cancellationToken).ConfigureAwait(false);
        _history.Reset();
    }

    private async Task<IReadOnlyList<GraphRelation>> UpdateGraphAsync(
        IReadOnlyList<Message> messages,
        List<string> facts,
        MemorySession session,
        CancellationToken ct)
    {
        var text = facts.Count > 0
            ? string.Join("\n", facts)
            : string.Join("\n", messages.Select(m => m.Content));

        var raw = await _llm.GenerateAsync(
            new[] { Message.System(MemoryPrompts.GraphExtraction), Message.User(text) }, jsonMode: true, ct)
            .ConfigureAwait(false);

        var scope = session.ToFilters();
        var relations = LlmJson.ParseRelations(raw)
            .Select(r => new GraphRelation
            {
                Source = r.Source,
                Relationship = r.Relationship,
                Destination = r.Destination,
                Scope = new Dictionary<string, object?>(scope)
            })
            .ToList();

        if (relations.Count > 0)
            await _graph!.AddAsync(relations, ct).ConfigureAwait(false);

        return relations;
    }

    private Dictionary<string, object?> BuildPayload(string id, string text, MemorySession session, DateTimeOffset created, DateTimeOffset updated)
    {
        var payload = new Dictionary<string, object?>
        {
            [KeyData] = text,
            [KeyHash] = Hash(text),
            [KeyCreatedAt] = created.ToString("o"),
            [KeyUpdatedAt] = updated.ToString("o")
        };

        if (!string.IsNullOrWhiteSpace(session.UserId)) payload["user_id"] = session.UserId;
        if (!string.IsNullOrWhiteSpace(session.AgentId)) payload["agent_id"] = session.AgentId;
        if (!string.IsNullOrWhiteSpace(session.RunId)) payload["run_id"] = session.RunId;
        if (!string.IsNullOrWhiteSpace(session.ActorId)) payload[KeyActorId] = session.ActorId;

        foreach (var (key, value) in session.Metadata)
            if (!ReservedKeys.Contains(key)) payload[key] = value;

        return payload;
    }

    private static MemoryItem ToMemoryItem(VectorRecord record)
    {
        var p = record.Payload;
        var item = new MemoryItem
        {
            Id = record.Id,
            Memory = Get(p, KeyData) ?? string.Empty,
            Hash = Get(p, KeyHash),
            Score = record.Score,
            UserId = Get(p, "user_id"),
            AgentId = Get(p, "agent_id"),
            RunId = Get(p, "run_id"),
            ActorId = Get(p, KeyActorId),
            Role = Get(p, KeyRole),
            CreatedAt = ParseDate(Get(p, KeyCreatedAt)),
            UpdatedAt = ParseDate(Get(p, KeyUpdatedAt))
        };

        foreach (var (key, value) in p)
            if (!ReservedKeys.Contains(key)) item.Metadata[key] = value;

        return item;
    }

    private static string? Get(IReadOnlyDictionary<string, object?> p, string key) =>
        p.TryGetValue(key, out var v) ? v?.ToString() : null;

    private static DateTimeOffset? ParseDate(string? s) =>
        DateTimeOffset.TryParse(s, out var dt) ? dt : null;

    private static string Normalize(string s) => s.Trim().ToLowerInvariant();

    private static string Hash(string text)
    {
        Span<byte> bytes = stackalloc byte[16];
        MD5.HashData(Encoding.UTF8.GetBytes(text), bytes);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
