# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Current state

This repository is currently **empty** — it contains only a standard .NET `.gitignore`
and no source code, solution/project files, tests, or build configuration. It is a
greenfield repository intended to become a **.NET port of [mem0](https://github.com/mem0ai/mem0)**
(the universal memory layer for AI agents).

There is therefore nothing to build, lint, or test yet, and no architecture to describe.
Do not fabricate commands or structure. **Update this file once real code lands** — at
that point document:

- Build / test / lint / run commands (including how to run a single test).
- The high-level architecture, especially the pieces that require reading multiple files
  to understand.

## Porting target (reference)

When implementing, the port should track the current upstream mem0 design:

- Core memory operations: `add`, `search`, `get` / `get_all`, `update`, `delete` /
  `delete_all`, `history`, scoped by user / session / agent.
- Pluggable **LLM**, **embedder**, and **vector store** providers.
- **Graph memory** — entity extraction stored in a parallel entity collection and linked
  across memories to boost retrieval.
- mem0's **V3 algorithm** (single-pass, ADD-only extraction), multi-signal retrieval
  (semantic + BM25 + entity), and temporal reasoning.
- Both a library mode and a self-hosted REST server mode.

Upstream reference: https://github.com/mem0ai/mem0 and https://docs.mem0.ai/changelog
