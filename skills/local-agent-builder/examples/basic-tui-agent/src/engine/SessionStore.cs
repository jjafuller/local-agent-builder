using System.Text.Json;

namespace BasicTuiAgent.Engine;

internal static class SessionStore
{
    private static string SessionDir
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, $".{Config.AppName}", "sessions");
        }
    }

    public static IReadOnlyList<string> ListSessions()
    {
        if (!Directory.Exists(SessionDir))
        {
            return [];
        }
        return Directory.GetFiles(SessionDir, "session_*.json")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Cast<string>()
            .ToList();
    }

    public static List<Dictionary<string, object?>> Load(string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return [];
        }

        var path = Path.Combine(SessionDir, sessionId.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? sessionId : $"{sessionId}.json");
        if (!File.Exists(path))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<Dictionary<string, object?>>>(File.ReadAllText(path)) ?? [];
    }

    public static void Save(IReadOnlyList<Dictionary<string, object?>> messages)
    {
        if (!Config.Current.Settings.EnableSessionPersistence)
        {
            return;
        }
        Directory.CreateDirectory(SessionDir);
        var id = $"session_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.json";
        File.WriteAllText(Path.Combine(SessionDir, id), JsonSerializer.Serialize(messages, new JsonSerializerOptions { WriteIndented = true }));
    }
}
