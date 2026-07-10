using Mem0;
using Mem0.Configuration;
using Mem0.Models;

var builder = WebApplication.CreateBuilder(args);

// Use snake_case on the wire to match mem0's REST conventions (user_id, run_id, ...).
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.PropertyNameCaseInsensitive = true;
});

// Build a MemoryConfig from environment variables. With no configuration the
// server runs fully offline (mock LLM + hash embedder + in-memory stores).
builder.Services.AddSingleton<IMemory>(_ =>
{
    var config = new MemoryConfig
    {
        Version = Environment.GetEnvironmentVariable("MEM0_VERSION") ?? "v3",
        HistoryDbPath = Environment.GetEnvironmentVariable("MEM0_HISTORY_DB") ?? ":memory:"
    };

    var openAiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
    if (!string.IsNullOrWhiteSpace(openAiKey))
    {
        config.Llm.Provider = "openai";
        config.Llm.Model = Environment.GetEnvironmentVariable("MEM0_LLM_MODEL") ?? "gpt-5-mini";
        config.Embedder.Provider = "openai";
        config.Embedder.Model = Environment.GetEnvironmentVariable("MEM0_EMBED_MODEL") ?? "text-embedding-3-small";
    }

    if (string.Equals(Environment.GetEnvironmentVariable("MEM0_GRAPH"), "true", StringComparison.OrdinalIgnoreCase))
        config.Graph.Enabled = true;

    return MemoryFactory.Create(config);
});

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { name = "Mem0.Server", status = "ok" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

// Add memories from a conversation.
app.MapPost("/memories", async (AddRequest request, IMemory memory, CancellationToken ct) =>
{
    var session = request.ToSession();
    if (session is null) return Results.BadRequest(new { error = "user_id, agent_id or run_id is required." });

    var messages = request.Messages is { Count: > 0 }
        ? request.Messages.Select(m => new Message(m.Role, m.Content)).ToList()
        : new List<Message> { Message.User(request.Text ?? string.Empty) };

    var result = await memory.AddAsync(messages, session, request.Infer ?? true, ct);
    return Results.Ok(new
    {
        results = result.Results.Select(r => new { id = r.Id, memory = r.Memory, @event = r.Event.ToString().ToUpperInvariant() }),
        relations = result.Relations.Select(r => new { source = r.Source, relationship = r.Relationship, destination = r.Destination })
    });
});

// Search memories.
app.MapPost("/search", async (SearchRequest request, IMemory memory, CancellationToken ct) =>
{
    var session = request.ToSession();
    if (session is null) return Results.BadRequest(new { error = "user_id, agent_id or run_id is required." });

    var hits = await memory.SearchAsync(request.Query ?? string.Empty, session, request.Limit ?? 10, request.ScoreThreshold, ct);
    return Results.Ok(new { results = hits.Select(Serialize) });
});

// List all memories in a session.
app.MapGet("/memories", async (string? user_id, string? agent_id, string? run_id, int? limit, IMemory memory, CancellationToken ct) =>
{
    var session = BuildSession(user_id, agent_id, run_id);
    if (session is null) return Results.BadRequest(new { error = "user_id, agent_id or run_id is required." });

    var all = await memory.GetAllAsync(session, limit ?? 100, ct);
    return Results.Ok(new { results = all.Select(Serialize) });
});

// Get a single memory.
app.MapGet("/memories/{id}", async (string id, IMemory memory, CancellationToken ct) =>
{
    var item = await memory.GetAsync(id, ct);
    return item is null ? Results.NotFound() : Results.Ok(Serialize(item));
});

// Get memory change history.
app.MapGet("/memories/{id}/history", async (string id, IMemory memory, CancellationToken ct) =>
{
    var history = await memory.HistoryAsync(id, ct);
    return Results.Ok(new
    {
        results = history.Select(h => new
        {
            id = h.Id,
            memory_id = h.MemoryId,
            old_memory = h.OldMemory,
            new_memory = h.NewMemory,
            @event = h.Event.ToString().ToUpperInvariant(),
            created_at = h.CreatedAt,
            is_deleted = h.IsDeleted
        })
    });
});

// Update a memory.
app.MapPut("/memories/{id}", async (string id, UpdateRequest request, IMemory memory, CancellationToken ct) =>
{
    try
    {
        var result = await memory.UpdateAsync(id, request.Text ?? string.Empty, ct);
        return Results.Ok(new { id = result.Id, memory = result.Memory, @event = result.Event.ToString().ToUpperInvariant() });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
});

// Delete a memory.
app.MapDelete("/memories/{id}", async (string id, IMemory memory, CancellationToken ct) =>
{
    await memory.DeleteAsync(id, ct);
    return Results.NoContent();
});

// Delete all memories in a session.
app.MapDelete("/memories", async (string? user_id, string? agent_id, string? run_id, IMemory memory, CancellationToken ct) =>
{
    var session = BuildSession(user_id, agent_id, run_id);
    if (session is null) return Results.BadRequest(new { error = "user_id, agent_id or run_id is required." });

    var count = await memory.DeleteAllAsync(session, ct);
    return Results.Ok(new { deleted = count });
});

app.Run();

static object Serialize(MemoryItem m) => new
{
    id = m.Id,
    memory = m.Memory,
    hash = m.Hash,
    score = m.Score,
    user_id = m.UserId,
    agent_id = m.AgentId,
    run_id = m.RunId,
    created_at = m.CreatedAt,
    updated_at = m.UpdatedAt,
    metadata = m.Metadata
};

static MemorySession? BuildSession(string? userId, string? agentId, string? runId)
    => SessionBuilder.Build(userId, agentId, runId);

// Request DTOs.
record MessageDto(string Role, string Content);

static class SessionBuilder
{
    public static MemorySession? Build(string? userId, string? agentId, string? runId)
    {
        if (string.IsNullOrWhiteSpace(userId) && string.IsNullOrWhiteSpace(agentId) && string.IsNullOrWhiteSpace(runId))
            return null;
        return new MemorySession { UserId = userId, AgentId = agentId, RunId = runId };
    }
}

record AddRequest(List<MessageDto>? Messages, string? Text, string? UserId, string? AgentId, string? RunId, bool? Infer)
{
    public MemorySession? ToSession() => SessionBuilder.Build(UserId, AgentId, RunId);
}

record SearchRequest(string? Query, string? UserId, string? AgentId, string? RunId, int? Limit, double? ScoreThreshold)
{
    public MemorySession? ToSession() => SessionBuilder.Build(UserId, AgentId, RunId);
}

record UpdateRequest(string? Text);

// Expose Program for potential integration tests.
public partial class Program { }
