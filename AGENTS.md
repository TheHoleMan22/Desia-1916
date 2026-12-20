# Desia 1916 team instructions

Read HANDOFF.md first, then the relevant entry in TASKS.md and the latest director request. ChatGPT coordinates the work and the director decides canon, priorities and release scope. A listed task is a proposal until assigned.

## Surviving an interruption

- Before your first task edit, fill in the live record in HANDOFF.md. Save the assignment, scope, starting Git state and pass condition immediately. Read-only reviewers report to the writer and leave the record alone.
- Save files and update the record after each meaningful step and before a long operation. Record the next unverified step, ongoing jobs and evidence. Do not wait until the end of the chat.
- On takeover, follow the recovery steps in HANDOFF.md. Confirm the old writer has stopped. Preserve unfinished edits and verify what actually ran before continuing. If idle, report the next ready assignment.
- On completion, report the result, log it in TASKS.md if assigned and return the live record to idle. Never put credentials or private chat logs in these files.

## Who does what

- ChatGPT handles planning, design, written task briefs and review of short reports. Keep coding, builds and routine tests off the director's ChatGPT allowance unless the director explicitly assigns an exception. Leave the external Codex agent in reserve.
- Use local Ollama qwen3:8b in OpenCode or Zed Agent for routine reviews and small tasks. Antigravity handles implementation within the existing allowance. No automatic cloud fallback, paid API calls or credit purchases.
- When ChatGPT is unavailable, the director can give a backup coordinator the handoff in TASKS.md. Choose work with satisfied dependencies. Keep going on independent tasks when a decision is pending. Do not send project data to a new provider without permission.

## Working rules

- Work inside this repository. The nine files in tools/hoi4_gen started as a byte-identical snapshot of the GIS source. Check Git status and preserve other people's work.
- Use one writer per checkout. Use separate Git worktrees for concurrent implementation. A second agent can review a diff without editing it.
- Use Test-Desia.ps1 for compilation or Test-Desia.ps1 -Build1916 for an isolated build. Program.cs deletes and replaces its selected output, and defaults to 1980. Never point test builds at the live GIS directory. Keep the 1936 profile reproducible.
- Edit the generator or authored inputs. Keep game assets, generated output, credentials, logs, GIS data and saves out of commits. No push, upload, release, deployment or paid provider changes without the director requesting it.
- Use docs/Desia-1916-Handoff.md for background. Check current source before relying on old numbers. Economy allocations are proposals. Separate disk checks from observations in a fresh game.
- At handoff report branch, changed files, tests, remaining risks and the next action. Record the result in TASKS.md if assigned to edit it. Do not assume other agents can see this conversation.
