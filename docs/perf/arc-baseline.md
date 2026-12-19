# Arc baseline: 8 seeds, 900 days, Dec 19

This is the run set later lanes compare against. It replaces the Dec 6 set
(after backlog 76), which predates PRs 185 to 226: winter in normal play,
children's portions, droughts, irrigation, outlaws and the rest of the
engagement work. Compare a change against these numbers, or better, rerun both
arms with [`comparing-runs.md`](comparing-runs.md). Treat this table as what to
expect, not as a substitute for a before arm.

## The runs

- **Build:** `integration/2026-11` at `d670f9c` (PR 226).
- **Command,** one run per seed, on a 4-core cloud machine:

  ```sh
  dotnet artifacts/bin/SimWorld.Bench/release/SimWorld.Bench.dll --suite arc \
    --arc-every 30 --band 20 --solo false --threats true --death-detail true \
    --days 900 --seed <seed>
  ```

- **Seeds:** 7, 8, 9, 11, 99, 101, 102, 2025. Seeds 7 and 9 were cut off at
  day 870 by a machine restart; their era days are complete (both reached the
  last age before then), and they are left out of the end-of-run readings.

## The numbers

Six seeds that ran the full 900 days, in the order 8, 11, 99, 101, 102, 2025.

| Reading | Mean per run | Per seed |
| --- | --- | --- |
| Deaths | 25.3 | 23, 27, 25, 25, 23, 29 |
| Raids | 56 | 65, 56, 53, 48, 58, 56 |
| Population, day 900 | 46.2 | 45, 50, 41, 55, 40, 46 |
| Births | 27.3 | 29, 29, 25, 35, 20, 26 |
| Mood, day 900 | 0.54 | 0.52, 0.52, 0.56, 0.56, 0.50, 0.57 |
| Mood, mean | 0.58 | 0.56, 0.61, 0.56, 0.58, 0.59, 0.57 |
| Food stores, day 900 | 1,157 | 1,207, 1,424, 791, 869, 1,497, 1,151 |
| Food stores, lowest | 401 | 351, 417, 504, 281, 486, 369 |
| Wealth, day 900 | 20,569 | 20,147, 16,563, 20,034, 10,682, 33,544, 22,443 |
| Starvation and cold deaths | 0 | 0 on every seed |

Against Dec 6: more raids (56 against 44), lower mood (0.58 mean against
0.70), and food stores a third of what they were. Food now binds: in 28 of the
117 samples where an age asks for food in store, the town held less than it
asked (the lowest sampled 12 to 17 days of food), with no one starving to death.
That is backlog 81's ask, met by the droughts, winter and portions that landed
since.

## Era pace, left alone

| Era | Mean arrival day | Reached in | Per seed (7, 8, 9, 11, 99, 101, 102, 2025) |
| --- | --- | --- | --- |
| Bronze | 69 | 8 of 8 | 77, 68, 67, 75, 65, 65, 71, 68 |
| Classical | 144 | 8 of 8 | 160, 144, 138, 150, 136, 135, 148, 138 |
| Medieval | 278 | 8 of 8 | 279, 274, 257, 284, 250, 247, 365, 264 |
| Industrial | 400 | 8 of 8 | 403, 396, 377, 400, 366, 362, 497, 398 |
| Information | 662 | 7 of 8 | 643, 751, 603, 692, 587, -, 714, 647 |
| Exotic | 820 | 4 of 8 | 843, -, 813, -, 783, -, -, 841 |

Why the other four miss the last age, read from the age's own conditions:

- **The town studies cheaper things first.** By design it does not chase what
  its own age asks for (`ResearchAgenda.AsksOfTheAge`, engagement design call
  P2): the age's card and the stall letter name the research, and setting it is
  the player's call. Seed 102's Classical age asked for 100 iron for 150 days
  before the town learned Iron; every town learned Electricity about 115 days
  into the Industrial age, after a dozen cheaper projects. The last age opens 270
  days after the grid starts, so a late grid is a late Exotic.
- **Seed 101 has no ore at all.** No rock on its land, so no prospecting, and
  ore only when its food is spare enough to buy some, about 300 ore a season.
  On `d670f9c` its iron went into iron stoves for its old houses while its
  generator waited for 100 steel from day 570 to the end; it never left the
  Industrial age. PR 229 has old hearths wait for their stoves while a works
  site lacks metal: the same seed then made 826 steel (304 before) and reached
  the Information age on day 802.

### The same seeds on DougPC at `f4ba50e` (PR 229)

All eight seeds ran the full 900 days, left alone, on DougPC (output
`H:/dev/_builds/arc-900-f4ba50e-r2`). Seven of eight reached the last age:

| Seed | 7 | 8 | 9 | 11 | 99 | 101 | 102 | 2025 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Exotic reached on day | 883 | 841 | 788 | - | 842 | 872 | 842 | 888 |
| Deaths | 18 | 22 | 23 | 18 | 17 | 13 | 28 | 16 |

Seed 11 ended in the Information age. No starvation or cold deaths on any seed;
most deaths were in raids. Towns left alone therefore land between day 790 and
890, close to the design's 825 and close to the end of a 900-day run, so a
change that slows them by more than a few weeks pushes some past day 900.

## Era pace, with a player who follows the age's card

`--research follow` (PR 229) adds a stand-in player who, every five days, sets
the cheapest research the age's conditions are waiting on, as a player reading
the card would. Nothing else changes. Same build and seeds; seed 101 was not
run this way.

| Era | Mean arrival day | Reached in | Per seed (7, 8, 9, 11, 99, 102, 2025) |
| --- | --- | --- | --- |
| Bronze | 41 | 7 of 7 | 43, 40, 39, 44, 40, 45, 36 |
| Classical | 85 | 7 of 7 | 90, 83, 82, 91, 79, 92, 75 |
| Medieval | 194 | 7 of 7 | 212, 192, 189, 182, 185, 220, 179 |
| Industrial | 287 | 7 of 7 | 311, 284, 279, 264, 274, 324, 270 |
| Information | 454 | 7 of 7 | 453, 428, 425, 512, 426, 483, 454 |
| Exotic | 668 | 7 of 7 | 663, 633, 636, 721, 632, 730, 662 |

Deaths 18.7 per run, population 54.7 at day 900, no starvation or cold deaths.

Every town that reads the card reaches the last age, and about 150 days ahead
of the design pace (Industrial at about day 435, Exotic at about 825). Left
alone, half of them miss it. Whether a card-reading player should climb nearer
the design days is a pacing decision, open as of Dec 19.
