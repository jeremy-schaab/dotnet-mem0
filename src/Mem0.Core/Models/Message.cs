namespace Mem0.Models;

/// <summary>
/// A single chat message that memories are extracted from.
/// Mirrors the OpenAI chat message shape used by mem0.
/// </summary>
public sealed class Message
{
    public Message() { }

    public Message(string role, string content, string? name = null)
    {
        Role = role;
        Content = content;
        Name = name;
    }

    /// <summary>Role of the author: "user", "assistant", "system" or "tool".</summary>
    public string Role { get; set; } = "user";

    /// <summary>The message text.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>Optional actor name (used for multi-actor conversations).</summary>
    public string? Name { get; set; }

    public static Message User(string content, string? name = null) => new("user", content, name);

    public static Message Assistant(string content, string? name = null) => new("assistant", content, name);

    public static Message System(string content) => new("system", content);
}
