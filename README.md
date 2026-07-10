# dotnet-mem0

A .NET 8 port of [mem0](https://github.com/mem0ai/mem0) — the universal memory
layer for AI agents. It extracts durable facts from conversations, stores them
as embeddings scoped to a user / agent / run, and retrieves the relevant ones
later via semantic search.

The design mirrors mem0's pluggable architecture (swappable LLM, embedder,
vector store and history store) and implements both of mem0's memory
algorithms, including the current **v3 single-pass, ADD-only** default.

> **Status:** functional core with an in-memory reference stack and an OpenAI
> provider. It is a faithful port of mem0's *shape*, not a line-for-line clone,
> and does not yet cover every upstream provider (Qdrant, Neo4j, etc.).

## Projects

| Project | Description |
| --- | --- |
| `src/Mem0.Core` | The memory library: `Memory`, providers, algorithms. |
| `src/Mem0.Server` | A minimal-API REST server exposing the memory operations. |
| `tests/Mem0.Core.Tests` | xUnit tests (run fully offline). |

## Quick start (library)

```csharp
using Mem0;
using Mem0.Configuration;

// Fully offline: mock LLM + deterministic hash embedder + in-memory stores.
var memory = Memory.CreateInMemory();
var session = MemorySession.ForUser("alice");

await memory.AddAsync("I love hiking and I live in Seattle", session);

var hits = await memory.SearchAsync("where does the user live?", session, limit: 3);
foreach (var h in hits)
    Console.WriteLine($"{h.Score:F3}  {h.Memory}");
```

### Using OpenAI

```csharp
var config = new MemoryConfig
{
    Version = "v3",
    Llm      = new LlmConfig      { Provider = "openai", Model = "gpt-5-mini" },
    Embedder = new EmbedderConfig { Provider = "openai", Model = "text-embedding-3-small", Dimensions = 1536 },
    VectorStore = new VectorStoreConfig { Dimensions = 1536 },
    HistoryDbPath = "mem0_history.db",
};
var memory = MemoryFactory.Create(config); // reads OPENAI_API_KEY from the environment
```

## Architecture

The `Memory` facade coordinates five pluggable pieces:

- **`ILanguageModel`** — fact extraction and (v1.1) reconciliation.
  `OpenAiLanguageModel`, `MockLanguageModel`.
- **`IEmbedder`** — text → vector. `OpenAiEmbedder`, `HashEmbedder` (a
  deterministic, dependency-free embedder for offline/tests).
- **`IVectorStore`** — storage + cosine nearest-neighbour + metadata filters.
  `InMemoryVectorStore`.
- **`IHistoryStore`** — append-only audit log of every ADD/UPDATE/DELETE.
  `SqliteHistoryStore` (uses `:memory:` or a file), `InMemoryHistoryStore`.
- **`IGraphStore`** (optional) — entity-relationship graph memory.
  `InMemoryGraphStore`.

### The add pipeline

1. **Extract** atomic facts from the conversation via the LLM (skippable with
   `inferFacts: false` to store raw text).
2. **Embed** each fact and fetch the most similar existing memories in scope.
3. **Reconcile**, per the configured algorithm:
   - **`v3`** (default) — single-pass, ADD-only. Facts accumulate; exact
     duplicates are skipped. Matches mem0's current algorithm.
   - **`v1.1`** — a second LLM call decides ADD / UPDATE / DELETE / NONE for
     each fact against the existing memories.
4. **Persist** to the vector store and record the change in history.
5. **Graph** (if enabled) — extract entity relationships and store them.

Memories are always scoped by `user_id` / `agent_id` / `run_id`, so searches
and listings never leak across sessions.

## REST server

```bash
dotnet run --project src/Mem0.Server
# With no OPENAI_API_KEY set it runs fully offline (mock LLM + hash embedder).
# Set OPENAI_API_KEY to switch the LLM and embedder to OpenAI automatically.
```

Endpoints (JSON is snake_case, matching mem0):

| Method | Route | Purpose |
| --- | --- | --- |
| `POST` | `/memories` | Add memories from `messages` or `text`. |
| `POST` | `/search` | Semantic search within a session. |
| `GET` | `/memories?user_id=…` | List memories in a session. |
| `GET` | `/memories/{id}` | Fetch one memory. |
| `GET` | `/memories/{id}/history` | Change history for a memory. |
| `PUT` | `/memories/{id}` | Replace a memory's text. |
| `DELETE` | `/memories/{id}` | Delete one memory. |
| `DELETE` | `/memories?user_id=…` | Delete all memories in a session. |

```bash
curl -X POST localhost:5000/memories \
  -H 'Content-Type: application/json' \
  -d '{"text":"I love hiking and live in Seattle","user_id":"alice"}'

curl -X POST localhost:5000/search \
  -H 'Content-Type: application/json' \
  -d '{"query":"where does the user live?","user_id":"alice","limit":3}'
```

Configure via environment variables: `OPENAI_API_KEY`, `MEM0_VERSION`
(`v3`/`v1.1`), `MEM0_HISTORY_DB`, `MEM0_LLM_MODEL`, `MEM0_EMBED_MODEL`,
`MEM0_GRAPH` (`true` to enable graph memory).

## Build & test

```bash
dotnet build                                   # build all projects
dotnet test                                    # run the test suite (offline)
dotnet test --filter "FullyQualifiedName~MemoryTests"   # a single test class
```

## Configuration keys (`v3` vs `v1.1`)

Set `MemoryConfig.Version`:

- **`v3`** — the current mem0 default. One LLM call per add; memories are only
  ever added (no destructive UPDATE/DELETE), which is faster and avoids
  accidental memory loss.
- **`v1.1`** — the classic reconciliation algorithm; a second LLM call merges
  new facts into existing memories.
