# Desia 1916 | Resource audit and opening production plan

**20 December 2026 · 01:28 Eastern export · 1 January 1916 scenario**

**Recommendation.** Keep national industry at 433 for this test. Verify a working rubber route before rebalancing resources. Then fill the opening production queues and measure 30 days of actual output. The trade test and line allocations below are proposed work. The snapshot tables are measured from game files or calculated from their rules.

## What finished

The resource pass was written to the active export. I compared it against desia_1916_infra_stable. All 275 files outside state histories matched byte for byte. The same 326 state files were present. After removing resource blocks and whitespace, only two state histories differed.

- SVW state 168, West Wulkow, gained a military factory, moving from two to three.
- SVW state 171, Görnitz, dropped from four military factories to three. Its category changed from megalopolis to metropolis. This reduces base slots from 12 to 10. Its 10 occupied slots now fit exactly.

All state categories accommodate their starting factory counts. SVW's total is unchanged. The placement is sensitive to the old steel calculation because industry runs before the new resource pass. Decide whether factory locations should follow planned steel production or stay fixed. Preserve both versions until that decision.

The playtest save and game log predate this export. A fresh campaign is still needed to verify its economic effects.

## Raw state supply and estimated energy cost

These are raw units summed from state histories before trade, extraction, infrastructure, occupation, rounding and other in-game adjustments. Coal need reproduces the generator's energy estimate. The other columns show supply.

| Tag | Factories | Coal need | Coal | Steel | Oil | Aluminium | Rubber | Tungsten | Chromium |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| HLT | 180 | 84.89 | 126 | 165 | 178 | 36 | 0 | 20 | 28 |
| AGL | 111 | 32.77 | 56 | 95 | 22 | 14 | 0 | 10 | 12 |
| AVT | 92 | 22.60 | 38 | 80 | 17 | 14 | 0 | 10 | 8 |
| SVW | 26 | 1.30 | 16 | 22 | 0 | 2 | 0 | 0 | 2 |
| WRW | 12 | 0.00 | 6 | 10 | 3 | 0 | 0 | 2 | 2 |
| WUK | 12 | 0.00 | 4 | 8 | 3 | 0 | 0 | 0 | 0 |
| DNW | 9 | 0.00 | 37 | 92 | 7 | 10 | 18 | 2 | 2 |
| DSW | 13 | 0.00 | 35 | 62 | 20 | 23 | 59 | 5 | 6 |
| DSC | 8 | 0.00 | 71 | 156 | 22 | 23 | 52 | 13 | 11 |

For F civilian and military factories plus dockyards, the generator estimates coal as max(0, (F × min(6.6, 0.25 + 0.0225 × F) − 10) ÷ 9). A displayed zero means the assumed base energy covers the modeled requirement. Live factory use, trade and modifiers can change it.

National pools for steel, coal, aluminium, chromium and tungsten are design targets. The GIS helps determine where to place them. Resource potential does not establish annual production. Oil is separately assigned from active fields with per-state rounding and a minimum for producing states.

## Opening production requests

The current build has three scripted military lines per country. The installed basic rifle consumes two steel per assigned factory. Artillery adds one tungsten per two steel. Support equipment adds one aluminium per two steel. The numbers below describe the requested lines before the AI reallocates capacity.

| Tag | Requested / military factories | Rifles / guns / support | Steel need | Tungsten need | Aluminium need | Raw shortage on these lines |
|---|---:|---|---:|---:|---:|---|
| HLT | 4 / 55 | 2 / 1 / 1 | 8 | 1 | 1 | None |
| AGL | 4 / 34 | 2 / 1 / 1 | 8 | 1 | 1 | None |
| AVT | 4 / 40 | 2 / 1 / 1 | 8 | 1 | 1 | None |
| SVW | 3 / 11 | 1 / 1 / 1 | 6 | 1 | 1 | 1 tungsten |
| WRW | 3 / 6 | 1 / 1 / 1 | 6 | 1 | 1 | 1 aluminium |
| WUK | 3 / 6 | 1 / 1 / 1 | 6 | 1 | 1 | 1 tungsten, 1 aluminium |
| DNW | 3 / 2 | 1 / 1 / 1 | 6 | 1 | 1 | None |
| DSW | 3 / 2 | 1 / 1 / 1 | 6 | 1 | 1 | None |
| DSC | 3 / 2 | 1 / 1 / 1 | 6 | 1 | 1 | None |

Only 21 of Patria's 152 military factories are requested by the opening lines. The remaining 131 may be assigned during play. Each placeholder requests three factories with only two available. Their lines should also be checked. The scripted opening lines request no trucks, convoys or ships. They therefore reveal little about rubber, chromium or operational fuel requirements.

**The first useful economic story is Wulkow.** SVW has aluminium and lacks tungsten. WRW has tungsten and lacks aluminium. Trade could ease shortages before political union. After union, the raw pools cover the two current sets of support and artillery lines exactly, before exports and modifiers. WUK lacks both. Check whether trade, stockpiles and access give the kingdom a credible alternative.

## GIS energy cross-check

I placed all 168 open assets against the exported 1916 map, using the nearest land province within the generator's six-pixel search radius. The values are source model capacities. Opening dates do not establish period-accurate output.

| Tag | Oil fields | Oil, million barrels/day | Refineries | Refining, million barrels/day | Coal power MW | Hydro MW |
|---|---:|---:|---:|---:|---:|---:|
| HLT | 21 | 2.683 | 11 | 2.946 | 37451 | 2938 |
| AGL | 13 | 0.253 | 4 | 0.644 | 16034 | 2665 |
| AVT | 12 | 0.185 | 1 | 0.315 | 19418 | 2717 |
| SVW | 0 | 0.000 | 1 | 0.227 | 7464 | 513 |
| WRW | 1 | 0.049 | 0 | 0.000 | 0 | 225 |
| WUK | 1 | 0.039 | 0 | 0.000 | 0 | 232 |

Coal stations are industrial demand indicators. Refineries process crude. Neither is a mine or oil field. Power and refinery figures are contextual and do not automatically create extra in-game resources.

## Experiment 1 · Can Anglun import rubber?

All 129 raw rubber units belong to the three placeholder exporters. I found zero naval bases in those countries, no direct shared land edge with Patria and no special crossings in the adjacency file. This is a potential gameplay blocker. Confirm it in a fresh game before adjusting the map.

1. Play AGL. Check day-one trade laws, available civilian factories, convoys and the rubber screen. Record which of DNW, DSC and DSW offer rubber and how much is available for export.
2. Start a basic truck line. Try to buy rubber from DSW, then DSC. Advance a week. Record contracted versus delivered units, the route, convoy use and production penalty. Save, reload and check again.
3. If the game supplies rubber, keep the map unchanged. If trade is blocked, identify the cause first. For a port failure, test one DSW coastal export port linked to its capital on a separate build. Verify an actual delivery before expanding to other suppliers. For a trade-law failure, adjust the exporter policy first.
4. Repeat as AVT with sea routes open and interrupted. Only imports that genuinely move by sea belong in the blockade test.

## Experiment 2 · First full military queues

A test allocation for all 152 Patrian military factories. These values are deliberately easy to compare. They do not set canon. Trains use one steel and trucks one steel plus one rubber. Naval orders are excluded so their steel demand can be measured separately.

| Tag | Rifles | Artillery | Support | Trains | Trucks | Total | Steel | Tungsten | Aluminium | Rubber |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| HLT | 25 | 10 | 7 | 7 | 6 | 55 | 97 | 10 | 7 | 6 |
| AGL | 15 | 7 | 5 | 4 | 3 | 34 | 61 | 7 | 5 | 3 |
| AVT | 20 | 9 | 5 | 5 | 1 | 40 | 74 | 9 | 5 | 1 |
| SVW | 7 | 1 | 1 | 2 | 0 | 11 | 20 | 1 | 1 | 0 |
| WRW | 4 | 1 | 0 | 1 | 0 | 6 | 11 | 1 | 0 | 0 |
| WUK | 4 | 0 | 1 | 1 | 0 | 6 | 11 | 0 | 1 | 0 |

This deliberately makes the three smaller countries test access to materials. WRW and WUK each need 11 steel under this proposal against 10 and 8 raw respectively. WUK needs an external source of aluminium. If imports fail, check the route and test alternative supply arrangements before giving national bonuses. Revisit high train allocations after measuring stockpiles.

At days 1, 7 and 30 for each starter, record factories actually assigned, daily output, free civilian factories, coal balance, energy penalty, shortages, imports, reserve equipment and reinforcement backlog. Repeat at day 90 under war conditions. Test Wulkow unification and refusal separately. A rejected merger must leave two functioning production systems.

## Experiment 3 · First technology and replacement cycle

Start with one infantry upgrade. Keep the current equipment identifiers during the test. The installed game labels the baseline rifle and support kit 1918, artillery 1934 and basic truck 1936. Give the opening models credible Desian dates before expanding downstream research.

| Proposed item | Timing | Player choice | Check |
|---|---|---|---|
| Service rifle and field kit | Starting stock | Equip regulars and hold older rifles for reserves | Every starter can sustain basic infantry |
| Improved service rifle | 1917 research target | Switch production during mobilization or keep familiar tooling | Research, switch, reinforce and retain obsolete stocks |
| Field artillery modernization | 1917–18 | Invest scarce production and tungsten in fire support | Observe actual delivery to one division |
| Motor transport and maintenance | 1918–20 | Accept rubber import costs for operational mobility | Compare rail-dependent and truck-supported supply |
| Demobilization and interwar refits | 1921–26 | Rebuild reserves or standardize on new models | AI can manage remaining stock and new production |

**Pass condition.** One country researches the rifle upgrade, shifts a line, equips an existing formation and retains useful older stocks. Its AI can complete the same sequence. Hold total national industry constant through the first comparison.

## Evidence and limits

The calculation uses local state and unit histories, the pre-resource checkpoint, the installed HOI4 equipment and state-category definitions, the 1.20 energy constants, the GIS energy layer and the 1916 resource generator. No new campaign was launched. Stock depletion, trade availability, fuel use, effective coal consumption and AI reallocations remain to be observed.
