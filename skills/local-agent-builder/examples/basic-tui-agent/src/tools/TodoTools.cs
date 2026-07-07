namespace BasicTuiAgent.Tools;

internal static class TodoTools
{
    public static Task<string> WriteTodos(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("write_todos") is { } quotaError)
        {
            return Task.FromResult(quotaError);
        }

        return Task.FromResult(Workspace.Write("TODO.md", JsonArgs.String(root, "content")));
    }

    public static Task<string> ReadTodos(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("read_todos") is { } quotaError)
        {
            return Task.FromResult(quotaError);
        }

        return Task.FromResult(Workspace.Read("TODO.md") ?? "No TODO.md found.");
    }
}
