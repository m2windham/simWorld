# Arc baseline: 8 seeds, 900 days, after backlog 76

This is the run set later lanes compare against. Backlog 76 (PR 160) moved
where the town founds, so every number before it describes a different
starting site. Compare a change against these numbers, or better, rerun both
arms with [`comparing-runs.md`](comparing-runs.md). Treat this table as
what to expect, not as a substitute for a before arm.

## The runs

- **Build:** `integration/2026-11` at `177c8d4` (PR 160 squash-merged).
  The after arm ran on its head `ad89dab`, which has the same code.
- **Command,** one job per seed (`.github/workflows/lane-runs.yml` on
  `ci/lane-runs`, Actions run 47695444910):

  ```sh
  dotnet artifacts/bin/SimWorld.Bench/release/SimWorld.Bench.dll --suite arc \
    --arc-every 30 --band 20 --solo false --threats true --death-detail true \
    --days 900 --seed <seed>
  ```

- **Seeds:** 7, 8, 9, 11, 99, 101, 102, 2025. Per-seed values below are in
  that order.

## The numbers

| Reading | Mean per run | Per seed | Detects (8 v 8) |
| --- | --- | --- | --- |
| Deaths | 24.5 | 25, 23, 29, 29, 24, 19, 24, 23 | ±4.4 |
| Raids | 44 | 45, 45, 46, 42, 44, 41, 46, 43 | ±2.1 |
| Raid deaths per raid | 0.52 | 0.53, 0.47, 0.61, 0.64, 0.50, 0.44, 0.50, 0.44 | ±0.11 |
| Population, day 900 | 43.8 | 43, 50, 42, 44, 32, 48, 47, 44 | ±8.6 |
| Births | 19.9 | 23, 22, 19, 25, 10, 19, 24, 17 | ±6.1 |
| Mood, day 900 | 0.66 | 0.70, 0.56, 0.73, 0.70, 0.65, 0.63, 0.66, 0.66 | ±0.06 |
| Mood, mean | 0.70 | 0.71, 0.69, 0.70, 0.70, 0.71, 0.72, 0.70, 0.69 | ±0.02 |
| Food stores, day 900 | 3,256 | 2,577, 4,287, 2,924, 3,034, 2,991, 2,927, 3,846, 3,463 | ±882 |
| Food stores, lowest | 1,239 | 1,489, 1,849, 748, 830, 1,227, 788, 1,148, 1,835 | ±597 |
| Wealth, day 900 | 36,727 | 23,461, 52,522, 28,958, 33,557, 39,940, 25,251, 49,917, 40,212 | ±12,860 |

The detects column is the half-width of the 95% Welch interval from the PR
160 comparison. A difference smaller than that is seed noise, not a change.

## Era pace

| Era | Mean arrival day | Reached in | Per seed |
| --- | --- | --- | --- |
| Bronze | 66 | 8 of 8 | 63, 73, 67, 60, 69, 59, 71, 65 |
| Classical | 180 | 8 of 8 | 165, 249, 176, 154, 180, 162, 181, 175 |
| Medieval | 306 | 8 of 8 | 301, 330, 304, 244, 373, 335, 282, 278 |
| Industrial | 426 | 8 of 8 | 419, 455, 418, 355, 510, 444, 404, 402 |
| Information | 659 | 8 of 8 | 661, 698, 632, 582, 737, 719, 612, 632 |
| Exotic | 834 | 5 of 8 | 871, 842, 792, 822, 842 |

Against the design targets, Industrial at about day 435 and Information
between days 615 and 825, the pace is on target. Every town survives all 900
days with no starvation.

## What changed from the run before it

Against `dd543aa`, the commit just before PR 160, every reading above was
inside its detects band. Three of the eight seeds played identically on both
arms because their old founding tile already had deep soil. Exotic dropped
from 6 of 8 runs to 5 of 8, which is also inside the noise.
