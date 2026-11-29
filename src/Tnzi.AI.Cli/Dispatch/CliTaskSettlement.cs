using Tnzi.AI.Engine;

namespace Tnzi.AI.Cli.Dispatch;

/// <summary>
/// The tool calls of a stored reply with every task still shown running set to stopped: what a reply says once the process
/// that ran its tasks has ended (see <c>CliRunExecutor.SettleThreadTasksAsync</c>).
/// </summary>
internal static class CliTaskSettlement
{
    /// <summary>
    /// The reply's tool calls (<see cref="AgentThreadMessage.ToolCalls"/>, JSON) with running tasks stopped, or null when none
    /// was running (nothing to write) or the JSON is not a list of tool calls.
    /// </summary>
    public static string? Settle(string? toolCallsJson)
    {
        if (string.IsNullOrWhiteSpace(toolCallsJson))
        {
            return null;
        }

        List<ToolCallDetail>? calls;
        try
        {
            calls = JsonSerializer.Deserialize<List<ToolCallDetail>>(toolCallsJson, TnziJsonDefaults.Options);
        }
        catch (JsonException)
        {
            return null;
        }

        if (calls is null || !calls.Any(c => c.Task is { Status: CliTaskStatuses.Running }))
        {
            return null;
        }

        var settled = calls.Select(call =>
        {
            if (call.Task is not { Status: CliTaskStatuses.Running })
            {
                return call;
            }

            var copy = call.Copy();
            copy.Task!.Status = CliTaskStatuses.Stopped;
            return copy;
        }).ToList();
        return JsonSerializer.Serialize(settled, TnziJsonDefaults.Options);
    }
}
