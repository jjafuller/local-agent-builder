# Implementation Recipes

When building agents with Microsoft's `agent-framework` locally, strict boilerplate structure allows developers to easily transition across local untrusted endpoints, enforce runtime limits, and extract rich document sources without cloud API dependencies.

## 1. Project Initialization & Structure

You will find scaffold projects and documentation for how to create agents in the `scaffolds` and `docs` subfolders. **DO NOT edit or touch the files inside these folders.** These are strictly read-only references.

> [!NOTE]
> While this file explains structural implementation and C#/.NET boilerplate, you **MUST** reference [`PROMPTING.md`](./PROMPTING.md) to understand how to write instructions that guide agent behavior reliably on local hardware.

**Rule: NEVER construct an agent from scratch. You MUST copy the contents of the `examples/basic-tui-agent/` directory to your main project folder as your starting point. Modify as little as possible of the scaffold—it works like a charm! Focus your changes strictly on translating the required agent structure and instructions into `src/Program.cs` and `src/Prompts.cs`, and updating the related `BasicTuiAgent.csproj`, `README.md`, and config YAML (`src/config_template.yaml`). Most of your edits should be in `src/Prompts.cs` and `src/Program.cs`. Avoid editing the core engine files (under `src/Engine/`) — in 99% of cases there is a config toggle, format variable, or SDK parameter that achieves what you need without touching engine code. Only make minimal, targeted engine edits when there is genuinely no alternative.**

**Rule: DO NOT REWRITE EXISTING TOOLS. If a tool already exists in the scaffold (e.g., file interaction tools, web search, document parsers), assume it does not require any editing or only requires minor edits. Review the implementation and docs to see if you can use it without modification, and prioritize doing so. If you need to modify it, check existing documentation and source code comments for hints/guidance, keeping changes to the absolute minimum. Rewriting an existing tool from scratch is strictly prohibited and likely incorrect.**

**Rule: PRUNE UNUSED TOOLS. The scaffold contains common reference implementations (like `web_search` and `fetch_url_to_workspace`). If the agent you are building does not need these tools, you MUST explicitly delete them from the workspace to save tokens and prevent hallucinated tool calls.**

The scaffold provides this exact structure out-of-the-box:

### Recommended Filesystem
```plaintext
your-main-project/  <-- (This is the copied examples/basic-tui-agent/ folder)
├── .env                  # Untracked API bases & dummy keys
├── .env.example          # Template for .env (checked into source control)
├── BasicTuiAgent.csproj        # Application configuration and dependencies
├── src/
│   ├── Program.cs            # Declarative AgentBuilder entrypoint
│   ├── Config.cs         # Config loader (YAML + ENV fallback)
│   ├── config_template.yaml # Scaffold configuration dictionary template
│   ├── Engine/           # Internal generic event and orchestrator loops
│   ├── Prompts.cs        # Long multi-line instruction strings
│   ├── Utils/            # Optional helpers to prune if unneeded
│   │   ├── Parsers.cs    # `markitdown` and `liteparse` conversion scripts
│   │   └── VectorStore.cs # RAG vector store (sqlite-vec, semchunk). Delete if not using RAG.
│   └── Tools/            # Agent tools grouped by logical domain
│       ├── ToolRegistry.cs     # Aggregates and exports WORKSPACE_TOOLS + RAG_TOOLS
│       ├── ToolQuota.cs         # Core quota logic
│       ├── Workspace.cs           # File system tools
│       ├── WebTools.cs          # Web fetch tools (uses `Utils/Parsers.cs`)
│       ├── TodoTools.cs        # Workflow tools
│       ├── MetaTools.cs         # Cognitive constraints
│       └── RagTools.cs          # RAG tools (semantic_search, keyword_search). Delete if not using RAG.
└── docs/                 # Included local data
```

### .NET Project Handling
Provide initial scripting configurations to the user:
```bash
dotnet restore
dotnet build
```

For system-wide command installation (creating isolated binary wrapper):
```bash
dotnet tool install --global --add-source ./nupkg basic-tui-agent
```

### Workspace File System Handling
Agents need scratchpads and memory. The scaffold provides an abstract file system togglable between Sandboxed Memory and actual Disk directories.
1. `type: "memory"` (Default): Writes and reads are stored purely in an in-process memory dictionary. Wiped on exit.
2. `type: "disk"`: Reads and writes are executed on the host's actual OS directory. Path traversal is stripped automatically.

Set this explicitly in `config.yaml`:
```yaml
settings:
  workspace:
    type: memory            # or "disk"
    dir: .                  # Only applies if type is disk
    session_isolation: true # Auto-creates timestamped run folders (e.g. run_1748192400/)
```
Note: Tools like `/files` TUI picker and agent `write_workspace_file` natively support this toggle out-of-the-box. When `session_isolation` is enabled, all file operations are transparently routed to a per-run subfolder — agents are unaware of the folder and just read/write files normally.

### Local Configuration and Secrets Isolation
Secrets belong in environment variables such as `OPENAI_API_KEY`, while runtime states (`enable_thinking`, workspace config) belong in `config.yaml`. 

**Global Agent Configuration Rules:**
- The configuration loader inherently targets a system-wide directory: `~/.{AGENT_NAME}/config.yaml` (e.g., `~/.basic-tui-agent/config.yaml`).
- On first startup, if that file is missing, the scaffold automatically creates the directory and copies its bundled `src/config_template.yaml` template directly into the user's home partition.
- Developers can overwrite this path at runtime utilizing the `--config` or `-c` CLI flag (e.g., `dotnet run -- --config ./local_config.yaml`).

Reference `examples/basic-tui-agent/src/Config.cs` for exact merging implementation and early-stage parameter extraction.

### Session Persistence Recovery Recipe

The scaffold implements a simple mechanism to manage session history. Both the agent's conversational memory and the visual TUI state are saved together into the local filesystem so they can be reloaded later.

Toggle persistence via `config.yaml`:
```yaml
settings:
  enable_session_persistence: true
```

When enabled, interactions are natively aggregated into payloads saved in `~/.{AGENT_NAME}/sessions/session_{uuid}.json`.

**TUI Recovery Commands:**
The scaffold natively implements conversational recovery without missing a beat visually. Instruct users they can type:
- `/sessions` to list recent persistent histories.
- `/resume` to open a visual dropdown and load the selected session file.

**CLI Recovery Flags:**
System persistence can be bypassed securely from the command line using:
- `dotnet run -- --list-sessions`
- `dotnet run -- --resume <session_id>` (Works interactively by booting the TUI, or headlessly if appended alongside `--prompt`)

> [!IMPORTANT]
> When using the `basic-tui-agent` scaffold to create new applications, you **MUST** update the `name` and `description` bindings in the `AgentBuilder` block inside `src/Program.cs` (which usually reads from `Config.cs`). These dictate the UI branding and internal storage namespaces.

### Conversational Memory Recipe

When `enable_conversational_memory: true`, the framework's built-in `InMemoryHistoryProvider` can automatically inject and manage histories seamlessly. You do not need to manage history lists manually.
**Reference Implementation:** State passing is completely insulated within the framework `Engine/Orchestrator.cs`. You only need to define components declaring `SubAgentConfig` definitions.

## 2. Managing the <think> Token Artifacts
Small LLMs can hallucinate unbalanced tags. You must strip them natively using regex before final user display:
```csharp
using System.Text.RegularExpressions;

static string CleanReasoningTags(string value)
{
    value = Regex.Replace(value, @"<(think|thought)>.*?</\1>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
    return Regex.Replace(value, @"<(think|thought)>.*", "", RegexOptions.Singleline | RegexOptions.IgnoreCase).Trim();
}
```

**Streaming reasoning display:** When `enable_thinking` is on, local LLMs emit reasoning via `delta.model_extra["reasoning_content"]` (not surfaced by agent-framework's `ChatCompletionClient`). This is natively parsed by the `Engine/Tui.cs`.

## 3. The `think_tool` Reflection Pattern

For non-reasoning models (or when the native `<think>` system is disabled via config to boost speed), you should force the model to simulate a structured pause by exposing a dummy tool.

This arrests "infinite loop confusion". Provide specific instructions within the tool documentation.

```csharp
internal static class MetaTools
{
    public static Task<string> Think(JsonElement root)
    {
        var reflection = JsonArgs.String(root, "reflection");
        return Task.FromResult($"Reflection recorded successfully: {reflection}");
    }
}

// Register the tool with a domain-specific description in ToolRegistry.cs.
new ToolDefinition(
    "think_tool",
    "Record a concise reflection about the current situation and next step.",
    Obj(("reflection", "string")),
    MetaTools.Think);
```

## 4. Tool Quota Management Recipe
**Rule: Always implement Tool invocation quotas to stop infinite tool-calling loops!**
1. Configure limits centrally in `config_template.yaml`. The schema dynamically supports BOTH flat integers (for simple limits) and dictionaries (for limits + rules).

> [!IMPORTANT]
> **Quotas are GLOBAL** — shared across ALL agents (orchestrator + all sub-agents) in the system. Do NOT try to define separate quotas per agent. Each key under `settings.quotas` MUST appear exactly once. YAML silently drops duplicate keys (only the last value survives), so creating separate "Orchestrator quotas" and "Sub-Agent quotas" sections with the same key names will silently clobber each other.

```yaml
settings:
  quotas:
    # Each key here becomes a {key_quota} prompt format variable automatically.
    # e.g. "delegate_tasks: 5" -> {delegate_tasks_quota} = 5 in your prompts.
    delegate_tasks: 3
    fetch_url_to_workspace: 5    # Flat integer limit
    web_search: 10               # -> {web_search_quota} = 10
    read_workspace_file:         # Dictionary config -> {read_workspace_file_quota} = 100
      limit: 100
      rules:
        max_lines: 300
    grep_workspace_file:
      limit: 100
      rules:
        max_matches: 10
```

> [!TIP]
> **Auto-populated prompt variables:** The engine automatically extracts all quota keys from config and injects them as `{key_quota}` format variables into both orchestrator and sub-agent prompts at runtime. You do NOT need to modify `Engine/Orchestrator.cs` to add new quota variables. Simply add the key in `config_template.yaml` and reference `{key_quota}` in your prompt string.

> [!WARNING]
> Because quotas can be EITHER integers or dictionaries in YAML, **DO NOT** assume every quota deserializes from an object form. Use the scaffold's `QuotaConfig` YAML converter and helper methods such as `Config.GetQuotaLimit("tool", 10)` and `Config.GetQuotaRule("read_workspace_file", "max_lines", 300)`.

2. At the start of each tool handler, call `ToolQuota.Check("tool_name")` and return its message if it reports exhaustion.
3. Inside your tool, use `Config.GetQuotaRule(toolName, ruleKey, defaultValue)` to extract specific constraints without manually parsing the config dictionary.

## 5. Universal Document Processing Without Cloud APIs
**Rule: Always use a document conversion utility such as MarkItDown or Liteparse when handling downloaded webpages, raw HTML, PDFs, and rich documents. These parsing helper functions (found in `src/Utils/Parsers.cs`) are typically NOT meant as agent tools. Avoid registering them as `ToolDefinition` values or passing them directly into the `AgentBuilder` in `src/Program.cs`. Instead, they are programmatic utilities called internally under the hood by actual agent tools (like `fetch_url_to_workspace`).**

### Microsoft MarkItDown 
Microsoft's `markitdown` provides universal parsing for text-native files (HTML, Office, basic PDF).
**Reference Implementation:** Import and utilize the safe, size-capped `convert_to_markdown` function located entirely within `examples/basic-tui-agent/src/Utils/Parsers.cs`.

## Tool Authorization (Human-In-The-Loop)

You must protect the host computer from dangerous tool execution (like executing raw bash commands or deleting systemic files).

**Rule: DO NOT hardcode human approvals inside C#/.NET logic.**
You should explicitly define all tools as `ToolDefinition` values without hardcoding approval behavior into their handlers. Do **not** put approval prompts inside individual tool methods.

Instead, the scaffolding `AgentBuilder` handles enforcing these bounds dynamically via the YAML configurations. To protect a tool with potentially dangerous outcomes, direct the user to assign it inside `config.yaml`:
```yaml
settings:
  permissions:
    my_destructive_tool: "require_approval"
```

When an agent attempts to call a tool protected via `config.yaml`, the orchestrator checks the configured permission mode and routes approval through the interactive TUI callback or blocks the call in headless mode unless `--auto-approve` is set.
### Liteparse (LlamaIndex)
For advanced PDF layout interpretation or heavy OCR via local subprocess execution, utilize Node.js-based `@llamaindex/liteparse`.
**Reference Implementation:** Use the `extract_advanced_pdf` (or `robust_ocr_parse`) function natively baked into `examples/basic-tui-agent/src/Utils/Parsers.cs` to seamlessly execute CLI extraction.

## 6. Sub-Agent Delegation with TUI Streaming
**Rule: To enable deeply nested sub-agents with live UI token streams, DO NOT expose sub-agents as ordinary tools.**
Instead, use the scaffold's `delegate_tasks` wrapper so nested agent output can propagate up to the chat UI. 
You **MUST** strictly define agents using the pattern implemented in `examples/basic-tui-agent/src/Program.cs`. Do not try to write the framework manual intercept blocks.

> [!WARNING]
> **CRITICAL SUB-AGENT CODING RULES:**
> 1. **Location:** You **MUST** define delegation logic through standard `SubAgentConfig(tools=[...])` parameters in `src/Program.cs`. The engine automatically builds concurrent pipelines.
> 2. **Scoped Child Registry for Nested Delegation:** The orchestration engine already natively supports nested sub-agent delegation out-of-the-box (e.g. Orchestrator -> Search Sub-Agent -> Page Analyzer Sub-Agent). You MUST declare each agent's direct children in `src/Program.cs` and pass only the orchestrator's direct children to the `AgentBuilder` (e.g. `[searcher]`, with `searcher` holding `[analyzer]`). The engine automatically injects the `delegate_tasks` tool into any agent that has children — do NOT modify `src/Engine/Orchestrator.cs` to add delegation support.
> 3. **Recursive Tracking:** Parent agents use shared async state and bounded task scheduling so nested delegation does not deadlock.
> 4. **Concurrency:** Always use a `SemaphoreSlim` tied to `Config.Current.Settings.Concurrency.MaxConcurrentTasks`.

### Bounded Concurrency Implementations
When implementing concurrent scatter-gather operations:
1. Ensure you utilize a `SemaphoreSlim` loaded from the local configurations to throttle the event loop natively, protecting the machine from queue exhaustion.
2. Rely on the shared quota state carried through async execution. Do not clear or reset it inside child tasks; all agents must draw from the same quota pool.

**Customizing UI Output:** When triggering callbacks across overlapping tasks, you MUST explicitly pass the agent name to correctly label nested streams dynamically in the UI console:
```csharp
await callbacks.OnAssistantTextAsync($"SubAgent_{taskName}", updateText);
```

## 7. Headless Execution (Cron/Batch processing)
Agents built using this scaffold natively support headless CLI operations for server-side or batch processing scripts.

By skipping the TUI and writing to stdout, you can trigger one-shot tasks:
```bash
dotnet run -- --prompt "Analyze the provided log files and output a markdown summary."
```
This is fully baked into the scaffold startup path in `src/Program.cs` and the orchestration loop in `src/Engine/Orchestrator.cs`.

### 7.1 Required Artifact Enforcement
When running in headless mode, you can optionally enforce that the agent produces a specific file before terminating. If the agent attempts to complete the task without creating this file, the engine will intercept the exit, inject a warning prompt, and push the agent to continue.
To enable this, set `required_artifact` in `config.yaml`:
```yaml
settings:
  workspace:
    required_artifact: "final_report.md"
```
This check triggers exactly once per session to avoid infinite loops.

### 7.2 Global Auto-Approvals for Automations
Headless scripts will naturally halt and silently fail if an agent attempts to execute an `always_require` Human-in-the-Loop tool without an interactive UI attached.

For full pipeline automation unbothered by these explicit constraints, you **MUST** provide the `--auto-approve` argument. You can deploy this global flag universally across both Headless batch systems and Terminal.Gui TUI contexts to dynamically bypass all widget suspensions.
```bash
dotnet run -- --prompt "Delete all unneeded files in the scratch directory" --auto-approve
```

### 7.3 Background Mailbox Daemon Integration (Stage 2 Add-on)
Agents can optionally be wrapped into a background email-driven workflow where a dedicated process polls an inbox, injects emails into the agent via `--prompt-file`, and replies with the output.
**Rule: This is a Stage 2 workflow. If a user asks you to integrate an agent with email or run it as a background service answering messages, you MUST read and implement the rules specifically found in [`MAILBOX.md`](./MAILBOX.md) and deploy the optional `mailbox-daemon-addon` scaffold.** Do not attempt to embed email IMAP/SMTP protocols into `Program.cs` or the agent's tools directly.

## 8. Todo Checklist Tracking Strategy
**Rule: Always use Markdown Checkbox Lists for agent tasks tracking.**
Instead of creating isolated, stateful backend functions that append strings one-by-one to a hidden list, you should force the agent to update and rewrite a universal Markdown file. The `write_todos` and `read_todos` provided in the scaffold utilize this pattern natively.

When building workflows, explicitly include prompts defining the exact markdown standard so orchestrators can track completion states visibly:
```markdown
1. Create a TODO list via `write_todos()` using `- [ ]` checkboxes.
2. Read uncompleted tasks from `read_todos()`.
3. Immediately rewrite the ENTIRE list using `write_todos()` marking the completed task as `- [x]` when finished.
```
