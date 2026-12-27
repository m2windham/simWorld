# What a late day costs: the reachable-vein flood

Backlog item 120: late in a run each game day costs more real time. The Unity
host gives a game day at most 20 real seconds at top speed, so a day that costs
more than that on a player's machine stutters below top speed. PRs 212 and 216
took day 390 from 20.7 s to 11.1 s on the bench machine. This note is the next
step, for days 400 to 900.

## Where the time went at day 600

Two populated arc runs (`--suite arc --arc-every 30 --band 20 --solo false
--threats true --death-detail true`), seeds 99 and 2025, were saved at day 600 on
the integration build of Dec 27 (`8f13630`). Unprofiled, two runs at once on the
4-vCPU bench box, seconds of wall time per game day:

| day | seed 99 | seed 2025 |
| --- | --- | --- |
| 90 | 5.3 | 4.2 |
| 300 | 7.5 | 6.7 |
| 450 | 13.8 | 8.7 |
| 540 | 19.9 | 12.2 |
| 600 | 19.8 | 11.3 |

Resumed from the day-600 save with `--profile true` (the profiler's own cost is
about 40%, so read shares, not seconds), seed 99 spent 27.1 profiled s/day in the
tick, of which:

| path | ms per game day | share of tick |
| --- | --- | --- |
| `workgiver/ConstructChopWood` | 9,253 | 34% |
| `pawn/jobs/driver/JobDriver_GotoWander` (the think after a wander ends) | 8,513 | 31% |
| `tick/post/00 TickMaps` | 3,662 | 14% |
| `pawn/health` | 1,764 | 7% |

A `dotnet-trace` sample of seed 2025 over the same window put
`MaterialLadder.ReachableYields` at 8.8% of the simulation thread by itself, under
`MaterialLadder.HasReachableVein`, called from
`WorkGiver_ConstructChopWood.TreeWoodShortfalls` → `WoodStock.DailyBurn` →
`SettlementFuelStock.BurnFuel` and from `Armoury.IngredientsInReach`.

## Why

`ReachableYields` (`src/SimWorld.Core/Crafting/MaterialLadder.cs`) floods from
every open rock face through the mountain behind it to find which ores a miner
could reach. It kept its answer for one tick. In a late town something asks on
most ticks: the chop-wood scan sizes the woodpile by the boilers' burn, and each
boiler asks whether coal can be had; the armoury and the weapon planner ask about
every metal. So a big mountain was flooded up to 60,000 times a game day, and the
mountain does not change from one tick to the next.

## The fix

Keep the flood until one of the four things it reads changes:

- the building list (`ListerThings.GroupVersion(Building)`): rock, ore and every
  edifice that could move a region boundary are buildings;
- which cells can be stood on (`PathGrid.WalkabilityVersion`);
- the region graph (`RegionAndRoomUpdater.Version`): component ids hold only
  within one version;
- the connected component the band stands in (`Reachability.ComponentAt`), since
  `MiningInitiative.FaceReachable` only asks whether a face's neighbour shares it.

The grids are compared by reference too, because a load builds new ones whose
counters start again. This is the key `MiningInitiative.FaceCandidates` already
uses for the face list, plus the band's reach. RimWorld keeps such things
current as the map changes; this does the same by version, not by event.

Nothing in the flood draws a random number and its answer is the same set, so no
draw moves. Resumed from both day-600 saves, the before and after builds print
identical logs over ten days, line for line.

## Before and after

Resumed from the day-600 saves, 10 game days, `--profile false`, two runs at once
on the same box (wall time includes loading the save):

| seed | before | after |
| --- | --- | --- |
| 99 | 221.9 s (22.2 s/day) | 120.8 s (12.1 s/day) |
| 2025 | 122.6 s (12.3 s/day) | 102.2 s (10.2 s/day) |

Seed 99's town sits against a large mountain, so it paid the most. In the
prototype of the same key, profiled, `ConstructChopWood` fell from 9,253 to 570 ms
per game day and the wander think from 8,513 to 2,801.

`tests/SimWorld.Core.Tests/Crafting/ReachableVeinCacheTests.cs` asks within one
tick after a vein is mined out, found again, cut off by water and opened again.
Dropping the building and walkability versions from the key fails both tests.

## What is left

In the prototype's profile after the fix (seed 99, day 600, 18.5 profiled s/day in
the tick) the cost is spread out: the work scans under `think/main` (5.2 s, no
giver above 0.65 s), `TickMaps` (3.2 s: rooms, steady environment effects, power,
farming, each under 0.8 s), and the health tick (2.0 s, `CheckForStateChange` on
every pawn every tick). The grower givers walk every plant on the map each call.
None is a one-line fix that keeps every draw in place; each is a lane of its own.
