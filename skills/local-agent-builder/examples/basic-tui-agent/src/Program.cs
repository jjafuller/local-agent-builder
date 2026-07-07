using BasicTuiAgent.Engine;
using BasicTuiAgent.Eval;
using BasicTuiAgent.Tools;

namespace BasicTuiAgent;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Config.Load(args);

        if (args.Contains("--eval"))
        {
            return await EvalRunner.RunAsync(args.Where(arg => arg != "--eval").ToArray());
        }

        var researcher = new SubAgentConfig(
            "Researcher",
            Prompts.SubAgentInstructions,
            ToolRegistry.WorkspaceTools);

        var app = new AgentBuilder(
            Config.AppTitle,
            Config.AppDescription,
            Prompts.OrchestratorInstructions,
            ToolRegistry.WorkspaceTools,
            [researcher]);

        var options = CliOptions.Parse(args);
        if (options.ListSessions)
        {
            foreach (var session in SessionStore.ListSessions())
            {
                Console.WriteLine(session);
            }
            return 0;
        }

        if (!string.IsNullOrWhiteSpace(options.Prompt))
        {
            var runner = new Orchestrator(app, new ConsoleCallbacks(options.AutoApprove), options.AutoApprove, options.ResumeSessionId);
            var result = await runner.RunAsync(options.Prompt);
            Console.WriteLine(result);
            return 0;
        }

        Tui.Run(app, options.ResumeSessionId);
        return 0;
    }
}
