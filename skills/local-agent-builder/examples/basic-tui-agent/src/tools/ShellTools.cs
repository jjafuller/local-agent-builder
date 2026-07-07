using System.Diagnostics;

namespace BasicTuiAgent.Tools;

internal static class ShellTools
{
    public static async Task<string> Run(System.Text.Json.JsonElement root)
    {
        if (ToolQuota.Check("run_shell_command") is { } quotaError)
        {
            return quotaError;
        }
        var command = JsonArgs.String(root, "command");
        if (string.IsNullOrWhiteSpace(command))
        {
            return "Error: command is required.";
        }

        var psi = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("powershell", $"-NoProfile -Command {Quote(command)}")
            : new ProcessStartInfo("/bin/sh", $"-lc {Quote(command)}");
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.UseShellExecute = false;

        using var process = Process.Start(psi);
        if (process is null)
        {
            return "Error: failed to start process.";
        }
        var stdout = await process.StandardOutput.ReadToEndAsync();
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return $"Exit code: {process.ExitCode}\nSTDOUT:\n{stdout}\nSTDERR:\n{stderr}";
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
