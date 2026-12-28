# Comparing two builds over long runs

A lane that wants to say its change moved deaths, food, mood or era pace compares a
before build with an after build over **at least four seeds**, pooled, with
`tools/bench/compare.py`. One seed is not evidence either way.

## Why one seed is not enough

The simulation is deterministic, so a seed on one commit always plays the same
game. But any change at all, even one that touches nothing near death, moves one
random draw early in the run, and from then on the two games are different games.
A seed's before and after share a map and a founding band and very little else
after the first weeks.

So the spread between seeds is the noise floor for every reading. Seed 102 on
five builds that did not touch death gave 8, 19, 19, 13 and over 20 deaths in 600
days. Lanes T and U each raised a regression alarm from one seed that pooling then
showed was noise. A difference smaller than the spread between seeds is not a
finding.

## The recipe

```sh
export PATH=/root/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
git commit ...   # commit first: the tool builds commits, not the working tree
python3 tools/bench/compare.py run --before origin/integration/2026-11 --after HEAD
```

That builds both commits in private worktrees under `artifacts/compare/`, runs
seeds 99, 101, 102 and 2025 on each for 600 days (the populated-world arc run every
lane has used: `--suite arc --arc-every 30 --band 20 --solo false --threats true
--death-detail true`), one run per core at a time, and writes
`artifacts/compare/report.md`. Both arms' runs are interleaved, so a run stopped
partway leaves matched pairs, and re-running the same command skips every log
that already finished.

- `--seeds 99,101,102,2025,42,7` adds seeds. Six or eight is better when the
  change you expect is small; see "What it can detect" below.
- `--days 900` for a question about the late eras (Information lasts past 600).
- `-- --edicts auto` passes extra bench arguments to both arms.
- `--out DIR` keeps two comparisons apart. Use a lane-private directory when
  several lanes share a machine (CLAUDE.md, "Your scratchpad is not lane-private").

Logs that already exist, from this tool or from before it, are compared with:

```sh
python3 tools/bench/compare.py report --before 'runs/before-*.txt' --after 'runs/after-*.txt'
```

Each arc log ends in an `arc-result:` line of `key=value` pairs that the tool reads.
A log from before that line existed is read from the prose instead, and gives the
same numbers.

`report` also reads `--suite playstyle` logs: their closing `playstyle-result:` line carries the same `key=value`
shape. That is the bench to use for the outlaw and peace choices, since the arc's world keeps a hostile people in
reach and outlaws rarely come. `--outlaws pay|pardon|watch` has a stand-in deal with a loose band one way whenever the
god view allows it (a playstyle player then sends no posse while that answer holds), and `--peace accept|refuse`
answers rivals' envoys; both work on `arc` and `playstyle`.

## Reading the report

Each row is one reading pooled over the runs: the mean, each run's value in
brackets (in log file name order, so the same seed sits in the same place in both
columns), the difference, and **detects**, the half-width of the 95% interval of
the difference (Welch's t). That half-width is the smallest difference these runs
could tell from seed noise. A row says `signal` when the difference is larger than
that and `noise` when it is not.

- **Compare rates, not totals, where the exposure differs.** A build that brings
  fewer raids will show fewer raid deaths without raids being any deadlier. The
  `raid deaths per raid` row is the pooled ratio (all deaths in a raid's three-day
  window over all raids), with its interval taken over the per-run ratios.
- **Raid size against town size.** `raidPointsMean`, `raidersMean` and
  `raidTownMean` are the average raid and the average town it hit, each raid
  as it came. `raidersPerHead`, `raidPointsPerHead` and `raidLostPer100` divide
  by the town's head count at the moment of each raid, so a town that grew and
  drew bigger raids shows the same per-head numbers, and only raids that got
  bigger or deadlier for each person in them move them.
- **Deaths by cause and by killer** (`deaths.Injury`, `killedBy.RaidEnemy`) say
  which half of a change in deaths moved.
- **Era days** count only the runs that reached that era; the row says how many
  did. An era reached in 2 of 4 runs before and 4 of 4 after is itself the
  finding, whatever the day.
- **Insults, slights and fights** are whole-run totals from `SocialTally`.
- A row marked `noise` is not proof of no effect. It means an effect, if there is
  one, is smaller than **detects**. If that is too coarse for the question, add
  seeds; do not re-run the same seeds hoping for a different answer.
- Twenty rows at 95% will show about one false `signal` by chance. One `signal`
  among twenty, in a reading the change had no reason to touch, is that one.

The instruments are not the target (CLAUDE.md, "The player is the point"). This
tells a lane whether its change did what it meant; it does not say whether the
game got better.

## Worked example: PR 142 (raid reach, violent-only adaptation)

PR 142 narrowed which raids teach the storyteller to adapt and how far raiders reach
into a settlement. Before is `ebc2b63`, the commit before it; after is `ee3370a`.
Four seeds each, 600 days. The logs predate the `arc-result:` line, so the tool read
them from the prose (and left births out, which those logs never counted).

| reading | before | after | diff | detects |
| --- | --- | --- | --- | --- |
| deaths | 15.8 | 13.8 | -2 | ±5.0 |
| raids | 26 | 28.2 | +2.3 | ±5.7 |
| raid deaths per raid (pooled) | 0.58 | 0.40 | -0.18 (-32%) | ±0.23 |
| deaths.Injury | 12.5 | 8.8 | -3.8 | ±6.1 |
| pop at day 600 | 39.2 | 34.5 | -4.8 | ±6.5 |
| moodMean | 0.71 | 0.72 | +0.00 | ±0.02 |
| foodStores | 2,521 | 2,901 | +380 | ±1,760 |
| Industrial reached on day | 457 | 439 | -18 | ±69 |

Every row says `noise`. Raids got a little more frequent and each one a third less
deadly, which is the direction PR 142 aimed for, but a 32% drop in deaths per raid is
inside what four seeds can tell from chance. The honest reading is "consistent with
what the PR meant, not shown by it". Seed 102 alone, the run that started the alarm,
went from 19 deaths to 13; nothing pooled says the PR made the settlement worse.

Note what a one-seed reading would have claimed: seed 102 more than halves its raid
deaths (19 to 9), seed 99 does not move (12 to 12) and seed 2025 rises (14 to 15).
Any one of them could have been written up as the result.

## What it can detect

The **detects** column is the answer for a given comparison. From four seeds a side
on the arc run, the smallest change that shows as `signal` is about:

| reading | detects (4 seeds) | as a share of the mean |
| --- | --- | --- |
| deaths in 600 days | ±5 | about 33% |
| raid deaths per raid | ±0.23 | about 40% |
| population at day 600 | ±6.5 | about 17% |
| mean mood | ±0.02 | about 3% |
| food stores at day 600 | ±1,760 | about 65% |
| fights | ±28 | about 50% |
| Bronze / Industrial era day | ±20 / ±69 days | about 15% |

So four seeds catch a change that moves deaths by a third, population by a sixth or
an era by a fortnight to two months. They do not catch a 10% change in deaths, and
food stores at one day are almost too noisy to use; `foodStoresMin` and `moodMin` are
steadier ways to ask about lean times.

The half-width shrinks with more seeds, a little faster than one over the square root
because the t value falls too:

| seeds a side | detects, relative to four seeds |
| --- | --- |
| 4 | 1.0 |
| 8 | about 0.6 |
| 16 | about 0.4 |

Eight seeds on four cores take about two hours for both arms; sixteen take about four.
Pick the count from the size of change you expect, before you look at the result.
