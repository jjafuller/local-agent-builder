# LLM-Friendly Coding Guidelines

When extending or maintaining applications built using this scaffold, you must adhere strictly to these rules. This codebase is designed to be written, read, and maintained natively by Local LLMs operating context windows. Large, bloated files, deep hierarchies, and excessive comments degrade token efficiency and cause "context rot".

## 1. Directory Structure: Flat over Nested
Do not create complex topological trees. Avoid nesting submodules deeply.
- **BAD**: `src/Tools/Web/Scrapers/HtmlFetcher.cs`
- **GOOD**: `src/Tools/WebTools.cs`

Grouping functions into broad, logical domain containers (`Workspace.cs`, `TodoTools.cs`, `MetaTools.cs`, `WebTools.cs`) placed inside a flat folder limits the navigation overhead required to find a tool.

## 2. Minimal Comments (Code Speaks Form)
Do not clutter the codebase with meaningless inline commentary. Every comment burns tokens during context ingestion.
- **BAD**: `# Now we loop over every line in lines`
- **GOOD**: *No comment.*

You **are required** to document tool functions via structured C#/.NET `docstrings`. This is because the Agent framework reads the function docstrings and explicitly pipes them to the LLM orchestrator. 
If a hack or workaround is necessary, use a comment ONLY to explain *why* it was done, never *what* it is doing.

## 3. Strict Type Hinting
Every single function boundary must include robust C#/.NET type hints.
- Type hints allow an LLM reading an `ToolRegistry.cs` file to instantly understand how an imported module API behaves without needing to read the entire underlying logic block.

## 4. Single-Namespace Forwarding 
When building a package (like `src/Tools/`), you must ensure that all tools from all different modules are cleanly aggregated inside the `ToolRegistry.cs`. 
- Consumers (like `src/Program.cs` or `src/Engine/Orchestrator.cs`) should not reach around the registry or duplicate tool schemas.
- They should select tools through `ToolRegistry` / `ToolDefinition` values so names, schemas, descriptions, and handlers stay aligned.

## 5. File Scoping & Single Responsibility
Keep highly related tools inside identical files to preserve conceptual context. However, do not let files exceed a reasonable complexity boundary. If you are adding a completely unrelated domain—such as tools to execute PostgreSQL queries—do not lazily bolt them inside `Workspace.cs` just to save a file creation step. Make a new `src/Tools/SqlTools.cs` file, and append it to `src/Tools/ToolRegistry.cs`.

## 6. Variable and Import Preservation (Strict Backward Compatibility)
The core engine (`src/Engine/`) imports specific variables and constants from customization files (such as `ORCHESTRATOR_INSTRUCTIONS`, `SUBAGENT_INSTRUCTIONS`, and `SUBAGENT_DELEGATION_INSTRUCTIONS` from `src/Prompts.cs`).
- **NEVER rename or delete these variables in `src/Prompts.cs`:** If you customize or rename these instructions to fit a specific domain (such as renaming `SUBAGENT_INSTRUCTIONS` to `SEARCH_SUBAGENT_INSTRUCTIONS`), you MUST keep the original variable name as an alias pointing to your new name (e.g., `SUBAGENT_INSTRUCTIONS = SEARCH_SUBAGENT_INSTRUCTIONS`).
- **Check imports before altering exports:** Before modifying any exported variables or function names in `src/Prompts.cs`, `src/Config.cs`, or `src/Tools/ToolRegistry.cs`, grep the entire codebase to see where they are imported or used. Ensure you do not break any imports in the core engine.
