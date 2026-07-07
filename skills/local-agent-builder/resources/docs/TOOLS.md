# Essential AI Tools Implementation Guide
**Rule: The `basic-tui-agent` scaffold provides ready-to-use implementations for all standard agentic tasks. You MUST import them from the scaffold instead of re-writing them from scratch.**

> [!IMPORTANT]
> **STRICT TOOL REUSE DIRECTIVE:**
> 1. **Assume Existing Tools are Complete:** If a tool already exists in the scaffold (e.g., filesystem tools in `src/Tools/Workspace.cs`, web tools in `src/Tools/WebTools.cs`, or document parsing utilities in `src/Utils/Parsers.cs`), assume it works out-of-the-box and does not require any edits (or at most, minor configuration tweaks). Review the tool's implementation and associated docs first, and prioritize using it without modifications.
> 2. **Do Not Rewrite Existing Tools:** If you are rewriting an entire tool that already exists, you are likely getting it wrong. Never rewrite tools from scratch.
> 3. **Minimize Modifications & Check Guidance:** If a modification is absolutely required, check the existing docs, guides, and source code comments for hints or instructions on how to extend it. Do not invent new structures or custom code; follow the existing design patterns. Keep changes to the absolute minimum.

## 1. Web Search & Raw URL Fetching
**Rule: Network requests must be isolated into async threads to prevent TUI blocking.**

Instead of writing scraping suites from scratch:
- **`web_search` (DuckDuckGo)**: Use the robust `the scaffold search implementation` thread-isolated tool provided in `examples/basic-tui-agent/src/Tools/WebTools.cs`.
- **`tavily_deep_search` (Summarizations)**: Implemented via `HttpClient` in `src/Tools/WebTools.cs`.
- **`fetch_url_content`**: Uses `lightweight HTML extraction` to safely strip JS/CSS and returns clean text. Also found in `src/Tools/WebTools.cs`.

*CRITICAL constraint:* Do not return massive HTML payloads (raw `<html>`, `<nav>`, `<style>`) back to the context window. 

## 2. Sandboxed Local Workspace
**Rule: Empower agents to read/write files securely via the built-in Sandbox wrapper.**

You do not need to implement filesystem tools manually. The scaffold includes fully functional file interaction tools that inherently respect quotas (Line chunks, Regex limits):
- `write_workspace_file`
- `list_workspace_files`
- `read_workspace_file` (Auto-enforces robust line-count chunking)
- `grep_workspace_file` (Regex powered context-search)

**Usage:** Import these directly from `examples/basic-tui-agent/src/Tools/Workspace.cs`.

*Session Isolation Pattern:* If an agent requires isolated subfolders for each workflow or session, the filesystem tools support session-scoped workspace routing through the shared workspace state. Do not create new generic workspace tools; use the existing workspace/session isolation config to securely auto-route all file operations into a timestamped subfolder.

*Note:* A special combination tool, `fetch_url_to_workspace`, scrapes websites directly to the filesystem to preserve the LLM's context window. Find this in `src/Tools/WebTools.cs`.

## 3. Non-Text Document Processing
**Rule: Always use `markitdown` or `liteparse` to handle complex PDFs, Images, and rich formats (`.docx`).**

> [!CAUTION]
> **PARSERS ARE UTILITIES, NOT AGENT TOOLS:**
> The parsing helper functions inside `src/Utils/Parsers.cs` (e.g., `convert_to_markdown` or `extract_advanced_pdf`) are **not** agent tools. They must never be decorated with agent tool or passed to the `AgentBuilder` in `src/Program.cs`. Instead, all conversion must happen programmatically under the hood. For example, `fetch_url_to_workspace` already imports and calls `convert_to_markdown` automatically inside its C#/.NET logic. Keep them as internal implementation details.

Do not manually parse binary files with PyPDF2 or Tesseract. Use the centralized parsing implementations found inside `examples/basic-tui-agent/src/Utils/Parsers.cs`:
- **For Standard Documents:** The scaffold incorporates Microsoft's `markitdown` for structural conversion of files.
- **For Heavy OCR / Scanned Layouts:** The scaffold leverages `@llamaindex/liteparse` via a local NPX subprocess hook. Always deploy this path when visual parsing is strictly demanded.

## 4. Bash Execution & Sandboxing
**Rule: Avoid assigning shell capabilities unless specifically requested.**

The `basic-tui-agent` exports a highly restricted `run_shell_command` wrapper natively within its tool suite. This tool implements strict Humam-In-The-Loop approval hooks and natively wraps execution commands securely in Anthropic's Sandbox Runtime (`srt`).

For detailed implementation caveats and OS-level limitations, refer strictly to the **[`SHELL.md`](./SHELL.md)** instructions.

## 5. Vector Search & RAG
**Rule: Document embedding is a programmatic utility, NOT an agent tool.**

The scaffold includes a complete local vector search pipeline for building Retrieval-Augmented Generation (RAG) agents:
- **`VectorStore`** (`src/Utils/VectorStore.cs`): Handles document parsing (liteparse preferred, markitdown fallback), chunking (via `semchunk`), embedding (via `/v1/embeddings`), and sqlite-vec storage. Called once at startup in `Program.cs` — NOT exposed to the agent.
- **Agent Tools** (`src/Tools/RagTools.cs`): `semantic_search`, `keyword_search`, `list_library_files`, `read_library_file`. Import and assign these to agents in `Program.cs`.

**Usage:** Import RAG tools from `examples/basic-tui-agent/src/Tools/RagTools.cs`. Wire the `VectorStore` instance via `init_rag_tools(vectorstore)` at startup before passing tools to the `AgentBuilder`.

For full setup instructions, see **[`RAG.md`](./RAG.md)**.

> [!CAUTION]
> **VECTORSTORE IS A UTILITY, NOT A TOOL:**
> Like `Parsers.cs`, the `VectorStore` class and its methods must never be decorated with agent tool or passed to the `AgentBuilder` in `src/Program.cs`. Only the wrapper tools in `src/Tools/RagTools.cs` are agent-facing. All ingestion (parsing, chunking, embedding) happens programmatically at startup.

> [!IMPORTANT]
> **RAG PRUNING:** If the agent you are building does not need document corpus search or RAG capabilities, you MUST remove `sqlite-vec` and `semchunk` from `BasicTuiAgent.csproj`, delete `src/Tools/RagTools.cs` and `src/Utils/VectorStore.cs`, remove RAG imports from `Tools/ToolRegistry.cs`, and clean up the RAG config entries from `config_template.yaml`.
