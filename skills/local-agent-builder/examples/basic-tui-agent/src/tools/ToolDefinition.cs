using System.Text.Json;

namespace BasicTuiAgent.Tools;

internal sealed class ToolDefinition
{
    public ToolDefinition(string name, string description, Dictionary<string, object?> parameters, Func<JsonElement, Task<string>> handler)
    {
        Name = name;
        Description = description;
        Parameters = parameters;
        _handler = handler;
    }

    private readonly Func<JsonElement, Task<string>> _handler;
    public string Name { get; }
    public string Description { get; }
    public Dictionary<string, object?> Parameters { get; }

    public Task<string> InvokeAsync(JsonElement arguments) => _handler(arguments);

    public Dictionary<string, object?> ToOpenAiSchema() => new()
    {
        ["type"] = "function",
        ["function"] = new Dictionary<string, object?>
        {
            ["name"] = Name,
            ["description"] = Description,
            ["parameters"] = Parameters
        }
    };

    public static ToolDefinition ObjectArray(string name, string description, string arrayProperty, Func<JsonElement, Task<string>> handler)
    {
        return new ToolDefinition(name, description, new Dictionary<string, object?>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object?>
            {
                [arrayProperty] = new Dictionary<string, object?>
                {
                    ["type"] = "array",
                    ["items"] = new Dictionary<string, object?>
                    {
                        ["type"] = "object",
                        ["additionalProperties"] = true
                    }
                }
            },
            ["required"] = new[] { arrayProperty }
        }, handler);
    }
}
