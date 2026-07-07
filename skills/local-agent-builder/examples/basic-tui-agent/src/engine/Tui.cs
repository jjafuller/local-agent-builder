using Terminal.Gui;

namespace BasicTuiAgent.Engine;

internal static class Tui
{
    public static void Run(AgentBuilder builder, string? resumeSessionId)
    {
        Application.Init();
        var top = Application.Top;
        var win = new Window(builder.Name)
        {
            X = 0,
            Y = 1,
            Width = Dim.Fill(),
            Height = Dim.Fill()
        };

        var output = new TextView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(3),
            CanFocus = false,
            ReadOnly = true,
            WordWrap = true,
            Text = "Type a message, /config, /sessions, /files, /new, /quit, or press Esc/Ctrl+Q.\n"
        };
        var input = new TextField("")
        {
            X = 0,
            Y = Pos.Bottom(output),
            Width = Dim.Fill(10),
            CanFocus = true
        };
        var send = new Button("Send")
        {
            X = Pos.Right(input),
            Y = Pos.Top(input)
        };

        var callbacks = new TuiCallbacks(output);
        var runner = new Orchestrator(builder, callbacks, false, resumeSessionId);

        async void Submit()
        {
            var text = input.Text?.ToString() ?? "";
            input.Text = "";
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            if (HandleSlash(text, output))
            {
                return;
            }

            callbacks.Append($"\nYou: {text}\n");
            var result = await runner.RunAsync(text);
            callbacks.Append($"\nFinal: {result}\n");
        }

        send.Clicked += Submit;
        input.KeyPress += args =>
        {
            if (args.KeyEvent.Key == Key.Enter)
            {
                args.Handled = true;
                Submit();
            }
        };
        top.KeyPress += args =>
        {
            if (args.KeyEvent.Key is Key.Esc or (Key.CtrlMask | Key.Q))
            {
                args.Handled = true;
                Application.RequestStop();
            }
        };

        win.Add(output, input, send);
        top.Add(win);
        input.SetFocus();
        Application.Run();
        Application.Shutdown();
    }

    private static bool HandleSlash(string text, TextView output)
    {
        switch (text.Trim())
        {
            case "/quit":
                Application.RequestStop();
                return true;
            case "/config":
                Append(output, "\n" + Config.ToYaml() + "\n");
                return true;
            case "/sessions":
                Append(output, "\nSessions:\n" + string.Join("\n", SessionStore.ListSessions()) + "\n");
                return true;
            case "/files":
                Append(output, "\nWorkspace files:\n" + string.Join("\n", Tools.Workspace.ListFiles()) + "\n");
                return true;
            case "/new":
                Append(output, "\nStarted a fresh conversation.\n");
                return true;
            default:
                return false;
        }
    }

    private static void Append(TextView output, string text)
    {
        Application.MainLoop.Invoke(() => output.Text = $"{output.Text}{text}");
    }
}

internal sealed class TuiCallbacks(TextView output) : IAgentCallbacks
{
    public Task OnAssistantTextAsync(string agentName, string text)
    {
        Append($"\n[{agentName}]\n{text}\n");
        return Task.CompletedTask;
    }

    public Task OnToolCallAsync(string agentName, string toolName, string arguments)
    {
        Append($"\n[{agentName}] tool: {toolName} {arguments}\n");
        return Task.CompletedTask;
    }

    public Task<bool> ApproveAsync(string toolName, string arguments)
    {
        var approved = MessageBox.Query("Approval Required", $"{toolName}\n\n{arguments}", "Approve", "Deny") == 0;
        return Task.FromResult(approved);
    }

    public void Append(string text)
    {
        Application.MainLoop.Invoke(() => output.Text = $"{output.Text}{text}");
    }
}
