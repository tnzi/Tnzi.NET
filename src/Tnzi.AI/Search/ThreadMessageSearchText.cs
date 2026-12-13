namespace Tnzi.AI.Search;

/// <summary>The searchable text derived from a stored message (see <see cref="ThreadMessageSearchText"/>).</summary>
/// <param name="Identifiers">Identifier words of the message text (<see cref="SearchIdentifiers.Extract"/>); empty when none.</param>
/// <param name="Cjk">CJK bigrams of the message text (<see cref="SearchCjk.Extract"/>); empty when none.</param>
/// <param name="ToolText">
/// Plain text of the message's tool calls (names, arguments, results, errors); when it holds identifiers, followed by
/// <see cref="ThreadMessageSearchText.ToolTextSeparator"/> and their words. Empty when none.
/// </param>
public sealed record MessageSearchText(string Identifiers, string Cjk, string ToolText);

/// <summary>
/// Derives what a thread message is searched by, besides its text: the identifier words and CJK bigrams of the text,
/// and the plain text of its tool calls (stored as JSON in <see cref="AgentThreadMessage.ToolCalls"/>).
/// </summary>
/// <remarks>
/// Written next to the message whenever its text or tool calls are written, into
/// <see cref="AgentThreadMessage.SearchIdentifiers"/>, <see cref="AgentThreadMessage.SearchCjk"/> and
/// <see cref="AgentThreadMessage.SearchToolText"/>. Empty
/// strings, never null, mean "derived, nothing found": null marks rows written before search existed, which the
/// maintenance pass fills in.
/// </remarks>
public static class ThreadMessageSearchText
{
    /// <summary>Most characters of tool text kept per message.</summary>
    public const int MaxToolTextLength = 32_000;

    /// <summary>
    /// Separates a tool text from the identifier words appended to it (U+001F, unit separator). Text before it is
    /// what the tool calls said, so occurrence counts read only that part; the text-search parser treats it as a space.
    /// </summary>
    public const char ToolTextSeparator = '\u001F';

    /// <summary>Most characters of identifier words kept per message.</summary>
    public const int MaxIdentifiersLength = SearchIdentifiers.DefaultMaxLength;

    /// <summary>The searchable text of a message with <paramref name="content"/> and tool calls <paramref name="toolCallsJson"/>.</summary>
    public static MessageSearchText For(string? content, string? toolCallsJson)
        => new(SearchIdentifiers.Extract(content, MaxIdentifiersLength), SearchCjk.Extract(content), ToolText(toolCallsJson));

    /// <summary>
    /// Plain text of a tool-call JSON array (the <see cref="ToolCallDetail"/> shape): each call's name, the string and
    /// number values of its arguments, its result text blocks and its error, then <see cref="ToolTextSeparator"/> and
    /// the identifier words and CJK bigrams of all that.
    /// Empty for null, empty or unreadable JSON.
    /// </summary>
    public static string ToolText(string? toolCallsJson)
    {
        if (string.IsNullOrWhiteSpace(toolCallsJson))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        try
        {
            using var document = JsonDocument.Parse(toolCallsJson, new JsonDocumentOptions { MaxDepth = 64 });
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return string.Empty;
            }

            foreach (var call in document.RootElement.EnumerateArray())
            {
                if (builder.Length >= MaxToolTextLength)
                {
                    break;
                }

                if (call.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                AppendProperty(builder, call, "name");
                if (TryGet(call, "input", out var input))
                {
                    AppendLeaves(builder, input, depth: 0);
                }

                if (TryGet(call, "result", out var result) && result.ValueKind == JsonValueKind.Array)
                {
                    foreach (var block in result.EnumerateArray())
                    {
                        if (block.ValueKind == JsonValueKind.Object)
                        {
                            AppendProperty(builder, block, "text");
                        }
                    }
                }

                AppendProperty(builder, call, "error");
            }
        }
        catch (JsonException)
        {
            return string.Empty;
        }

        var text = builder.Length > MaxToolTextLength ? builder.ToString(0, MaxToolTextLength) : builder.ToString();
        var derived = (SearchIdentifiers.Extract(text, MaxIdentifiersLength) + " " + SearchCjk.Extract(text)).Trim();
        return derived.Length == 0 ? text.TrimEnd() : text.TrimEnd() + ToolTextSeparator + derived;
    }

    /// <summary>The part of a stored tool text before <see cref="ToolTextSeparator"/>: what the tool calls said.</summary>
    public static string ToolTextBody(string? toolText)
    {
        if (string.IsNullOrEmpty(toolText))
        {
            return string.Empty;
        }

        var at = toolText.IndexOf(ToolTextSeparator);
        return at < 0 ? toolText : toolText[..at];
    }

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static void AppendProperty(StringBuilder builder, JsonElement element, string name)
    {
        if (TryGet(element, name, out var value) && value.ValueKind == JsonValueKind.String)
        {
            Append(builder, value.GetString());
        }
    }

    private static void AppendLeaves(StringBuilder builder, JsonElement element, int depth)
    {
        if (depth > 16 || builder.Length >= MaxToolTextLength)
        {
            return;
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                Append(builder, element.GetString());
                break;
            case JsonValueKind.Number:
                Append(builder, element.GetRawText());
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    AppendLeaves(builder, item, depth + 1);
                }

                break;
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    AppendLeaves(builder, property.Value, depth + 1);
                }

                break;
        }
    }

    private static void Append(StringBuilder builder, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var room = MaxToolTextLength - builder.Length;
        if (room <= 0)
        {
            return;
        }

        builder.Append(text.Length > room ? text[..room] : text).Append('\n');
    }
}
