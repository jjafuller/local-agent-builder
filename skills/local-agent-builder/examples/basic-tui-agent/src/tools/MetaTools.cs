namespace BasicTuiAgent.Tools;

internal static class MetaTools
{
    public static Task<string> Think(System.Text.Json.JsonElement root)
    {
        var reflection = JsonArgs.String(root, "reflection");
        return Task.FromResult($"Reflection recorded successfully: {reflection}");
    }
}
