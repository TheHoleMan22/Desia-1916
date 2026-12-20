# Desia 1916 | Team board

## Start here

**Interrupted?** Stop the previous writer and any queued retries. In this same project, open OpenCode, choose **Build** and **Ollama qwen3:8b**, and paste the line below. See [the live record](HANDOFF.md) for recovery steps.

> Read AGENTS.md and HANDOFF.md. Resume the active task from the first unverified step. Preserve all existing changes. If idle, report the next ready task.

The director assigns one task at a time. Nothing here launches an agent. Use local Qwen for short reviews, Antigravity for implementation and a player for in-game observations. Leave ChatGPT and Codex out of routine execution.

**Backup coordinator prompt**

> Read AGENTS.md, HANDOFF.md and TASKS.md. If a task is active, report its next step first. Otherwise pick the first unblocked task within your assignment. If the game is unavailable, start with P01, E04 or Q01. Name the task, owner, files and pass condition. Use only the relevant section of the linked notes. Keep proposals separate from observed results. Report what passed, what is unknown and what can start next. Leave decisions on canon and spending to the director.

## First playtest

**E01 · Verify overseas rubber trade**

Owner pending · Fresh 1916 game · No code changes

Start as AGL. Run a truck line, try importing rubber from DSW, then DSC, and compare contracted and delivered units after a week and a reload. Record the trade law, convoy use, route and production penalty. If deliveries fail, distinguish a missing port from an export restriction. See [economy experiment 1](docs/Desia-1916-Economy.md).

## Work queue

Source names refer to tools/hoi4_gen. Every implementation must preserve the [baseline](#verified-on-20-december-2026) unless an assigned change explains a difference. Use the isolated build from README.md. The [economy notes](docs/Desia-1916-Economy.md) contain the starting tables and the [handoff](docs/Desia-1916-Handoff.md) covers historical constraints.

| ID and suggested owner | Start after | Assignment and evidence required |
|---|---|---|
| P01 · Qwen | Ready | Review the February merger in Patria1916Builder.cs. List the proposal, reply and effects on both player tags. Flag any effect that assumes acceptance before the reply. |
| E04 · Qwen | Ready | Compare the six production rows in economy experiment 2 with the factory totals. Report any mismatch and which raw inputs each country lacks before imports. |
| Q01 · Qwen | Ready | Compare the handoff's opening state and population totals with the six country rows. Report discrepancies and distinguish Patrian from world counts. |
| T00 · Qwen | Ready | List the opening rifle, support, artillery, train and truck identifiers in Patria1916Builder.cs. Flag missing entries and proposed date changes. Preserve existing IDs. |
| E02 · Antigravity | E01 proves a delivery failure | Inspect Patria1916Infra.cs and Patria1916Builder.cs. Change one confirmed cause on a test branch. Repeat the AGL trade and reload check. Skip if trade works. |
| E03 · Antigravity | E04 and working trade | Test the proposed opening queues in Patria1916Builder.cs. Account for 152 military factories across six tags. Preserve national factory totals and record any equipment unavailable in 1916. |
| E05 · Player | E03 test build | Compare days 1, 7 and 30 against the original queues. Record output, shortages and reinforcement backlog. Recommend only changes backed by the comparison. |
| P02 · Player | P01 | Test acceptance and refusal as SVW and WRW in separate saves. Record both player outcomes, state ownership and whether WUK remains separate. |
| P03 · Antigravity | P02 confirms a problem | Correct only the reproduced merger issue in Patria1916Builder.cs. Replay both outcomes and check that no second merger fires after reload. Skip if both work. |
| T01 · Antigravity | T00 and E03 | Prototype one rifle upgrade using economy experiment 3. Show a production switch, reinforcement of one division and remaining old stock. Test AI use separately. |
| P04 · Backup coordinator | Ready | Use the handoff to map Blue Spring ownership for AVT, SVW and HLT. List eligible territory and exclusions. Draft outcomes with and without a Wulkowan offensive. Mark uncertain lore for the director. |

## Session log

Append one short entry per assigned task. Use the handoff format below. Keep this board current so the next session can proceed without chat history.

## Verified on 20 December 2026

- Local main branch began at 09a3856 with nine source files. GitHub Desktop registered this repository locally.
- An isolated build produced 326 states and 10,732 provinces. All 601 files inside the generated mod matched the GIS export byte for byte.
- The compiler reported two pre-existing unused-field warnings. No new game session was run.

## Handoff format

Task / owner / branch / changed files / evidence / unresolved questions / next action.
