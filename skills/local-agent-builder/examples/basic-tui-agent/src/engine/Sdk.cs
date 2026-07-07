using BasicTuiAgent.Tools;

namespace BasicTuiAgent.Engine;

internal sealed record SubAgentConfig(
    string Name,
    string Instructions,
    IReadOnlyList<ToolDefinition> Tools,
    IReadOnlyList<SubAgentConfig>? SubAgents = null);

internal sealed class AgentBuilder
{
    public AgentBuilder(string name, string description, string instructions, IReadOnlyList<ToolDefinition> tools, IReadOnlyList<SubAgentConfig>? subAgents = null)
    {
        Name = name;
        Description = description;
        Instructions = instructions;
        Tools = tools;
        SubAgents = subAgents ?? [];
    }

    public string Name { get; }
    public string Description { get; }
    public string Instructions { get; }
    public IReadOnlyList<ToolDefinition> Tools { get; }
    public IReadOnlyList<SubAgentConfig> SubAgents { get; }
}
