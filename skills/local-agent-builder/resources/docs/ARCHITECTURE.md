# Architecture Rules for Local Agents

When designing a new local agent, you must evaluate the best architecture for the user based on the complexity of their task.

> [!CAUTION]
> **ANTI-PATTERNS (WHAT NOT TO DO):**
> 1. **Do NOT ask the user what model they are using.** The scaffold is pre-optimized for small local LLMs (e.g., via config quotas, context isolation, and prompt engineering). Assume the user is using a small local LLM.
> 2. **Do NOT design unbounded parallel execution pipelines.** When writing tools that spawn multiple sub-agents (e.g. `delegate_tasks`), you MUST use an `SemaphoreSlim` tied to the user's configured `max_concurrency`. This ensures that even if an agent delegates 50 tasks at once, they queue gracefully and never exceed the configured maximum concurrency limits. Furthermore, to prevent recursive deadlocks, a parent agent waiting on gathering its children MUST yield its semaphore token back to the pool via `AsyncLocal state` (see `src/Engine/Orchestrator.cs` for implementation).
> 3. **Concurrent vs Sequential Confusion:** Do NOT instruct the Orchestrator to batched-delegate dependent tasks (e.g., `Task B requires Task A`). Prompts must strictly guide the agent to perform sequential logic for dependent chains, reserving `Task.WhenAll` / concurrent delegation strictly for independent prongs of execution.

> [!IMPORTANT]
> Once an architecture is carefully chosen based on the paradigms below, you **MUST** read [`PROMPTING.md`](./PROMPTING.md) for strict guidelines on crafting system instructions and formatting prompt engineering patterns for local models.

## 1. The Flat Agent (Simple Tasks)
**Guidance: Propose this for straightforward tasks that require minimal context.**

```text
+-----------------------+
|         Agent         |
|-----------------------|
| - Tool 1              |
| - Tool 2              |
+-----------------------+
```

A single "flat" agent loop is fast and viable when dealing with known boundaries—like calculating math formulas, formatting structured text, or basic conversational retrieval.

```csharp
var app = new AgentBuilder(
    name: "math_expert",
    description: "Strict math and formatting helper",
    instructions: "You are a strict data formatter. You never browse the internet.",
    tools:
    [
        ToolRegistry.FormatDate,
        ToolRegistry.ConvertCurrency,
        ToolRegistry.ThinkTool
    ]);

var orchestrator = new Orchestrator(app, new ConsoleCallbacks(autoApprove: true), autoApprove: true);
var response = await orchestrator.RunAsync("Please convert 600 USD to GBP.");
Console.WriteLine(response);
```

## 2. Tool-Delegation Sub-Agents (Complex Extraction)
**Guidance: Propose this when a task involves consuming large context, reading heavy files, or performing highly specialized workflows.**

```text
+-----------------------------------+
|         Orchestrator Agent        |
|-----------------------------------|
| - Tool 1 (e.g., general tool)     |
| - Tool 2 (delegate_to_subagent)   |
+-----------------+-----------------+
                  | calls
                  v
       +--------------------+
       |    Sub-Agent 1     |
       |--------------------|
       | - Specific Tool A  |
       | - Specific Tool B  |
       | - call_subagent_2  |
       +--------+-----------+
                | calls
                v
       +--------------------+
       |    Sub-Agent 2     |
       |--------------------|
       | - Specialized Tool |
       +--------------------+
```

Typically, sub-agents are scoped to a specific task and only contain tools for that task. However, designing a general-purpose sub-agent with many tools is also possible if the orchestrator strictly prompts it for the task. The choice depends on the use-case:

- **Scoped Sub-Agents:**
  - **Pros:** Low token usage, high reliability on small local LLMs, avoids tool confusion.
  - **Cons:** Rigid; requires declaring many distinct agents.
- **General-Purpose Sub-Agents:**
  - **Pros:** Highly flexible and reusable across different dynamic tasks.
  - **Cons:** Bloats context window, high risk of tool hallucination on smaller/local hardware models.

**Paradigm: Context Weight Management**
Managing context windows is critical for local LLMs. You must actively prevent "context rot" by employing the following techniques:

1.  **Sub-Agent Offloading:** Pass data-intensive operations (massive web searches, grepping full files) to a Sub-Agent. The child agent absorbs the massive context payload and simply returns a compressed semantic summary to the Orchestrator.
2.  **Strict Chunking (Read Limits):** Enforce rigid read limits in your extraction tools. Never dump raw web pages or massive files into the agent; always restrict readings to a maximum number of lines (e.g., 500-line chunks) or strict token limits.
3.  **Tool Quotas (Max Calls):** Strictly cap the number of times an agent can invoke specific tools using `the shared quota helper` (e.g., max 3 scraper retries). This prevents models from entering infinite extraction loops that exponentially bloat context history.

**Reference Implementation:** Do not write delegation loop handlers from scratch. Simply define your sub-agents in `src/Program.cs` via `SubAgentConfig` and the Engine handles the concurrency logic explicitly documented in the framework at `examples/basic-tui-agent/src/Engine/Orchestrator.cs`.

### Nested Sub-Agent Delegation (Multi-Tier)
The orchestration engine natively supports multi-level nested delegation (e.g. Orchestrator -> Search Sub-Agent -> Page Analyzer Sub-Agent) out-of-the-box.
To configure nested sub-agents:
1. **Define leaf agents first:** Define each sub-agent as a `SubAgentConfig` in `src/Program.cs`, starting from the deepest (leaf) agents and working up. Leaf agents have no child sub-agent list.
2. **Declare each agent's children:** Pass child configs into the parent `SubAgentConfig` to specify which children that agent can delegate to (e.g., `new SubAgentConfig("Searcher", ..., [analyzer])`).
3. **Register top-level children with the builder:** Pass only the Orchestrator's direct children in the `AgentBuilder` constructor (e.g., `[searcher]`). Do NOT put all agents in a flat list.
4. **No Orchestrator Edits:** The engine automatically injects `delegate_tasks` only into agents that have children. Leaf agents (empty `sub_agents`) do NOT get `delegate_tasks`. You **MUST NOT** modify `src/Engine/Orchestrator.cs`.
5. **Invoke via `delegate_tasks`:** The parent sub-agent (e.g., Searcher) can call `delegate_tasks` specifying the child sub-agent's name as the `agent_id` parameter (e.g. `agent_id="Analyzer"`). It can only see its own declared children.

#### Program.cs Pattern for Multi-Tier Sub-Agents

**CRITICAL: Each sub-agent gets its own unique prompt constant, its own selective tool list, AND declares its own child sub-agents.**

- Each `SubAgentConfig` MUST reference a **separate, dedicated prompt constant** from `Prompts.cs` (e.g., `SEARCH_SUBAGENT_INSTRUCTIONS`, `ANALYZER_SUBAGENT_INSTRUCTIONS`). Do NOT reuse the same prompt for different sub-agent types.
- Each `SubAgentConfig` MUST have a **selective tool list** — import individual tools and pass only the ones that sub-agent needs. Do NOT use `WORKSPACE_TOOLS` (which includes everything) for specialized sub-agents.
- Each `SubAgentConfig` declares its own children through its child config list. The engine only injects `delegate_tasks` into agents that have children. Leaf agents cannot delegate — this is enforced structurally, not by prompts.
- **Tool separation enforces the delegation hierarchy.** If a parent agent has the tools its child is supposed to use, it will never delegate. Withhold tools to force delegation.

```csharp
// src/Program.cs - correct multi-tier pattern

// 1. Leaf agent: file reading only, NO web, NO delegation.
var analyzer = new SubAgentConfig(
    "Analyzer",
    Prompts.AnalyzerSubAgentInstructions,
    [
        ToolRegistry.ReadWorkspaceFile,
        ToolRegistry.GrepWorkspaceFile,
        ToolRegistry.ThinkTool
    ]);

// 2. Middle agent: web only, NO file reading. Can only delegate to Analyzer.
var searcher = new SubAgentConfig(
    "Searcher",
    Prompts.SearchSubAgentInstructions,
    [
        ToolRegistry.WebSearch,
        ToolRegistry.FetchUrlToWorkspace,
        ToolRegistry.ThinkTool
    ],
    [analyzer]);

// 3. Orchestrator: task management only, NO web, NO file reading.
var app = new AgentBuilder(
    Config.AppTitle,
    Config.AppDescription,
    Prompts.OrchestratorInstructions,
    [
        ToolRegistry.WriteWorkspaceFile,
        ToolRegistry.ListWorkspaceFiles,
        ToolRegistry.WriteTodos,
        ToolRegistry.ReadTodos,
        ToolRegistry.ThinkTool
    ],
    [searcher]);
```

> [!CAUTION]
> **ANTI-PATTERNS:**
> - Do NOT give `WORKSPACE_TOOLS` to every sub-agent. That defeats the entire delegation architecture.
> - Do NOT reuse the same prompt constant (e.g., `SUBAGENT_INSTRUCTIONS`) for both Searcher and Analyzer. Each agent type needs its own dedicated instructions explaining its specific role, tools, and delegation targets.
> - Do NOT try to be clever by combining or conditionally formatting a single shared prompt for multiple agent roles. Each sub-agent type gets its own `NAME_INSTRUCTIONS` constant in `Prompts.cs`.
> - Do NOT put all sub-agents in the top-level `AgentBuilder` child list, such as `[searcher, analyzer]`. The child list on each `SubAgentConfig` defines which children THAT agent can see. The Orchestrator should only see `[searcher]`, and the Searcher should only see `[analyzer]`.

#### Prompts.cs Pattern for Multi-Tier Sub-Agents

Each sub-agent type MUST have its own dedicated prompt constant. Name them clearly: `SEARCH_SUBAGENT_INSTRUCTIONS`, `ANALYZER_SUBAGENT_INSTRUCTIONS`, etc.

Keep backward compatibility aliases at the bottom of `Prompts.cs` to prevent `startup import/configuration error` crashes in the engine:

```csharp
// src/Prompts.cs - after all prompt constants
public const string SearchSubAgentInstructions = "...";
public const string AnalyzerSubAgentInstructions = "...";

// Backward-compatible default for existing scaffold code.
public const string SubAgentInstructions = SearchSubAgentInstructions;
```


## 3. Strict Workflow DAGs (Deterministic Pipelines)

Sometimes conversational orchestration introduces too much unpredictability. If an operation has strong, sequential sub-steps (e.g., "Process Step A, then pass to Step B"), use Agent Framework's `.add_edge()` pipeline. 

**Reference Implementation:** View `https://github.com/microsoft/agent-framework/tree/main/dotnet/samples/03-workflows/control-flow/` for complete internal DAG execution paradigms.

*(Note: Sub-agents do **not** have to match their parent's pattern. An orchestrator can call a tool that triggers an entire deterministic DAG Workflow behind the scenes!)*

## 4. Handling Context Dynamically
- **Static Reading (Forbidden):** Returning 60,000 tokens of raw text to the agent.
- **Dynamic Reading (Mandatory):** Use targeted extraction tools (`grep_page`, `read_line_chunk`) if the sub-agent needs to search large files.
- **Markdown Conversion (Mandatory):** Whenever processing raw files (webpages, PDFs, raw HTML), use `markitdown` or `liteparse` to convert them to markdown before returning them to the LLM.

## 5. Reasoning Control
1. **Native Thinking (`<think>`)**: Expose `/toggle_thinking` to flip `chat_template_kwargs={"enable_thinking": True}` on the fly. Extract via `delta.model_extra["reasoning_content"]`. (See `examples/basic-tui-agent/src/Engine/Tui.cs`).
2. **`think_tool` Strategy**: Include a small `think_tool` `ToolDefinition` that records a concise reflection and returns `"Recorded"` to force the model to plan before executing.

## 6. Conversational Memory
Multi-turn memory is handled by `AgentSession`.

```csharp
var stateless = new Orchestrator(builder, callbacks, autoApprove: true);
var response = await stateless.RunAsync(query);

var resumed = new Orchestrator(builder, callbacks, autoApprove: true, resumeSessionId: "session_20260707_120000");
var resumedResponse = await resumed.RunAsync(query);
```

Toggle via `config.yaml` `settings.enable_conversational_memory`. Reset via `/new` command (clears session + UI). When disabled, the orchestrator starts each turn without loading prior session messages.

**Reference implementation:** `examples/basic-tui-agent/src/Engine/Orchestrator.cs` and `examples/basic-tui-agent/src/Engine/SessionStore.cs`.

## 7. Workspace and File Isolation
- **In-Memory (`mem://`)**: Use dictionaries or ephemeral stores for parsing and data-formatting. 
- **Confined Folder (`osfs://`)**: Sandbox file write/read logic tightly inside `./runs/latest/` to protect the host machine.

## 8. Tool Quota Enforcement
**Rule: You MUST use the the shared quota helper decorator on every tool to stop infinite local extraction loops.**
Small models often enter infinite loops if a scraper fails. Applying `the shared quota helper` natively tracks invocation limits (see `examples/basic-tui-agent/src/Tools/ToolQuota.cs`).

