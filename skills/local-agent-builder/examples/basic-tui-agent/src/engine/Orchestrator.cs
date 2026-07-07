using System.Text.Json;
using BasicTuiAgent.Tools;

namespace BasicTuiAgent.Engine;

internal sealed class Orchestrator
{
    private readonly AgentBuilder _builder;
    private readonly IAgentCallbacks _callbacks;
    private readonly bool _autoApprove;
    private readonly string? _resumeSessionId;
    private readonly OpenAiClient _client = new();

    public Orchestrator(AgentBuilder builder, IAgentCallbacks callbacks, bool autoApprove = false, string? resumeSessionId = null)
    {
        _builder = builder;
        _callbacks = callbacks;
        _autoApprove = autoApprove;
        _resumeSessionId = resumeSessionId;
    }

    public async Task<string> RunAsync(string prompt, CancellationToken cancellationToken = default)
    {
        ToolQuota.Begin(Config.Current.Settings.Quotas);
        Workspace.BeginSessionIfNeeded();

        var messages = SessionStore.Load(_resumeSessionId);
        if (messages.Count == 0)
        {
            messages.Add(new Dictionary<string, object?> { ["role"] = "system", ["content"] = FormatInstructions(_builder.Instructions, null) });
        }
        messages.Add(new Dictionary<string, object?> { ["role"] = "user", ["content"] = prompt });

        var tools = _builder.Tools.ToList();
        if (_builder.SubAgents.Count > 0)
        {
            tools.Add(BuildDelegateTool(_builder.SubAgents));
        }

        var final = await RunLoopAsync(_builder.Name, messages, tools, cancellationToken);
        SessionStore.Save(messages);
        return final;
    }

    private async Task<string> RunLoopAsync(string agentName, List<Dictionary<string, object?>> messages, IReadOnlyList<ToolDefinition> tools, CancellationToken cancellationToken)
    {
        var finalText = "";
        for (var i = 0; i < 8; i++)
        {
            var message = await _client.CompleteAsync(messages, tools, cancellationToken);
            finalText = message.Content;
            await _callbacks.OnAssistantTextAsync(agentName, message.Content);
            messages.Add(message.ToAssistantMessage());

            if (message.ToolCalls.Count == 0)
            {
                return finalText;
            }

            foreach (var call in message.ToolCalls)
            {
                var tool = tools.FirstOrDefault(t => t.Name == call.Name);
                if (tool is null)
                {
                    messages.Add(ToolResult(call.Id, $"Unknown tool: {call.Name}"));
                    continue;
                }

                await _callbacks.OnToolCallAsync(agentName, call.Name, call.Arguments);
                if (RequiresApproval(call.Name) && !_autoApprove && !await _callbacks.ApproveAsync(call.Name, call.Arguments))
                {
                    messages.Add(ToolResult(call.Id, $"Tool call rejected by user: {call.Name}"));
                    continue;
                }

                string result;
                try
                {
                    using var args = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.Arguments) ? "{}" : call.Arguments);
                    result = await tool.InvokeAsync(args.RootElement);
                }
                catch (Exception ex)
                {
                    result = $"CRITICAL TOOL EXECUTION ERROR: {call.Name} failed internally.\n{ex}";
                }
                messages.Add(ToolResult(call.Id, result));
            }
        }

        return string.IsNullOrWhiteSpace(finalText) ? "Stopped after tool loop limit." : finalText;
    }

    private ToolDefinition BuildDelegateTool(IReadOnlyList<SubAgentConfig> availableSubAgents)
    {
        return ToolDefinition.ObjectArray(
            "delegate_tasks",
            "Delegate independent tasks to available sub-agents. Each task has task_name, instructions, and optional agent_id.",
            "tasks",
            async root =>
            {
                if (ToolQuota.Check("delegate_tasks") is { } quotaError)
                {
                    return quotaError;
                }

                var tasks = root.TryGetProperty("tasks", out var t) && t.ValueKind == JsonValueKind.Array ? t : root;
                var sem = new SemaphoreSlim(Math.Max(1, Config.Current.Settings.Concurrency.MaxConcurrentTasks));
                var runs = tasks.EnumerateArray().Select(async item =>
                {
                    await sem.WaitAsync();
                    try
                    {
                        var taskName = item.TryGetProperty("task_name", out var name) ? name.GetString() ?? "Task" : "Task";
                        var instructions = item.TryGetProperty("instructions", out var instr) ? instr.GetString() ?? "" : "";
                        var agentId = item.TryGetProperty("agent_id", out var aid) ? aid.GetString() : null;
                        var target = !string.IsNullOrWhiteSpace(agentId)
                            ? availableSubAgents.FirstOrDefault(a => a.Name == agentId)
                            : availableSubAgents.FirstOrDefault();

                        if (target is null)
                        {
                            return $"## Error for {taskName}\nNo matching sub-agent. Available: {string.Join(", ", availableSubAgents.Select(a => a.Name))}";
                        }

                        var childMessages = new List<Dictionary<string, object?>>
                        {
                            new() { ["role"] = "system", ["content"] = FormatInstructions(target.Instructions, taskName) },
                            new() { ["role"] = "user", ["content"] = instructions }
                        };
                        var childTools = target.Tools.ToList();
                        if ((target.SubAgents?.Count ?? 0) > 0)
                        {
                            childTools.Add(BuildDelegateTool(target.SubAgents!));
                        }
                        var childText = await RunLoopAsync(target.Name, childMessages, childTools, CancellationToken.None);
                        return $"## Result for {taskName}\n{childText}\n---";
                    }
                    finally
                    {
                        sem.Release();
                    }
                });

                return string.Join("\n\n", await Task.WhenAll(runs));
            });
    }

    private static Dictionary<string, object?> ToolResult(string callId, string content) => new()
    {
        ["role"] = "tool",
        ["tool_call_id"] = callId,
        ["content"] = content
    };

    private static bool RequiresApproval(string toolName)
    {
        return Config.Current.Settings.Permissions.TryGetValue(toolName, out var mode)
            && string.Equals(mode, "require_approval", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatInstructions(string template, string? taskName)
    {
        var values = Config.GetQuotaFormatVars();
        values["date"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        values["workspace_dir"] = Config.Current.Settings.Workspace.Dir;
        values["task_name"] = taskName ?? "";
        values["delegation_instructions"] = PromptFormatter.Format(Prompts.SubAgentDelegationInstructions, new Dictionary<string, object?>
        {
            ["max_concurrency"] = Config.Current.Settings.Concurrency.MaxConcurrentTasks
        });
        return PromptFormatter.Format(template, values);
    }
}
