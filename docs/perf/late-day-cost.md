# What a day-400 day costs, and what grows

Backlog item 120: each game day costs more real time the longer a run goes. PRs
212 and 248 took out the two biggest growers (the delivery check's flood and the
reachable-vein flood, see [`reachable-veins-cache.md`](reachable-veins-cache.md)).
This note profiles day-400 saves on the build after them (integration `6dfbdec`,
Dec 28) and takes out the next four. Every one is a pure read made cheaper: the
same seed plays the same game, line for line.

## How it was measured

Populated arc runs (`--suite arc --arc-every 30 --band 20 --solo false --threats
true --death-detail true --days 420 --save-at 400`) on the 4-vCPU bench box:
seeds 99 and 2025 with `--profile true`, seed 101 without, three at once. The
day-400 saves were then resumed (`--suite resume --days 20`, two at once) under
`dotnet-trace collect --profile dotnet-sampled-thread-time`, converted to
speedscope and summed by frame.

## What grows

On this build the growth is mostly the town itself. Seed 101 went from 2.6 to 5.2
s per game day between day 30 and day 420 while its people went from 24 to 38.
Seed 99's profiled tick went from 4.4 to 9.9 s per game day by day 390, with 25
pawns ticking at day 30 and 51 at day 390: per pawn, a tick cost about 17% more.

That 17% is the job search. `think/main` cost 0.19 ms a search at day 30 and 0.33
ms at day 270, because a bigger town gives each search more to read: more claims,
more benches with more bills, more field cells, more stacks. In the day-400 trace
of seed 99, the job search was 39% of the simulation thread, and four reads stood
out because they cost more for every person and every thing the town added:

| read | share of the tick, seed 99, day 400 | why it grew |
| --- | --- | --- |
| `ReservationManager.CanReserve` | 5.2% | walked every claim on the map for each question about one target |
| `WorkGiver_DoBill` ingredient search | 6.0% | built a fresh def set (hundreds of food defs) and candidate list for every bench on every search |
| `WorkGiver_GrowerSow.HasJobOnCell` | 6.0% | read each field cell's things four times, on every search |
| `ShouldBeDeadFromRequiredCapacity` | 2.6% | filtered the whole capacity list, every pawn, every tick |

## The fixes

- **Claims filed by target.** `ReservationManager` keeps its list and, beside it,
  the same claims filed by target, each target's in the order they were made. A
  target's list is the subsequence the walk filtered down to, in the same order,
  so every answer is the walk's. Built lazily, and dropped on every
  `ExposeData`, so a load files its claims once their targets are resolved.
- **Bill checks reuse their working sets.** The ingredient search reuses its def
  set, and the job search hands in a candidate list it reuses. Same candidates,
  same sort, ties still broken by thing id.
- **One walk per field cell.** The sowing check reads the cell's things once and
  answers in the old precedence: a blueprint or frame anywhere refuses the cell,
  then a building, then the first plant that is not the crop is cut first, then
  any plant at all means the cell is done.
- **Lethal capacities listed once.** The death check reads a list of the lethal
  capacities kept per def database, in database order.

## Before and after

Resumed from the day-400 saves, 20 game days, two runs at once, wall time
including the load. The logs of before and after are byte-identical.

| seed | before | after |
| --- | --- | --- |
| 99 | 160 s | 135 s |
| 2025 | 172 s | 136 s |

In the day-400 trace of seed 99 after the claims and bill fixes, `CanReserve` fell
from 5.2% to 1.1% of the tick, the bill check from 6.0% to 2.9%, and feeding
patients (which asks about every food stack) from 7.5% to 3.0%.

On the pooled arc (`tools/bench/compare.py run`, seeds 99, 101, 102 and 2025,
600 days, three runs at once beside a full test run) all four seeds printed the
same log before and after over all 600 days, apart from the wall-clock lines;
every row of the report reads 0 change. The whole 600 days took:

| seed | before | after |
| --- | --- | --- |
| 99 | 63.4 min | 60.6 min |
| 101 | 54.3 min | 46.5 min |
| 102 | 56.1 min | 53.2 min |
| 2025 | 61.6 min | 56.8 min |

That is 8% over whole runs, most of it in the later days; the box was shared, so
read it as a direction, not a measurement.

Tests: `tests/SimWorld.Core.Tests/AI/ReservationIndexTests.cs` replays seeded
claim and release sequences against the old walk, written out in the test, and
compares every answer, then asks again after a save and load;
`tests/SimWorld.Core.Tests/Building/SowCellCheckTests.cs` pins the sowing check's
precedence. Both fail with the index's release left out or the blueprint check
dropped.

## What is left

The rest of a late day is spread out and grows with the number of people, not
with the age of the run: the think after a wander or a joy job ends (a full work
scan, as in RimWorld), the health tick (the pain-shock threshold is a stat read
every tick), needs and mood, and the map's steady effects. None is a pure read
that a cache can take without risking a different game. The letter stack's tick
walks every letter ever kept (271 by day 390 on seed 99) and is the one true
age-grower left, at under half a percent.
