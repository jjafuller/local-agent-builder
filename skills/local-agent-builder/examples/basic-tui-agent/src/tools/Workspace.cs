using System.Text.RegularExpressions;

namespace BasicTuiAgent.Tools;

internal static class Workspace
{
    private static readonly Dictionary<string, string> Memory = [];
    private static readonly AsyncLocal<string> SessionDir = new();

    public static void BeginSessionIfNeeded()
    {
        SessionDir.Value = Config.Current.Settings.Workspace.SessionIsolation ? $"run_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}" : "";
    }

    public static IReadOnlyList<string> ListFiles()
    {
        var session = SessionDir.Value ?? "";
        if (Config.Current.Settings.Workspace.Type.Equals("disk", StringComparison.OrdinalIgnoreCase))
        {
            var dir = string.IsNullOrWhiteSpace(session)
                ? Config.Current.Settings.Workspace.Dir
                : Path.Combine(Config.Current.Settings.Workspace.Dir, session);
            if (!Directory.Exists(dir))
            {
                return [];
            }
            return Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(dir, path).Replace('\\', '/'))
                .ToList();
        }

        return string.IsNullOrWhiteSpace(session)
            ? Memory.Keys.ToList()
            : Memory.Keys.Where(k => k.StartsWith(session + "/", StringComparison.Ordinal)).Select(k => k[(session.Length + 1)..]).ToList();
    }

    public static string? Read(string filename)
    {
        var path = SafePath(filename);
        if (path is null)
        {
            return null;
        }
        if (Config.Current.Settings.Workspace.Type.Equals("disk", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        return Memory.TryGetValue(path, out var content) ? content : null;
    }

    public static string Write(string filename, string content)
    {
        var path = SafePath(filename);
        if (path is null)
        {
            return $"Error: Invalid filename '{filename}'.";
        }
        if (Config.Current.Settings.Workspace.Type.Equals("disk", StringComparison.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return $"Wrote '{filename}' to disk.";
        }
        Memory[path] = content;
        return $"Wrote '{filename}' to memory.";
    }

    public static string Remove(string filename)
    {
        var path = SafePath(filename);
        if (path is null)
        {
            return $"Error: Invalid filename '{filename}'.";
        }
        if (Config.Current.Settings.Workspace.Type.Equals("disk", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(path))
            {
                return $"Error: '{filename}' not found.";
            }
            File.Delete(path);
            return $"Deleted: {filename}";
        }
        return Memory.Remove(path) ? $"Deleted: {filename}" : $"Error: '{filename}' not found.";
    }

    private static string? SafePath(string filename)
    {
        if (filename.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(filename))
        {
            return null;
        }
        var session = SessionDir.Value ?? "";
        var effective = string.IsNullOrWhiteSpace(session) ? filename : Path.Combine(session, filename);
        return Config.Current.Settings.Workspace.Type.Equals("disk", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(Config.Current.Settings.Workspace.Dir, effective)
            : effective.Replace('\\', '/');
    }
}

internal static partial class WorkspaceFileTools
{
    public static Task<string> ReadFile(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("read_workspace_file") is { } quotaError)
        {
            return Task.FromResult(quotaError);
        }
        var filename = JsonArgs.String(root, "filename");
        var startLine = Math.Max(1, JsonArgs.Int(root, "start_line", 1));
        var endLine = JsonArgs.Int(root, "end_line", -1);
        var content = Workspace.Read(filename);
        if (content is null)
        {
            return Task.FromResult($"Error: '{filename}' not found.");
        }
        var lines = content.Split('\n');
        var total = lines.Length;
        if (endLine == -1)
        {
            endLine = total;
        }
        var end = Math.Min(total, endLine);
        var maxLines = Config.GetQuotaRule("read_workspace_file", "max_lines", 300);
        if (end - startLine + 1 > maxLines)
        {
            return Task.FromResult($"Error: Requested too many lines. Limit is {maxLines} lines per read.");
        }
        return Task.FromResult($"--- {filename} [Lines {startLine}-{end} of {total}] ---\n" + string.Join('\n', lines.Skip(startLine - 1).Take(end - startLine + 1)));
    }

    public static Task<string> WriteFile(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("write_workspace_file") is { } quotaError)
        {
            return Task.FromResult(quotaError);
        }
        return Task.FromResult(Workspace.Write(JsonArgs.String(root, "filename"), JsonArgs.String(root, "content")));
    }

    public static Task<string> List(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("list_workspace_files") is { } quotaError)
        {
            return Task.FromResult(quotaError);
        }
        var files = Workspace.ListFiles();
        return Task.FromResult(files.Count == 0 ? "Workspace empty." : string.Join("\n", files.Select(f => $"{f} (Chars: {Workspace.Read(f)?.Length ?? 0})")));
    }

    public static Task<string> Grep(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("grep_workspace_file") is { } quotaError)
        {
            return Task.FromResult(quotaError);
        }
        var filename = JsonArgs.String(root, "filename");
        var pattern = JsonArgs.String(root, "pattern");
        var context = JsonArgs.Int(root, "context_lines", 2);
        var content = Workspace.Read(filename);
        if (content is null)
        {
            return Task.FromResult($"Error: '{filename}' not found.");
        }
        var lines = content.Split('\n');
        var maxMatches = Config.GetQuotaRule("grep_workspace_file", "max_matches", 10);
        var regex = new Regex(pattern, RegexOptions.IgnoreCase);
        var output = new List<string>();
        for (var i = 0; i < lines.Length && output.Count < maxMatches * (context * 2 + 2); i++)
        {
            if (!regex.IsMatch(lines[i]))
            {
                continue;
            }
            output.Add($"--- Match near line {i + 1} ---");
            for (var j = Math.Max(0, i - context); j < Math.Min(lines.Length, i + context + 1); j++)
            {
                output.Add($"{j + 1:0000}{(j == i ? "> " : "  ")}{lines[j]}");
            }
        }
        return Task.FromResult(output.Count == 0 ? $"No matches found for '{pattern}'." : string.Join("\n", output));
    }

    public static Task<string> Remove(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("remove_workspace_file") is { } quotaError)
        {
            return Task.FromResult(quotaError);
        }
        return Task.FromResult(Workspace.Remove(JsonArgs.String(root, "filename")));
    }
}
