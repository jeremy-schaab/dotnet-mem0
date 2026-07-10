# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A .NET 8 port of [mem0](https://github.com/mem0ai/mem0), the memory layer for AI
agents. It extracts facts from conversations, stores them as embeddings scoped
by user/agent/run, and retrieves them via semantic search. The port mirrors
mem0's pluggable architecture and implements both memory algorithms (v3 ADD-only
default, and v1.1 reconcile).

**Target runtime stack:** vectors + history in **SQL Server 2025/2026** (native
`VECTOR` type + `VECTOR_DISTANCE`), and LLM + embeddings via **Azure AI Foundry**
(`Azure.AI.OpenAI`). The offline stack (mock LLM + hash embedder + in-memory
stores) exists so the suite runs without network or a DB — it is not the
production path.

## Commands

```bash
dotnet build                                          # build all three projects
dotnet test                                           # run the suite (fully offline, no network)
dotnet test --filter "FullyQualifiedName~MemoryTests" # run one test class
dotnet run --project src/Mem0.Server                  # start the REST server
```

The test suite runs offline by design — it uses `MockLanguageModel` and
`HashEmbedder`, so no API key is required. Only the OpenAI providers make
network calls.

## Architecture

`Memory` (`src/Mem0.Core/Memory.cs`) is the facade that ties together five
pluggable interfaces; understanding it means reading these together:

- `Llm/ILanguageModel` — fact extraction + v1.1 reconciliation.
  `AzureAIFoundryLanguageModel` (prod), `MockLanguageModel` (offline).
- `Embeddings/IEmbedder` — text→vector. `AzureAIFoundryEmbedder` (prod),
  `HashEmbedder` (deterministic offline stand-in).
- `VectorStores/IVectorStore` — cosine search + metadata filters.
  `SqlServerVectorStore` uses the native `VECTOR(n)` column and
  `VECTOR_DISTANCE('cosine', …)`; vectors cross the wire as JSON arrays
  (`VectorJson`) cast to/from `VECTOR`. `InMemoryVectorStore` is the offline path.
- `History/IHistoryStore` — append-only audit log. `SqlServerHistoryStore`,
  `SqliteHistoryStore` (`:memory:` or a file), `InMemoryHistoryStore`.
- `Graph/IGraphStore` — optional entity-relationship memory.

`MemoryFactory.Create(config)` wires providers by name (`azure_ai_foundry`,
`sqlserver`, …); unknown names fall back to the offline defaults.
`Memory.CreateInMemory()` builds the whole offline stack in one call.

### SQL Server vector store notes

- Table + optional DiskANN index are created lazily on first use
  (`EnsureInitializedAsync`). The `VECTOR(n)` width comes from
  `VectorStoreConfig.Dimensions` and **must equal the embedder's dimensions** —
  a mismatch is a SQL error (error 42204).
- `VECTOR_DISTANCE` returns cosine *distance*; the store reports
  `1 - distance` as `Score` so higher means closer, consistent with the rest of
  the code.
- Only scope columns (`user_id`/`agent_id`/`run_id`/`actor_id`/`role`) are
  filterable; everything else lives in a JSON `metadata` column.
- Integration tests (`SqlServerIntegrationTests`) run only when
  `MEM0_SQL_TEST_CONNECTION` is set; otherwise they no-op.

### Key behaviours to preserve when editing

- **Scoping**: every stored memory carries `user_id`/`agent_id`/`run_id` in its
  vector payload, and all reads filter on them (`MemorySession.ToFilters()`).
  Never let a query cross sessions.
- **Algorithm switch**: `MemoryConfig.Version` selects the add pipeline —
  `v3` = ADD-only accumulation (skip exact duplicates), `v1.1` = LLM-driven
  ADD/UPDATE/DELETE reconciliation. Both live in `Memory.ApplyFactsAsync`.
- **LLM JSON is untrusted**: responses are parsed tolerantly in
  `Internal/LlmJson.cs` (handles ```` ```json ```` fences and surrounding prose).
  Keep new LLM-output parsing there.
- **Wire format**: `Mem0.Server` serializes snake_case to match mem0's REST API.

## Layout

- `src/Mem0.Core` — the library (root namespace `Mem0`).
- `src/Mem0.Server` — minimal-API REST server over `IMemory`.
- `tests/Mem0.Core.Tests` — xUnit tests.

Upstream reference: https://github.com/mem0ai/mem0 and https://docs.mem0.ai
