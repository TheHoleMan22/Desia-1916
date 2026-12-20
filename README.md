# Desia 1916

Open this folder as a project in Zed, OpenCode or Antigravity. GitHub Desktop shows changes to the same local repository. Start with [TASKS.md](TASKS.md). The nine C# files are the working copy. The original GIS folder and installed game stay separate.

## Start a session

1. Choose one task and one editor. Ask the agent to read [AGENTS.md](AGENTS.md) and the task first.
2. Use Zed Agent or OpenCode with local Ollama `qwen3:8b`. Check the model label before sending. For implementation, open this same folder as a local Antigravity project. Reserve ChatGPT for management and Codex for explicit exceptions. Keep the old GIS conversation for reference.
3. Review the change in GitHub Desktop. In Zed, open the command palette with Ctrl+Shift+P, run `task: spawn`, and search for Desia. Compile first, then run the isolated build. Commit selected changes after checking the results.
4. Update the task and hand off what changed, what passed and what still needs a game test. This project has no automatic publish or deployment step.

## Local and optional online assistants

- Ollama serves local models. Run the Zed download task for Qwen 3 8B once (approximately 5.2 GB). Keep Ollama running and confirm that the list task shows qwen3:8b. The first local answer may load slowly.
- OpenCode uses the model in opencode.jsonc by default. Open this folder in the desktop app or run OpenCode.cmd from this folder. Use desia-review for local read-only review. If the local model is unavailable, check the model list before sending anything.
- desia-free explicitly selects the OpenRouter free router for optional online reviews. Connect OpenRouter in OpenCode using /connect and its private sign-in field. Use a fresh thread with a short approved excerpt. Anything sent to that provider goes online. The project does not store keys, provide credits, or enforce an account spending cap. Avoid paid models.
- Zed and GitHub Desktop can work without a paid plan. Opening the same folder shares files. Conversations and provider quotas stay separate.

## Test without deploying

`Test-Desia.ps1` compares this source with the original GIS source and compiles to a new temporary directory. With `-Build1916`, it copies ten inputs there, runs the new generator, checks the baseline counts, and compares the resulting mod against GIS. An intentional feature change can produce an expected difference. Check the report before accepting it. Each full run keeps its output under the temporary path printed by the test. A normal Windows user can remove a finished run's own DesiaTest folder when no longer needed.

The default GIS input folder is the user's OneDrive Documents/GIS. The default HOI4 installation is the Steam location on C. Both are configurable script parameters. Building needs both installations. Git tracks the generator and coordination files only.

[Project brief](docs/Desia-1916-Handoff.md) · [Economy proposal](docs/Desia-1916-Economy.md)
