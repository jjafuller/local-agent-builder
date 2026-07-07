using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace BasicTuiAgent;

internal static class Config
{
    public const string AppName = "basic-tui-agent";
    public const string AppTitle = "Basic TUI Agent";
    public const string AppDescription = "Basic TUI Agent Scaffold";

    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .WithTypeConverter(new QuotaConfigYamlConverter())
        .IgnoreUnmatchedProperties()
        .Build();

    private static readonly ISerializer Serializer = new SerializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .WithTypeConverter(new QuotaConfigYamlConverter())
        .Build();

    public static AppConfig Current { get; private set; } = AppConfig.Default();
    public static string ConfigPath { get; private set; } = "";

    public static void Load(string[] args)
    {
        ConfigPath = GetConfigPath(args);
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);

        if (!File.Exists(ConfigPath))
        {
            var bundled = Path.Combine(AppContext.BaseDirectory, "src", "config_template.yaml");
            if (!File.Exists(bundled))
            {
                bundled = Path.Combine(AppContext.BaseDirectory, "config_template.yaml");
            }

            if (File.Exists(bundled))
            {
                File.Copy(bundled, ConfigPath);
            }
            else
            {
                File.WriteAllText(ConfigPath, Serializer.Serialize(AppConfig.Default()));
            }
        }

        var yaml = File.ReadAllText(ConfigPath);
        var loaded = Deserializer.Deserialize<AppConfig>(yaml) ?? AppConfig.Default();
        Current = AppConfig.Merge(AppConfig.Default(), loaded);

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENAI_API_BASE")))
        {
            Current.Api.OpenAiBaseUrl = Environment.GetEnvironmentVariable("OPENAI_API_BASE")!;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENAI_MODEL")))
        {
            Current.Api.OpenAiModel = Environment.GetEnvironmentVariable("OPENAI_MODEL")!;
        }

        Current.Settings.Workspace.Dir = ExpandPath(Current.Settings.Workspace.Dir);
    }

    public static void Save()
    {
        File.WriteAllText(ConfigPath, Serializer.Serialize(Current));
    }

    public static int GetQuotaLimit(string key, int fallback)
    {
        return Current.Settings.Quotas.TryGetValue(key, out var quota) ? quota.Limit : fallback;
    }

    public static int GetQuotaRule(string key, string rule, int fallback)
    {
        if (!Current.Settings.Quotas.TryGetValue(key, out var quota))
        {
            return fallback;
        }
        return quota.Rules.TryGetValue(rule, out var value) ? value : fallback;
    }

    public static Dictionary<string, object?> GetQuotaFormatVars()
    {
        return Current.Settings.Quotas.ToDictionary(k => $"{k.Key}_quota", v => (object?)v.Value.Limit);
    }

    public static string ToYaml() => Serializer.Serialize(Current);

    private static string GetConfigPath(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] is "--config" or "-c")
            {
                return Path.GetFullPath(args[i + 1]);
            }
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, $".{AppName}", "config.yaml");
    }

    private static string ExpandPath(string value)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var expanded = value.Replace("{APP_NAME}", AppName, StringComparison.Ordinal);
        if (expanded.StartsWith("~"))
        {
            expanded = Path.Combine(home, expanded[1..].TrimStart('/', '\\'));
        }
        return Path.GetFullPath(expanded);
    }
}

internal sealed class AppConfig
{
    public ApiConfig Api { get; set; } = new();
    public SettingsConfig Settings { get; set; } = new();

    public static AppConfig Default() => new()
    {
        Api = new ApiConfig(),
        Settings = SettingsConfig.Default()
    };

    public static AppConfig Merge(AppConfig defaults, AppConfig loaded)
    {
        loaded.Api.OpenAiBaseUrl ??= defaults.Api.OpenAiBaseUrl;
        loaded.Api.OpenAiModel ??= defaults.Api.OpenAiModel;
        loaded.Settings ??= defaults.Settings;
        loaded.Settings.Workspace ??= defaults.Settings.Workspace;
        loaded.Settings.Concurrency ??= defaults.Settings.Concurrency;
        loaded.Settings.Quotas ??= defaults.Settings.Quotas;
        loaded.Settings.Permissions ??= defaults.Settings.Permissions;
        return loaded;
    }
}

internal sealed class ApiConfig
{
    public string OpenAiBaseUrl { get; set; } = "http://localhost:8080/v1";
    public string OpenAiModel { get; set; } = "local-model";
}

internal sealed class SettingsConfig
{
    public bool EnableThinking { get; set; }
    public bool EnableConversationalMemory { get; set; } = true;
    public bool EnableSessionPersistence { get; set; } = true;
    public ConcurrencyConfig Concurrency { get; set; } = new();
    public WorkspaceConfig Workspace { get; set; } = new();
    public Dictionary<string, QuotaConfig> Quotas { get; set; } = [];
    public Dictionary<string, string> Permissions { get; set; } = [];

    public static SettingsConfig Default() => new()
    {
        Quotas = new Dictionary<string, QuotaConfig>
        {
            ["delegate_tasks"] = new(3),
            ["fetch_url_to_workspace"] = new(5),
            ["write_workspace_file"] = new(20),
            ["read_workspace_file"] = new(50, new Dictionary<string, int> { ["max_lines"] = 300 }),
            ["grep_workspace_file"] = new(50, new Dictionary<string, int> { ["max_matches"] = 10 })
        },
        Permissions = new Dictionary<string, string>
        {
            ["run_shell_command"] = "require_approval",
            ["remove_workspace_file"] = "require_approval"
        }
    };
}

internal sealed class ConcurrencyConfig
{
    public int MaxConcurrentTasks { get; set; } = 2;
}

internal sealed class WorkspaceConfig
{
    public string Type { get; set; } = "memory";
    public string Dir { get; set; } = "~/.{APP_NAME}/workspace";
    public bool SessionIsolation { get; set; }
    public string? RequiredArtifact { get; set; }
}

internal sealed class QuotaConfig
{
    public int Limit { get; set; }
    public Dictionary<string, int> Rules { get; set; } = [];

    public QuotaConfig()
    {
    }

    public QuotaConfig(int limit, Dictionary<string, int>? rules = null)
    {
        Limit = limit;
        Rules = rules ?? [];
    }
}

internal sealed class QuotaConfigYamlConverter : IYamlTypeConverter
{
    public bool Accepts(Type type) => type == typeof(QuotaConfig);

    public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
    {
        if (parser.Current is Scalar scalar)
        {
            parser.MoveNext();
            return new QuotaConfig(int.TryParse(scalar.Value, out var limit) ? limit : 0);
        }

        var result = new QuotaConfig();
        parser.Consume<MappingStart>();
        while (!parser.TryConsume<MappingEnd>(out _))
        {
            var key = parser.Consume<Scalar>().Value;
            if (key == "limit")
            {
                result.Limit = int.Parse(parser.Consume<Scalar>().Value);
            }
            else if (key == "rules")
            {
                parser.Consume<MappingStart>();
                while (!parser.TryConsume<MappingEnd>(out _))
                {
                    var ruleKey = parser.Consume<Scalar>().Value;
                    result.Rules[ruleKey] = int.Parse(parser.Consume<Scalar>().Value);
                }
            }
            else
            {
                parser.SkipThisAndNestedEvents();
            }
        }
        return result;
    }

    public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer)
    {
        var quota = (QuotaConfig)value!;
        if (quota.Rules.Count == 0)
        {
            emitter.Emit(new Scalar(quota.Limit.ToString()));
            return;
        }

        emitter.Emit(new MappingStart());
        emitter.Emit(new Scalar("limit"));
        emitter.Emit(new Scalar(quota.Limit.ToString()));
        emitter.Emit(new Scalar("rules"));
        emitter.Emit(new MappingStart());
        foreach (var rule in quota.Rules)
        {
            emitter.Emit(new Scalar(rule.Key));
            emitter.Emit(new Scalar(rule.Value.ToString()));
        }
        emitter.Emit(new MappingEnd());
        emitter.Emit(new MappingEnd());
    }
}
