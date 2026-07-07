namespace BasicTuiAgent.Tools;

internal static class ToolRegistry
{
    public static readonly IReadOnlyList<ToolDefinition> WorkspaceTools =
    [
        new("read_workspace_file", "Read a stored text file with optional 1-indexed start_line and end_line bounds.", Obj(("filename", "string"), ("start_line", "integer"), ("end_line", "integer")), WorkspaceFileTools.ReadFile),
        new("write_workspace_file", "Save content to the workspace.", Obj(("filename", "string"), ("content", "string")), WorkspaceFileTools.WriteFile),
        new("list_workspace_files", "List all files in the workspace.", Obj(), WorkspaceFileTools.List),
        new("grep_workspace_file", "Search a regex pattern within a workspace file.", Obj(("filename", "string"), ("pattern", "string"), ("context_lines", "integer")), WorkspaceFileTools.Grep),
        new("remove_workspace_file", "Delete a file from the workspace.", Obj(("filename", "string")), WorkspaceFileTools.Remove),
        new("fetch_url_to_workspace", "Fetch external web content and save it directly to the workspace.", Obj(("url", "string"), ("filename", "string"), ("convert_to_md", "boolean")), WebTools.FetchUrlToWorkspace),
        new("web_search", "Search the web for a query and return compact results.", Obj(("query", "string"), ("max_results", "integer"), ("topic", "string")), WebTools.WebSearch),
        new("write_todos", "Rewrite TODO.md with a markdown checkbox list.", Obj(("content", "string")), TodoTools.WriteTodos),
        new("read_todos", "Read TODO.md from the workspace.", Obj(), TodoTools.ReadTodos),
        new("think_tool", "Record a concise reflection about the current situation and next step.", Obj(("reflection", "string")), MetaTools.Think),
        new("run_shell_command", "Run a local shell command. This requires approval by default.", Obj(("command", "string")), ShellTools.Run)
    ];

    private static Dictionary<string, object?> Obj(params (string Name, string Type)[] props)
    {
        return new Dictionary<string, object?>
        {
            ["type"] = "object",
            ["properties"] = props.ToDictionary(
                p => p.Name,
                p => (object?)new Dictionary<string, object?> { ["type"] = p.Type }),
            ["required"] = props.Where(p => p.Name is not ("start_line" or "end_line" or "context_lines" or "max_results" or "topic" or "convert_to_md")).Select(p => p.Name).ToArray()
        };
    }
}
