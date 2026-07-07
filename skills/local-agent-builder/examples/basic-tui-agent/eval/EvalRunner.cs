using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BasicTuiAgent.Eval;

internal static class EvalRunner
{
    public static async Task<int> RunAsync(string[] args)
    {
        var dataset = GetArg(args, "--dataset", "eval/dataset.jsonl");
        var output = GetArg(args, "--output", "eval/results.jsonl");
        var config = GetArg(args, "--config", "");
        var limit = int.Parse(GetArg(args, "--limit", "0"));
        var items = File.ReadLines(dataset)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => JsonSerializer.Deserialize<Dictionary<string, object?>>(line)!)
            .Take(limit > 0 ? limit : int.MaxValue)
            .ToList();

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        foreach (var item in items)
        {
            var query = item.TryGetValue("query", out var q) ? Convert.ToString(q) ?? "" : "";
            var psi = new ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            psi.ArgumentList.Add("run");
            psi.ArgumentList.Add("--no-build");
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add("--prompt");
            psi.ArgumentList.Add(query);
            psi.ArgumentList.Add("--auto-approve");
            if (!string.IsNullOrWhiteSpace(config))
            {
                psi.ArgumentList.Add("--config");
                psi.ArgumentList.Add(config);
            }

            using var proc = Process.Start(psi)!;
            var stdout = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();
            var score = Score(item, stdout);
            await File.AppendAllTextAsync(output, JsonSerializer.Serialize(new
            {
                timestamp = DateTimeOffset.UtcNow,
                query,
                eval_type = GetString(item, "eval_type", "contains"),
                score,
                exit_code = proc.ExitCode,
                output = stdout
            }) + Environment.NewLine);
        }
        return 0;
    }

    private static string GetArg(string[] args, string name, string fallback)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name)
            {
                return args[i + 1];
            }
        }
        return fallback;
    }

    private static double Score(Dictionary<string, object?> item, string output)
    {
        var evalType = GetString(item, "eval_type", "contains");
        if (!item.TryGetValue("criteria", out var rawCriteria) || rawCriteria is not JsonElement criteria || criteria.ValueKind != JsonValueKind.Array)
        {
            return string.IsNullOrWhiteSpace(output) ? 0.0 : 1.0;
        }

        var total = 0.0;
        var earned = 0.0;
        foreach (var criterion in criteria.EnumerateArray())
        {
            var weight = criterion.TryGetProperty("weight", out var weightEl) && weightEl.TryGetDouble(out var parsedWeight) ? parsedWeight : 1.0;
            total += weight;
            if (evalType == "regex")
            {
                var pattern = criterion.TryGetProperty("pattern", out var patternEl) ? patternEl.GetString() ?? "" : "";
                if (!string.IsNullOrWhiteSpace(pattern) && Regex.IsMatch(output, pattern, RegexOptions.IgnoreCase))
                {
                    earned += weight;
                }
            }
            else
            {
                var answer = criterion.TryGetProperty("answer", out var answerEl) ? answerEl.GetString() ?? "" : "";
                if (!string.IsNullOrWhiteSpace(answer) && output.Contains(answer, StringComparison.OrdinalIgnoreCase))
                {
                    earned += weight;
                }
            }
        }

        return total <= 0 ? 0.0 : Math.Round(earned / total, 3);
    }

    private static string GetString(Dictionary<string, object?> item, string key, string fallback)
    {
        if (!item.TryGetValue(key, out var value))
        {
            return fallback;
        }
        return value is JsonElement element && element.ValueKind == JsonValueKind.String ? element.GetString() ?? fallback : Convert.ToString(value) ?? fallback;
    }
}
