namespace BasicTuiAgent;

internal sealed class CliOptions
{
    public string? Prompt { get; private init; }
    public bool AutoApprove { get; private init; }
    public bool ListSessions { get; private init; }
    public string? ResumeSessionId { get; private init; }

    public static CliOptions Parse(string[] args)
    {
        string? prompt = null;
        bool autoApprove = false;
        bool listSessions = false;
        string? resume = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--prompt" when i + 1 < args.Length:
                    prompt = args[++i];
                    break;
                case "--prompt-file" when i + 1 < args.Length:
                    prompt = File.ReadAllText(args[++i]);
                    break;
                case "--auto-approve":
                    autoApprove = true;
                    break;
                case "--list-sessions":
                    listSessions = true;
                    break;
                case "--resume" when i + 1 < args.Length:
                    resume = args[++i];
                    break;
            }
        }

        return new CliOptions
        {
            Prompt = prompt,
            AutoApprove = autoApprove,
            ListSessions = listSessions,
            ResumeSessionId = resume
        };
    }
}
