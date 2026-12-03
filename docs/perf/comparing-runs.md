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

## Reading the report

Each row is one reading pooled over the runs: the mean, each run's value in
brackets, the difference, and **detects**, the half-width of the 95% interval of
the difference (Welch's t). That half-width is the smallest difference these runs
could tell from seed noise. A row says `signal` when the difference is larger than
that and `noise` when it is not.

- **Compare rates, not totals, where the exposure differs.** A build that brings
  fewer raids will show fewer raid deaths without raids being any deadlier. The
  `raid deaths per raid` row is the pooled ratio (all deaths in a raid's three-day
  window over all raids), with its interval taken over the per-run ratios.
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

WORKED_EXAMPLE

## What it can detect

DETECTION
