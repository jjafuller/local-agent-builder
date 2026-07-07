namespace BasicTuiAgent.Engine;

internal interface IAgentCallbacks
{
    Task OnAssistantTextAsync(string agentName, string text);
    Task OnToolCallAsync(string agentName, string toolName, string arguments);
    Task<bool> ApproveAsync(string toolName, string arguments);
}

internal sealed class ConsoleCallbacks(bool autoApprove) : IAgentCallbacks
{
    public Task OnAssistantTextAsync(string agentName, string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            Console.WriteLine($"\n[{agentName}]\n{text}");
        }
        return Task.CompletedTask;
    }

    public Task OnToolCallAsync(string agentName, string toolName, string arguments)
    {
        Console.WriteLine($"[{agentName}] tool: {toolName} {arguments}");
        return Task.CompletedTask;
    }

    public Task<bool> ApproveAsync(string toolName, string arguments)
    {
        if (autoApprove)
        {
            return Task.FromResult(true);
        }
        Console.WriteLine($"Approval required for {toolName}: {arguments}");
        return Task.FromResult(false);
    }
}
