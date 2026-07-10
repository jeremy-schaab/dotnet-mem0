namespace Mem0.Prompts;

/// <summary>
/// Prompt templates used by the memory pipeline. Adapted from mem0's prompts.
/// </summary>
public static class MemoryPrompts
{
    /// <summary>
    /// Extracts atomic facts/preferences from a conversation. The model must
    /// return a JSON object of the form <c>{"facts": ["...", "..."]}</c>.
    /// </summary>
    public const string FactExtraction = """
        You are a Personal Information Organizer, specialized in accurately storing facts,
        user memories, and preferences. Your role is to extract relevant pieces of information
        from conversations and organize them into distinct, manageable facts. This allows for
        easy retrieval and personalization in future interactions.

        Types of Information to Remember:
        1. Personal preferences (likes, dislikes, opinions).
        2. Personal details (names, relationships, important dates).
        3. Plans and intentions (trips, goals, upcoming events).
        4. Activities and service preferences.
        5. Health, professional, and miscellaneous details worth remembering.

        Rules:
        - Extract only factual, self-contained statements written in the third person about the user.
        - Do not invent information that is not present in the conversation.
        - If there is nothing worth remembering, return an empty list.
        - Return ONLY a JSON object of the form {"facts": ["fact 1", "fact 2"]}.

        Conversation:
        """;

    /// <summary>
    /// Reconciles newly extracted facts against existing memories (v1.1 algorithm).
    /// The model returns a JSON object of the form
    /// <c>{"memory": [{"id": "...", "text": "...", "event": "ADD|UPDATE|DELETE|NONE", "old_memory": "..."}]}</c>.
    /// </summary>
    public const string UpdateMemory = """
        You are a smart memory manager which maintains a user's memories.
        You are given a list of existing memories (each with an id) and a list of newly
        retrieved facts. Decide, for each fact, how it should change the memory set.

        Allowed events for each returned item:
        - ADD:    the fact is new information -> return a new item with an empty id.
        - UPDATE: the fact augments/refines an existing memory -> return that memory's id and the merged text.
        - DELETE: the fact contradicts an existing memory that should be removed -> return that memory's id.
        - NONE:   the fact is already present or irrelevant -> no change.

        Guidelines:
        - Prefer UPDATE over ADD when a fact clearly refines an existing memory.
        - Never fabricate ids; UPDATE/DELETE ids MUST come from the existing memories.
        - Return ONLY a JSON object of the form:
          {"memory": [{"id": "", "text": "merged or new text", "event": "ADD", "old_memory": ""}]}
        """;

    /// <summary>
    /// Extracts entity relationships for graph memory. The model returns
    /// <c>{"entities": [{"source": "...", "relationship": "...", "destination": "..."}]}</c>.
    /// </summary>
    public const string GraphExtraction = """
        Extract entities and the relationships between them from the text below.
        Return ONLY a JSON object of the form:
        {"entities": [{"source": "entity a", "relationship": "relates_to", "destination": "entity b"}]}
        Use short lowercase snake_case relationship labels. If there are no clear
        relationships, return {"entities": []}.

        Text:
        """;

    /// <summary>Builds the update-memory user prompt from existing memories and new facts.</summary>
    public static string BuildUpdatePrompt(IEnumerable<(string Id, string Text)> existing, IEnumerable<string> newFacts)
    {
        var existingBlock = string.Join("\n",
            existing.Select(m => $"- id: {m.Id} | memory: {m.Text}"));
        if (string.IsNullOrWhiteSpace(existingBlock)) existingBlock = "(none)";

        var factsBlock = string.Join("\n", newFacts.Select(f => $"- {f}"));
        if (string.IsNullOrWhiteSpace(factsBlock)) factsBlock = "(none)";

        return $"""
            Existing memories:
            {existingBlock}

            Newly retrieved facts:
            {factsBlock}

            Return the JSON object describing the changes.
            """;
    }
}
