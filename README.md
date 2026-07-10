# dotnet-mem0

A .NET 8 port of [mem0](https://github.com/mem0ai/mem0) — the universal memory
layer for AI agents. It extracts durable facts from conversations, stores them
as embeddings scoped to a user / agent / run, and retrieves the relevant ones
later via semantic search.

The design mirrors mem0's pluggable architecture and implements both of mem0's
memory algorithms, including the current **v3 single-pass, ADD-only** default.

**This build targets a specific production stack:**

- **Vector + history storage → SQL Server 2025/2026**, using the native
  `VECTOR` data type and `VECTOR_DISTANCE('cosine', …)` similarity search
  (optionally accelerated by a DiskANN vector index).
- **LLM + embeddings → Azure AI Foundry** (Azure OpenAI deployments), via the
  `Azure.AI.OpenAI` SDK, authenticated by API key or Entra ID.

The pluggable interfaces remain, and an offline stack (mock LLM + deterministic
hash embedder + in-memory stores) is kept so the test suite runs without
network or a database — but SQL Server 2026 and Azure AI Foundry are the
intended runtime.

> **Verified:** the SQL Server provider is integration-tested against a live
> SQL Server 2025 engine (native `VECTOR` type). The Azure AI Foundry providers
> are compile-verified against `Azure.AI.OpenAI` 2.1.0 and require a Foundry
> resource to run.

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

### Production: Azure AI Foundry + SQL Server 2026

```csharp
var config = new MemoryConfig
{
    Version = "v3",
    Llm = new LlmConfig
    {
        Provider = "azure_ai_foundry",
        BaseUrl  = "https://my-resource.openai.azure.com",
        Model    = "gpt-4o-mini",   // the Foundry deployment name
        UseEntraId = true,          // or set ApiKey / AZURE_OPENAI_API_KEY
    },
    Embedder = new EmbedderConfig
    {
        Provider = "azure_ai_foundry",
        BaseUrl  = "https://my-resource.openai.azure.com",
        Model    = "text-embedding-3-small",  // deployment name
        Dimensions = 1536,
        UseEntraId = true,
    },
    VectorStore = new VectorStoreConfig
    {
        Provider = "sqlserver",
        ConnectionString = "Server=…;Database=mem0;…;Encrypt=True",
        CollectionName = "mem0",   // table name
        Dimensions = 1536,         // must match the embedder → VECTOR(1536)
        UseVectorIndex = true,     // create a DiskANN vector index
    },
    HistoryConnectionString = "Server=…;Database=mem0;…",  // history in SQL Server too
};
var memory = MemoryFactory.Create(config);
```

The SQL Server provider creates its table (and optional DiskANN index) on first
use. Embeddings are stored in a `VECTOR(n)` column; searches run
`VECTOR_DISTANCE('cosine', …)` and report cosine similarity (higher = closer).

### Offline (tests / local dev)

```csharp
var memory = Memory.CreateInMemory(); // mock LLM + hash embedder + in-memory stores
```

## Architecture

The `Memory` facade coordinates five pluggable pieces:

- **`ILanguageModel`** — fact extraction and (v1.1) reconciliation.
  `AzureAIFoundryLanguageModel` (production), `OpenAiLanguageModel`,
  `MockLanguageModel` (offline).
- **`IEmbedder`** — text → vector. `AzureAIFoundryEmbedder` (production),
  `OpenAiEmbedder`, `HashEmbedder` (deterministic, offline).
- **`IVectorStore`** — storage + cosine nearest-neighbour + metadata filters.
  `SqlServerVectorStore` (native `VECTOR` type, production), `InMemoryVectorStore`.
- **`IHistoryStore`** — append-only audit log of every ADD/UPDATE/DELETE.
  `SqlServerHistoryStore`, `SqliteHistoryStore`, `InMemoryHistoryStore`.
- **`IGraphStore`** (optional) — entity-relationship graph memory.
  `InMemoryGraphStore`.

`MemoryFactory` selects providers by name: `azure_ai_foundry` for the LLM /
embedder, `sqlserver` for the vector store, and a SQL Server history store when
`HistoryConnectionString` is set.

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
# With no environment configured it runs fully offline (mock LLM + hash embedder
# + in-memory stores). Set the variables below to use Azure AI Foundry + SQL Server.
```

Environment variables:

| Variable | Purpose |
| --- | --- |
| `AZURE_OPENAI_ENDPOINT` | Azure AI Foundry / Azure OpenAI resource endpoint. Enables the Foundry LLM + embedder. |
| `AZURE_OPENAI_API_KEY` | API key (omit and set `AZURE_USE_ENTRA_ID=true` for Entra ID). |
| `AZURE_USE_ENTRA_ID` | `true` to authenticate with `DefaultAzureCredential`. |
| `AZURE_OPENAI_CHAT_DEPLOYMENT` | Chat model deployment name (default `gpt-4o-mini`). |
| `AZURE_OPENAI_EMBED_DEPLOYMENT` | Embedding model deployment name (default `text-embedding-3-small`). |
| `MEM0_SQL_CONNECTION` | SQL Server 2025/2026 connection string. Enables the `VECTOR` store + SQL history. |
| `MEM0_SQL_TABLE` | Vector table name (default `mem0`). |
| `MEM0_SQL_VECTOR_INDEX` | `true` to create a DiskANN vector index. |
| `MEM0_EMBED_DIMENSIONS` | Embedding size; sets the `VECTOR(n)` column width (default `1536`). |
| `MEM0_VERSION` | `v3` (default) or `v1.1`. |
| `MEM0_GRAPH` | `true` to enable graph memory. |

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

## Build & test

```bash
dotnet build                                   # build all projects
dotnet test                                    # run the test suite (offline)
dotnet test --filter "FullyQualifiedName~MemoryTests"   # a single test class
```

The suite runs fully offline by default. The SQL Server integration tests run
only when pointed at a live server with the native `VECTOR` type:

```bash
export MEM0_SQL_TEST_CONNECTION="Server=localhost,1433;Database=master;User Id=sa;Password=…;TrustServerCertificate=True;Encrypt=True"
dotnet test --filter "FullyQualifiedName~SqlServerIntegrationTests"
```

## Configuration keys (`v3` vs `v1.1`)

Set `MemoryConfig.Version`:

- **`v3`** — the current mem0 default. One LLM call per add; memories are only
  ever added (no destructive UPDATE/DELETE), which is faster and avoids
  accidental memory loss.
- **`v1.1`** — the classic reconciliation algorithm; a second LLM call merges
  new facts into existing memories.
