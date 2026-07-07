using System.Net;
using System.Text.RegularExpressions;

namespace BasicTuiAgent.Tools;

internal static partial class WebTools
{
    private static readonly HttpClient Http = new();

    public static async Task<string> FetchUrlToWorkspace(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("fetch_url_to_workspace") is { } quotaError)
        {
            return quotaError;
        }
        var url = JsonArgs.String(root, "url");
        var filename = JsonArgs.String(root, "filename");
        var convert = JsonArgs.Bool(root, "convert_to_md", true);

        try
        {
            var text = await Http.GetStringAsync(url);
            if (convert)
            {
                text = StripHtml(text);
                if (!filename.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                {
                    filename += ".md";
                }
            }
            return Workspace.Write(filename, text.Length > 5_000_000 ? text[..5_000_000] : text);
        }
        catch (Exception ex)
        {
            return $"Failed: {ex.Message}";
        }
    }

    public static async Task<string> WebSearch(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("web_search") is { } quotaError)
        {
            return quotaError;
        }
        var query = Uri.EscapeDataString(JsonArgs.String(root, "query"));
        var max = JsonArgs.Int(root, "max_results", 5);
        try
        {
            var html = await Http.GetStringAsync($"https://duckduckgo.com/html/?q={query}");
            var matches = ResultRegex().Matches(html).Take(max).Select(m =>
            {
                var url = WebUtility.HtmlDecode(m.Groups[1].Value);
                var title = WebUtility.HtmlDecode(StripHtml(m.Groups[2].Value));
                return $"## {title}\nURL: {url}";
            }).ToList();
            return matches.Count == 0 ? "No search results found." : string.Join("\n\n", matches);
        }
        catch (Exception ex)
        {
            return $"Search failed: {ex.Message}";
        }
    }

    private static string StripHtml(string html)
    {
        var withoutScripts = Regex.Replace(html, "<(script|style|nav|footer)[\\s\\S]*?</\\1>", "", RegexOptions.IgnoreCase);
        var text = Regex.Replace(withoutScripts, "<[^>]+>", "\n");
        return WebUtility.HtmlDecode(Regex.Replace(text, "\\n{3,}", "\n\n")).Trim();
    }

    [GeneratedRegex("<a rel=\"nofollow\" class=\"result__a\" href=\"([^\"]+)\">([\\s\\S]*?)</a>", RegexOptions.IgnoreCase)]
    private static partial Regex ResultRegex();
}
