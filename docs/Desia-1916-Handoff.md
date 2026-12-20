# Desia 1916 | Read this before taking over

**Status at 20 December 2026 · 01:28 Eastern export · HOI4 1.20.2.1 · January 1, 1916**

## Resume here

The interrupted session produced a complete resource export. The new seven-resource distribution has been checked against the infrastructure checkpoint on disk. The January 1917 save belongs to the earlier build. Run a new game to test this resource pass. Rebuilding solely to recover the missing console report is unnecessary.

**Next task** — Establish whether Anglun can import rubber in a fresh game. All 129 raw units are outside Patria. The three temporary exporters have no naval bases and no land border with Patria in this snapshot. Check the trade screen, convoy route, actual rubber received and one working truck line. Test a provisional connected export port on a copy if shipping fails. Keep the 1916 geography and national factory totals fixed. Then compare the starting production lines against the proposal in Desia-1916-Economy.md.

## Project map

The project owner directs canon, playtests and priorities. Desia is an original world. The first release target is a playable Patrian campaign. Develop the six Patrian starters before broadening Euramara or the two western continents. Keep story events concise, make deeper lore optional and reserve major audiovisual events for exceptional turning points.

The **GIS** folder is the source workspace. It sits beside the ChatGPT folder under Documents on this computer. The source folder had no Git metadata at review time. Confirm which copy you are working in.

| Relative to GIS | Purpose |
|---|---|
| tools/hoi4_gen/Program.cs | Entry point. First arguments are workspace and HOI4 installation, followed by --profile and 1916. Omitting the profile defaults to 1980. The generator deletes and recreates the selected output folder. |
| tools/hoi4_gen/Patria1916Builder.cs | Country and state history, population, scenarios, army and production setup, political prototypes |
| tools/hoi4_gen/Patria1916Infra.cs | Historical transport facilities, energy weights, industry distribution and supply |
| tools/hoi4_gen/Patria1916Resources.cs | Raw resource allocation, national pools and modeled coal demand |
| tools/hoi4_gen/GeoData.cs and MapBuilder.cs | Shared geography and import behavior. Changes may affect other profiles. |
| data/patria | Dated GIS inputs. January 1916 is month 1416. Check facility opening, closure and specific naval or shipyard activation separately. |
| hoi4_mod/desia_1916 | Regenerated output. Permanent changes belong in the source or an authored layer. |
| hoi4_mod/checkpoints/desia_1916_infra_stable | Known pre-resource output. This checkpoint does not contain the generator source. |
| hoi4_mod/desia_geo | Separate 1936 profile. Preserve it. |

## Expected values

| Tag | Country | States | Residents | Civilian / military / dockyards |
|---|---|---:|---:|---:|
| HLT | Holtania | 85 | 365,333,200 | 105 / 55 / 20 |
| AGL | Anglun | 43 | 186,458,000 | 62 / 34 / 15 |
| AVT | Avtruska | 33 | 153,339,000 | 44 / 40 / 8 |
| SVW | Socialist People's Republic of Wulkow | 10 | 34,430,000 | 12 / 11 / 3 |
| WRW | Workers' Republic of Wulkow | 4 | 15,185,000 | 6 / 6 / 0 |
| WUK | Kingdom of Wulkow | 4 | 18,394,000 | 6 / 6 / 0 |

Patria totals 179 states, 3,967 land provinces, 773,139,200 modeled residents and 433 factories including dockyards. Holtania's Grand Duchy of Nobrosia is 9,793,200. Earlier population sheets and numeric IDs can be stale. World totals are 326 states, 10,732 provinces excluding ID zero, 1,072 rail chains, 507 supply nodes, 44 naval bases, 15 airfield states and 154 divisions. DNW, DSW and DSC are temporary tags. Installed gameplay expansions include No Step Back, La Résistance, By Blood Alone, Arms Against Tyranny and Götterdämmerung.

## How to switch assistants

1. Read the latest user instruction, this note and the actual source for the current task. Confirm whether the work is design, review or implementation. Check the build timestamp against this snapshot.
2. Give only one assistant write access to a particular working copy at a time. Other assistants can design features, analyze a copy or review changes. Before implementation, preserve a source snapshot or use a separate worktree. Back up both newly authored data and generator changes. Never let two builds target the same output.
3. Keep improvements scoped to the current task. Use a separate workspace for experimental builds. Check ownership, counts, population, per-state changes, balance, logs and the first affected in-game behavior. Keep simulation evidence separate from file validation.
4. End each session by recording the date, changed source files, build tested, what passed, unresolved risks, next action and who owns edits. Share that short update with the next assistant. Do not assume other tools know the conversation.
5. Give a model with no project access only the minimum relevant excerpt and request a proposal or review. Keep credentials, personal chat history and unrelated files out of the handoff.

## Historical design constraints

The [Wulkow merger](https://desia.miraheze.org/wiki/Workers%27_Republic_of_Wulkow) of 19 February 1916 joins SVW and WRW only. Test acceptance, refusal and player survival. The proposal flag currently precedes the reply. Check the royal pressure decision and historical timing. The socialists' combined starting population is 49,615,000. The monarchy remains separate.

In [the Great War](https://desia.miraheze.org/wiki/First_Great_Patrian_War), keep Blue Spring, recognition, talks at Lindau, Holtanian entry, Anglun's intervention, Wulkowan readiness and separate peace distinct. The Rusicade districts under SVW and the Grand Duchy in HLT must stay distinct from the Avtruskan territories affected by the uprising. Test a campaign without a Wulkowan offensive. Treaty, recognition and military cooperation require their own causes.

Later systems include the [Holtanian Senate](https://desia.miraheze.org/wiki/History_of_Holtania%2FAntonius_V), state consent, militia call-ups with workforce costs, succession and a conditional civil war. Focuses establish policy, decisions execute it, events convey reactions and dedicated screens track persistent institutions. Political branches should respond to the current world.
