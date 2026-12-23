# Arc baseline: 8 seeds, 900 days, Dec 23

This is the run set later lanes compare against. It replaces the Dec 19 set
(`d670f9c`, PR 226), which predates PRs 229 to 241: hunger that lasts, the
slower ages, metal for a town at war, works accidents, lapsing orders and
childhood illness among them. Compare a change against these numbers, or
better, rerun both arms with [`comparing-runs.md`](comparing-runs.md). Treat
this table as what to expect, not as a substitute for a before arm.

## The runs

- **Build:** `integration/2026-11` at `98e1b67` (PR 241). A second set at
  `b11cdc7` (PR 239), the build before childhood illness, is kept below
  because it shows what that one change did.
- **Command,** one run per seed, on a 4-core cloud machine:

  ```sh
  dotnet artifacts/bin/SimWorld.Bench/release/SimWorld.Bench.dll --suite arc \
    --arc-every 30 --band 20 --solo false --threats true --death-detail true \
    --days 900 --seed <seed>
  ```

  The card-following arm adds `--research follow`.
- **Seeds:** 7, 8, 9, 11, 99, 101, 102, 2025, all eight run the full 900 days
  left alone. A machine restart stopped four of them partway; they were rerun
  from day 0, and their day-90 readings matched the stopped runs exactly.

## The numbers, left alone

| Reading | Mean per run | Per seed |
| --- | --- | --- |
| Deaths | 22.5 | 24, 33, 14, 16, 24, 23, 26, 20 |
| of which illness | 7 | 9, 9, 7, 5, 7, 6, 9, 5 |
| of which injury | 15 | 14, 24, 7, 11, 16, 16, 17, 14 |
| Raids | 59 | 59, 61, 53, 56, 59, 57, 72, 57 |
| Population, day 900 | 49 | 52, 55, 52, 41, 54, 43, 35, 61 |
| Births | 32 | 32, 42, 35, 23, 37, 31, 20, 35 |
| Mood, day 900 | 0.59 | 0.61, 0.61, 0.63, 0.60, 0.61, 0.61, 0.54, 0.54 |
| Mood, mean | 0.60 | 0.60, 0.60, 0.60, 0.59, 0.61, 0.59, 0.58, 0.60 |
| Food stores, day 900 | 1,013 | 1,596, 1,607, 1,136, 565, 690, 750, 989, 769 |
| Food stores, lowest | 364 | 636, 248, 485, 300, 0, 447, 427, 371 |
| Wealth, day 900 | 19,837 | 22,682, 24,132, 19,743, 17,229, 20,347, 17,176, 19,870, 17,519 |
| Starvation deaths | 0 | 0, 0, 0, 0, 0, 0, 0, 0 |
| Cold deaths | 0 | 0, 0, 0, 0, 0, 0, 0, 0 |

No one starved or froze to death on any seed. Seed 99's lowest food reading of
0 is the day-360 sample, taken while its old town houses were coming down
(wealth fell from 9,315 to 5,255 the same sample, with 170 food on the map);
by day 390 it held 626 again.

## Era pace, left alone

| Era | Mean arrival day | Reached in | Per seed (7, 8, 9, 11, 99, 101, 102, 2025) |
| --- | --- | --- | --- |
| Bronze | 71 | 8 of 8 | 82, 68, 67, 77, 67, 67, 74, 63 |
| Classical | 148 | 8 of 8 | 167, 139, 139, 152, 140, 139, 168, 140 |
| Medieval | 287 | 8 of 8 | 290, 252, 263, 321, 249, 244, 364, 311 |
| Industrial | 410 | 8 of 8 | 416, 372, 383, 442, 369, 364, 494, 443 |
| Information | 634 | 8 of 8 | 597, 572, 599, 662, 572, 632, 709, 725 |
| Exotic | 814 | 6 of 8 | 808, 782, 798, 872, 782, 842, -, - |

Six of eight reach the last age, on days 782 to 872, against the design's 825.
The two that miss were studying it at day 900: seed 102 (44% learned) entered
the Information age on day 709 with 35 people, the smallest town of the eight,
and seed 2025 (82% learned) on day 725. A town left alone lands near the end of
a 900-day run, so a change that slows it by a few weeks pushes some past day
900, as it did on Dec 19.

## What childhood illness did (`b11cdc7` against `98e1b67`)

The same eight seeds left alone on `b11cdc7`, the build just before PR 240:

| Reading | `b11cdc7` | `98e1b67` | Read with `compare.py` |
| --- | --- | --- | --- |
| Deaths a run | 17.1 | 22.5 | +5.4, at the edge of what 8 seeds can tell (±5.4) |
| Illness deaths a run | 2.3 | 7.1 | 5.6 of them childhood fever, new in PR 240 |
| Population, day 900 | 59.2 | 49.1 | -10.1, a real change (±9.2) |
| Births a run | 32.2 | 31.9 | no change |
| Mood, mean | 0.60 | 0.60 | no change |
| Reached the last age | 8 of 8 | 6 of 8 | the two misses are above |
| Last age, mean day | 812 | 814 | no change for the towns that reach it |

So childhood fever takes about one child in six born, most of them in their
first year, and leaves a town about ten people smaller at day 900. Before medicine, a fifth to a half of children died before adulthood, so
this sits at the mild end of history. It also leaves the smallest towns a few
weeks short of the last age by day 900.

Against Dec 19 (`d670f9c`, six full runs): deaths 25.3 a run then, 17.1 on
`b11cdc7` and 22.5 now; the Dec 19 set had 4 of 8 towns reach the last age on
the cloud machine and 7 of 8 on DougPC at `f4ba50e`.

## Era pace, with a player who follows the age's card

`--research follow` (PR 229) adds a stand-in player who, every five days, sets
the cheapest research the age's conditions are waiting on, as a player reading
the card would. Nothing else changes. Seeds 7, 8, 9 and 11 on `98e1b67`, and
seeds 7, 8, 9, 11 and 99 on `b11cdc7` as a check (the illness aside, the same
build).

| Reading | Mean per run | Per seed |
| --- | --- | --- |
| Deaths | 21.5 | 15, 23, 27, 21 |
| of which illness | 4 | 4, 2, 4, 4 |
| of which injury | 18 | 11, 21, 22, 17 |
| Raids | 59 | 58, 62, 54, 63 |
| Population, day 900 | 56 | 63, 53, 60, 49 |
| Births | 35 | 36, 34, 41, 29 |
| Mood, day 900 | 0.63 | 0.63, 0.59, 0.67, 0.65 |
| Mood, mean | 0.60 | 0.61, 0.60, 0.61, 0.60 |
| Food stores, day 900 | 1,193 | 1,341, 1,411, 1,745, 275 |
| Food stores, lowest | 402 | 585, 211, 585, 228 |
| Wealth, day 900 | 21,973 | 21,587, 20,721, 29,919, 15,666 |
| Starvation deaths | 0 | 0, 0, 0, 0 |
| Cold deaths | 0 | 0, 0, 0, 0 |

| Era | Mean arrival day | Reached in | Per seed (7, 8, 9, 11) |
| --- | --- | --- | --- |
| Bronze | 55 | 4 of 4 | 55, 55, 54, 55 |
| Classical | 131 | 4 of 4 | 127, 128, 127, 141 |
| Medieval | 227 | 4 of 4 | 234, 223, 222, 228 |
| Industrial | 347 | 4 of 4 | 353, 343, 343, 348 |
| Information | 505 | 4 of 4 | 503, 512, 504, 500 |
| Exotic | 695 | 4 of 4 | 678, 722, 673, 707 |

On `b11cdc7` the five seeds reached the last age on days 678, 722, 692, 660 and
703 (mean 691), every one of them.

Every town that reads the card reaches the last age, now about 130 days ahead
of the design's 825 against 157 ahead on Dec 19 (668). The Medieval and
Industrial ages open on nearly the same day on every seed (222 to 234, 342 to
353): that is the floor from PR 233, which keeps a town in each age for at
least 80% of its written length, so a card-reading town now climbs at the
floor's pace rather than its research pace. Raising that share is the one lever
that would put such a town near the design days; it is a pacing decision,
open as of Dec 23.

Card-reading towns lose fewer children: their illness deaths are 3.5 a
run against 7.1 left alone: the fever falls with each age and with medicine,
and they reach both sooner.
