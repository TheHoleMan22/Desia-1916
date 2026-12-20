# Desia 1916 | Current task

## Live record

Replace the values below for each assignment. Keep this section short enough to read in one glance.

| Field | Current value |
|---|---|
| Status and writer | Idle. No active assignment in this checkout. |
| Goal and task ID | Unassigned. See [TASKS.md](TASKS.md). |
| Branch, starting commit and prior edits | Record at assignment with `git status --short --branch` and `git rev-parse --short HEAD`. |
| Allowed files and pass condition | No edits assigned. |
| Saved changes and completed steps | None for an active task. |
| Last verified result and evidence | See the baseline in TASKS.md. |
| Running jobs, output paths and pending decisions | None recorded. |
| Next unverified step | E01 needs a player. P01 is a ready, independent review of Wulkow's merger. Await assignment. |

## Switch writers

1. Stop the old writer and its retries. Check whether a build or other job it launched is still running. Keep the same Desia-1916 folder and branch. Work saved only in the original GIS folder or an old conversation is outside this checkout.
2. In OpenCode choose Build with Ollama `qwen3:8b`. Zed Agent with the same model is an alternative if the OpenCode app fails. Both depend on Ollama. The director can paste this in either one.

   > Read AGENTS.md and HANDOFF.md. Resume the active task from the first unverified step. Preserve all existing changes. If idle, report the next ready task.

3. Incoming writer, verify the branch and inspect `git status --short --branch`, `git diff`, `git diff --cached`, relevant untracked files and recent commits since the recorded start. Check existing outputs and logs. If the record is stale, reconstruct progress from saved evidence. Do not reset, clean, overwrite unrelated work or assume a test passed.
4. Once the previous writer has stopped and the assignment is clear, record the new owner. Continue the smallest unfinished step within scope. If the task exceeds local capabilities, save the exact blocker and propose an independent review. Never switch providers or spend credits automatically.
5. Save edits and update the live record after each step. Before a long operation, record the command, expected result and where to look for output. Afterward mark it passed, failed or unverified. Keep only paths and brief findings here.

## When the coordinator is unavailable

Use the backup coordinator prompt in [TASKS.md](TASKS.md). The director retains decisions on canon, spending and release. OpenRouter Free is optional for approved excerpts only. The review agents cannot take over edits.
