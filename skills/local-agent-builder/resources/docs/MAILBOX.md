# Mailbox Background Host Pattern

When building an agentic workflow that needs to be accessed via email, keep the mailbox transport outside the agent scaffold.

**Rule: Do NOT add IMAP/SMTP logic to `Program.cs`. Email processing MUST be delegated to a separate background host/service that invokes the agent headlessly.**

This is an optional **Stage 2 Add-on**. The core agent remains a normal .NET CLI/TUI application.

## The Background Host Architecture
The mailbox host runs infinitely in the background, handling email requests for local agents. It prevents VRAM starvation by queueing inbound jobs and managing concurrency limits (`MAX_CONCURRENT_AGENTS=1`).

1. **One Inbox:** The daemon polls the IMAP server.
2. **Handler Registry:** The host maps email prefixes/tags to local agent commands.
3. **Routing & Queue:** Incoming emails matching a handler's `AgentTag` (using case-insensitive `StartsWith`) are appended to a queue as `QUEUED`.
4. **Execution:** The host drains the queue up to the concurrency limit, writes each request body to a prompt file, and runs the agent with `--prompt-file`.

## The `STATUS` and `STOP` Intercepts
Sasori handles operational control automatically without touching the agent code:
- **Global `STATUS`**: A user emailing "STATUS" with no thread tag will receive a list of all `RUNNING` agents.
- **Thread `STATUS`**: Replying "STATUS" inside a thread dynamically reads the tail of the saved stdout log and replies with elapsed runtime and logs.
- **`STOP`**: Sends a cancellation signal to the mapped process and drops the thread to `STOPPED`.

## Writing a Handler (Your Role)

When the user requests email support, write a separate C# mailbox host/handler structured like this:

```csharp
using System.Diagnostics;
using System.Text.RegularExpressions;

public sealed class MailboxRequest
{
    public required string ThreadId { get; init; }
    public required string Body { get; init; }
}

public sealed class MailboxReply
{
    public required string Text { get; init; }
    public List<string> Attachments { get; init; } = [];
}

public sealed class MyAgentHandler
{
    public string AgentTag => "[my-agent]";
    public string AgentCommand => "my-agent";

    public async Task<MailboxReply> RunAsync(MailboxRequest request, CancellationToken cancellationToken)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "my-agent-mailbox", request.ThreadId);
        Directory.CreateDirectory(workDir);

        var promptFile = Path.Combine(workDir, "prompt.txt");
        var stdoutFile = Path.Combine(workDir, "stdout.log");
        await File.WriteAllTextAsync(promptFile, request.Body, cancellationToken);

        var process = Process.Start(new ProcessStartInfo
        {
            FileName = AgentCommand,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        }.WithArguments("--prompt-file", promptFile, "--auto-approve"));

        if (process is null)
        {
            return new MailboxReply { Text = "Failed to start the local agent." };
        }

        var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        await File.WriteAllTextAsync(stdoutFile, stdout, cancellationToken);

        return ProcessResult(stdout);
    }

    private static MailboxReply ProcessResult(string stdout)
    {
        var reply = new MailboxReply { Text = stdout };
        var match = Regex.Match(stdout, @"REPORT_SAVED:\s*(.+\.pdf)", RegexOptions.IgnoreCase);
        if (match.Success)
        {
            reply.Attachments.Add(match.Groups[1].Value.Trim());
            reply.Text = stdout.Replace(match.Value, "See attached report.");
        }
        return reply;
    }
}

public static class ProcessStartInfoExtensions
{
    public static ProcessStartInfo WithArguments(this ProcessStartInfo info, params string[] args)
    {
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }
        return info;
    }
}
```

Keep any mailbox handler in a separate .NET host/service and have it call the agent through headless CLI flags instead of embedding transport logic in the agent core.
