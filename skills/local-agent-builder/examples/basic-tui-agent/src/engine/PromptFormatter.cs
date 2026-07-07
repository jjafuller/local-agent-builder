using System.Text.RegularExpressions;

namespace BasicTuiAgent.Engine;

internal static partial class PromptFormatter
{
    public static string Format(string template, IReadOnlyDictionary<string, object?> values)
    {
        return PlaceholderRegex().Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            return values.TryGetValue(key, out var value) ? Convert.ToString(value) ?? "" : match.Value;
        });
    }

    [GeneratedRegex(@"\{([a-zA-Z0-9_]+)\}")]
    private static partial Regex PlaceholderRegex();
}
