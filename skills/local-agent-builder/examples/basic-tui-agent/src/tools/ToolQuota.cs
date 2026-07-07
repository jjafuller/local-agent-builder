namespace BasicTuiAgent.Tools;

internal static class ToolQuota
{
    private static readonly AsyncLocal<Dictionary<string, QuotaState>?> Current = new();

    public static void Begin(IReadOnlyDictionary<string, QuotaConfig> quotas)
    {
        Current.Value = quotas.ToDictionary(k => k.Key, v => new QuotaState(v.Value.Limit));
    }

    public static string? Check(string toolName)
    {
        var quotas = Current.Value;
        if (quotas is null || !quotas.TryGetValue(toolName, out var state))
        {
            return null;
        }
        if (state.Used >= state.Limit)
        {
            state.Used++;
            if (state.Used > state.Limit + 3)
            {
                return $"Error: Agent trapped in loop. Quota exceeded multiple times for {toolName}.";
            }
            return $"Error: Quota reached. You have used '{toolName}' {state.Limit} times. Stop using it and summarize what happened.";
        }
        state.Used++;
        return null;
    }

    private sealed class QuotaState(int limit)
    {
        public int Limit { get; } = limit;
        public int Used { get; set; }
    }
}
