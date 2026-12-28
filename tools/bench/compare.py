#!/usr/bin/env python3
"""Pooled before/after comparison of long arc runs (docs/perf/comparing-runs.md).

One 600-day run of one seed cannot tell a change from noise: seed 102 alone gave 8, 19, 19, 13 and 20+ deaths
across five builds that did not touch death at all. This runs the same seeds on two commits, in parallel, and
reports each reading pooled over the seeds with an interval that says how large a difference the sample could
have told apart from chance.

    # build both commits in private worktrees, run every seed on each, report
    python3 tools/bench/compare.py run --before origin/integration/2026-11 --after HEAD

    # report logs that already exist (any arc log, from before or after arc-result existed)
    python3 tools/bench/compare.py report --before 'runs/before-*.txt' --after 'runs/after-*.txt'

The runs are treated as independent samples, not as pairs: two builds of the same seed share a world but diverge
within days, so a seed's before and after are no more alike than two different seeds. Nothing here reads the
simulation; it only starts the bench and reads what the bench prints.
"""

from __future__ import annotations

import argparse
import concurrent.futures
import glob
import math
import os
import re
import shutil
import statistics
import subprocess
import sys
import time
from dataclasses import dataclass, field

DEFAULT_SEEDS = "99,101,102,2025"
DEFAULT_ARGS = ["--suite", "arc", "--arc-every", "30", "--band", "20", "--solo", "false", "--threats", "true",
                "--death-detail", "true"]
BENCH_PROJECT = "tools/bench/SimWorld.Bench/SimWorld.Bench.csproj"
BENCH_DLL = "artifacts/bin/SimWorld.Bench/release/SimWorld.Bench.dll"

# Two-sided 95% Student t critical values by degrees of freedom; between rows the lower df (the wider value) is used.
T95 = [(1, 12.706), (2, 4.303), (3, 3.182), (4, 2.776), (5, 2.571), (6, 2.447), (7, 2.365), (8, 2.306), (9, 2.262),
       (10, 2.228), (12, 2.179), (15, 2.131), (20, 2.086), (30, 2.042), (60, 2.000)]


def t95(df: float) -> float:
    if df >= 120:
        return 1.96
    value = T95[0][1]
    for d, t in T95:
        if df >= d:
            value = t
    return value


# ---------------------------------------------------------------------------------------------------------------
# reading a log
# ---------------------------------------------------------------------------------------------------------------

def num(text: str) -> float:
    return float(text.replace(",", ""))


@dataclass
class Run:
    path: str
    values: dict[str, float] = field(default_factory=dict)
    era: str = "-"
    setup: str = ""
    complete: bool = False


SAMPLE_RE = re.compile(
    r"^sample day (?P<day>[\d,]+) .*?; pop (?P<pop>[\d,]+) \(.*?citizens (?P<cit>[\d,]+)\), mood (?P<mood>[-\d.,]+); "
    r"deaths (?P<deaths>.*?); food map (?P<fmap>[-\d.,]+) stores (?P<fstores>[-\d.,]+); threat [-\d.,]+ wealth "
    r"(?P<wealth>[-\d.,]+); moments (?P<moments>\d+)")
RAID_RE = re.compile(r"^raid summary: (?P<raids>\d+) raids, .*?, (?P<lost>\d+) citizens dead within 3 days.*?; largest "
                     r"(?P<largest>[-\d.,]+|-)")
SOCIAL_RE = re.compile(r"social: insults \+\d+ \(total (?P<insults>\d+)\), slights \+\d+ \(total (?P<slights>\d+)\), "
                       r"fights \+\d+ \(total (?P<fights>\d+)\)")
LEDGER_RE = re.compile(r"^\s*ledger: deaths \d+ \((?P<causes>[^)]*)\)(?: \[(?P<sources>[^\]]*)\])?")
ERA_ROW_RE = re.compile(r"^\| (?P<era>[A-Za-z]+) \| (?P<day>[\d,]+|-) \|")
SEED_RE = re.compile(r"\bseed (?P<seed>\d+)")
CAUSES = ["Age", "Starvation", "Disease", "Injury", "Unknown", "Exposure"]


def parse(path: str) -> Run:
    run = Run(path)
    with open(path, encoding="utf-8", errors="replace") as f:
        lines = f.read().splitlines()

    for line in lines:
        if line.startswith("> TribalStart"):
            run.setup = SEED_RE.sub("seed *", line)
        # --suite playstyle prints the same key=value shape under its own name.
        prefix = next((p for p in ("arc-result: ", "playstyle-result: ") if line.startswith(p)), None)
        if prefix:
            for token in line[len(prefix):].split():
                key, _, value = token.partition("=")
                if key == "era":
                    run.era = value
                else:
                    try:
                        run.values[key] = float(value)
                    except ValueError:
                        pass
            run.complete = True
            extras(run, lines)
            return run

    # A log from before arc-result: the same readings, read off the prose.
    samples = [m for m in (SAMPLE_RE.match(line) for line in lines) if m]
    if not samples:
        return run
    last = samples[-1]
    taken = samples[1:] or samples
    v = run.values
    v["day"] = num(last["day"])
    v["pop"] = num(last["pop"])
    v["popPeak"] = max(num(s["pop"]) for s in samples)
    v["citizens"] = num(last["cit"])
    v["mood"] = num(last["mood"])
    v["moodMean"] = statistics.fmean(num(s["mood"]) for s in taken)
    v["moodMin"] = min(num(s["mood"]) for s in taken)
    v["foodStores"] = num(last["fstores"])
    v["foodStoresMin"] = min(num(s["fstores"]) for s in taken)
    v["foodMap"] = num(last["fmap"])
    v["wealth"] = num(last["wealth"])
    v["moments"] = num(last["moments"])
    total = 0.0
    for cause in CAUSES:
        m = re.search(r"\b" + cause + r" (\d+)", last["deaths"])
        v["deaths." + cause] = float(m.group(1)) if m else 0.0
        total += v["deaths." + cause]
    v["deaths"] = total
    ledgers = [m for m in (LEDGER_RE.match(line) for line in lines) if m]
    if ledgers and ledgers[-1]["sources"]:
        for part in ledgers[-1]["sources"].split(", "):
            name, _, count = part.rpartition(" ")
            if name:
                v["killedBy." + name.replace(" ", "_")] = num(count)
    socials = [m for m in (SOCIAL_RE.search(line) for line in lines) if m]
    if socials:
        v["insults"] = num(socials[-1]["insults"])
        v["slights"] = num(socials[-1]["slights"])
        v["fights"] = num(socials[-1]["fights"])
    for line in lines:
        m = RAID_RE.match(line)
        if m:
            v["raids"] = num(m["raids"])
            v["raidDeaths"] = num(m["lost"])
            v["raidLargest"] = 0.0 if m["largest"] == "-" else num(m["largest"])
            run.complete = True
    in_timeline = False
    for line in lines:
        if line.startswith("### 1. era timeline"):
            in_timeline = True
            continue
        if in_timeline and line.startswith("### "):
            break
        m = ERA_ROW_RE.match(line) if in_timeline else None
        if m and m["day"] != "-" and m["era"] != "era":
            v["eraDay." + m["era"]] = num(m["day"])
    eras = [line for line in lines if line.startswith("> `became current`")]
    if eras:
        m = re.search(r"Current era at the end: (\w+)", eras[-1])
        if m:
            run.era = m.group(1)
    extras(run, lines)
    return run


RAID_ENTRY_RE = re.compile(r"d(?P<day>\d+) pts (?P<pts>[\d.]+) x(?P<x>\d+) pop (?P<pop>\d+) adapt [\d.]+ lost (?P<lost>\d+)")
BEDS_RE = re.compile(r"^\s*beds: .*; citizens (?P<cit>\d+), unhoused (?P<unhoused>\d+)")
WANDERERS_RE = re.compile(r"^raid summary: \d+ raids, (?P<w>\d+) wanderers joined")


def extras(run: Run, lines: list[str]) -> None:
    """Readings every arc log prints in prose but arc-result does not carry: wanderers who joined and the
    citizens without a house at each sample."""
    if not run.complete:
        return
    v = run.values
    for line in lines:
        m = WANDERERS_RE.match(line)
        if m:
            v["wanderers"] = num(m["w"])
    raids = [m for line in lines if line.lstrip().startswith("raids:") for m in RAID_ENTRY_RE.finditer(line)]
    if raids:
        pts = [num(m["pts"]) for m in raids]
        raiders = [num(m["x"]) for m in raids]
        town = [num(m["pop"]) for m in raids]
        lost = [num(m["lost"]) for m in raids]
        v["raidPointsMean"] = statistics.fmean(pts)
        v["raidersMean"] = statistics.fmean(raiders)
        v["raidTownMean"] = statistics.fmean(town)
        if sum(town):
            # Per head of the town the raid was sized against: is a raid bigger, or deadlier, for each person in
            # it, or only bigger because the town is?
            v["raidersPerHead"] = sum(raiders) / sum(town)
            v["raidPointsPerHead"] = sum(pts) / sum(town)
            v["raidLostPer100"] = 100 * sum(lost) / sum(town)
    unhoused = [num(m["unhoused"]) for m in (BEDS_RE.match(line) for line in lines) if m]
    if unhoused:
        v["unhousedMean"] = statistics.fmean(unhoused)
        v["unhousedMax"] = max(unhoused)
        v["unhousedShare"] = sum(1 for u in unhoused if u > 0) / len(unhoused)


# ---------------------------------------------------------------------------------------------------------------
# comparing two sets of runs
# ---------------------------------------------------------------------------------------------------------------

@dataclass
class Row:
    name: str
    before: list[float]
    after: list[float]

    def stats(self):
        b, a = self.before, self.after
        mb = statistics.fmean(b) if b else float("nan")
        ma = statistics.fmean(a) if a else float("nan")
        if len(b) < 2 or len(a) < 2:
            return mb, ma, ma - mb, float("nan"), "too few runs"
        vb, va = statistics.variance(b) / len(b), statistics.variance(a) / len(a)
        se = math.sqrt(vb + va)
        if se == 0:
            return mb, ma, ma - mb, 0.0, "same every run" if ma == mb else "signal"
        df = (vb + va) ** 2 / ((vb ** 2 / (len(b) - 1) if vb else 0) + (va ** 2 / (len(a) - 1) if va else 0))
        half = t95(df) * se
        verdict = "signal" if abs(ma - mb) > half else "noise"
        return mb, ma, ma - mb, half, verdict


def fmt(x: float) -> str:
    if x != x:
        return "-"
    if x == int(x):
        return f"{x:,.0f}"
    if abs(x) >= 100:
        return f"{x:,.0f}"
    if abs(x) >= 10:
        return f"{x:.1f}"
    return f"{x:.2f}"


def spread(xs: list[float]) -> str:
    return ", ".join(fmt(x) for x in xs) if xs else "-"


def compare(before: list[Run], after: list[Run], keys: list[str] | None = None) -> str:
    out = []
    setups = {r.setup for r in before + after if r.setup}
    if len(setups) > 1:
        out.append("**Warning: the runs were not set up alike** (" + " / ".join(sorted(setups)) + ").\n")
    days = {r.values.get("day") for r in before + after}
    if len(days) > 1:
        out.append("**Warning: the runs did not all reach the same day** ("
                   + ", ".join(fmt(d) for d in sorted(d for d in days if d is not None)) + "); an extinct town stops early.\n")
    incomplete = [r.path for r in before + after if not r.complete]
    if incomplete:
        out.append("**Warning: unfinished logs left out:** " + ", ".join(os.path.basename(p) for p in incomplete) + "\n")
    before = [r for r in before if r.complete]
    after = [r for r in after if r.complete]
    out.append(f"Runs pooled: before {len(before)}, after {len(after)}. Interval is the 95% Welch interval of the "
               "difference in means; **detects** is its half-width, the smallest difference these runs could tell "
               "from seed noise. `signal` means the difference is larger than that.\n")

    def col(runs: list[Run], key: str) -> list[float]:
        return [r.values.get(key, 0.0) for r in runs]

    if keys is None:
        present = set()
        for r in before + after:
            present.update(r.values)
        keys = ["deaths", "raids", "raidDeaths", "deathsPerRaid"]
        keys += sorted(k for k in present if k.startswith("deaths.")
                       and any(r.values.get(k, 0) for r in before + after))
        keys += sorted(k for k in present if k.startswith("killedBy."))
        keys += sorted(k for k in present if k.startswith("outlaw."))
        keys += sorted(k for k in present if k.startswith("peace."))
        fixed = ["pop", "popPeak", "births", "wanderers", "unhousedMean", "unhousedMax", "unhousedShare", "mood",
                 "moodMean", "moodMin", "foodStores", "foodStoresMin", "wealth", "raidLargest", "raidPointsMean",
                 "raidersMean", "raidTownMean", "raidersPerHead", "raidPointsPerHead", "raidLostPer100", "insults",
                 "slights", "fights"]
        # A reading some logs never recorded (births, from logs older than the arc-result line) would pool as a
        # row of zeros and read "same every run". Leave it out and say so instead.
        missing = [k for k in fixed if not all(k in r.values for r in before + after)]
        keys += [k for k in fixed if k not in missing]
        if missing:
            out.append("Not in every log, so left out: " + ", ".join(missing) + ".\n")
        keys += sorted((k for k in present if k.startswith("eraDay.")),
                       key=lambda k: statistics.fmean(r.values[k] for r in before + after if k in r.values))

    out.append("| reading | before mean (per run) | after mean (per run) | diff | detects | verdict |")
    out.append("| --- | --- | --- | --- | --- | --- |")
    for key in keys:
        if key == "deathsPerRaid":
            def rate(rs):
                return [r.values.get("raidDeaths", 0.0) / r.values["raids"] for r in rs if r.values.get("raids")]
            row = Row(key, rate(before), rate(after))
            pooled_b = sum(col(before, "raidDeaths")) / max(1.0, sum(col(before, "raids")))
            pooled_a = sum(col(after, "raidDeaths")) / max(1.0, sum(col(after, "raids")))
            label = f"raid deaths per raid (pooled {pooled_b:.2f} -> {pooled_a:.2f})"
        elif key.startswith("eraDay."):
            row = Row(key, [r.values[key] for r in before if key in r.values],
                      [r.values[key] for r in after if key in r.values])
            label = (f"{key[7:]} reached on day (in {len(row.before)}/{len(before)} before, "
                     f"{len(row.after)}/{len(after)} after)")
        else:
            row = Row(key, col(before, key), col(after, key))
            label = key
            if key == "deaths" or key.startswith("deaths.") or key.startswith("killedBy.") or key.startswith("outlaw.") or key.startswith("peace.") or key in ("raids", "raidDeaths", "insults", "fights", "births", "wanderers"):
                label += f" (total {fmt(sum(row.before))} -> {fmt(sum(row.after))})"
        mb, ma, diff, half, verdict = row.stats()
        rel = f" ({diff / mb * 100:+.0f}%)" if mb and mb == mb and diff == diff else ""
        out.append(f"| {label} | {fmt(mb)} ({spread(row.before)}) | {fmt(ma)} ({spread(row.after)}) | "
                   f"{fmt(diff)}{rel} | ±{fmt(half)} | {verdict} |")

    eras_b = sorted(r.era for r in before)
    eras_a = sorted(r.era for r in after)
    out.append("")
    out.append("Era at the end: before " + ", ".join(eras_b) + "; after " + ", ".join(eras_a) + ".")
    return "\n".join(out)


# ---------------------------------------------------------------------------------------------------------------
# running
# ---------------------------------------------------------------------------------------------------------------

def repo_root() -> str:
    here = os.path.dirname(os.path.abspath(__file__))
    return subprocess.check_output(["git", "-C", here, "rev-parse", "--show-toplevel"], text=True).strip()


def prepare(root: str, out: str, label: str, ref: str) -> str:
    tree = os.path.join(out, "wt-" + label)
    sha = subprocess.check_output(["git", "-C", root, "rev-parse", ref + "^{commit}"], text=True).strip()
    if os.path.isdir(tree):
        have = subprocess.check_output(["git", "-C", tree, "rev-parse", "HEAD"], text=True).strip()
        if have != sha:
            sys.exit(f"{tree} holds {have[:9]}, not {ref} ({sha[:9]}); remove it or use another --out")
    else:
        subprocess.check_call(["git", "-C", root, "worktree", "add", "--detach", "-q", tree, sha])
    print(f"building {label} = {ref} ({sha[:9]}) in {tree}", flush=True)
    subprocess.check_call(["dotnet", "build", "-c", "Release", BENCH_PROJECT, "-v", "q", "-nologo"], cwd=tree,
                          stdout=subprocess.DEVNULL)
    return tree


def finished(path: str) -> bool:
    return os.path.exists(path) and parse(path).complete


def run_one(tree: str, log: str, seed: int, days: int, extra: list[str]) -> tuple[str, float]:
    started = time.time()
    tmp = log + ".part"
    with open(tmp, "w", encoding="utf-8") as f:
        subprocess.call(["dotnet", BENCH_DLL] + DEFAULT_ARGS + extra + ["--days", str(days), "--seed", str(seed)],
                        cwd=tree, stdout=f, stderr=subprocess.STDOUT)
    os.replace(tmp, log)
    return log, time.time() - started


def cmd_run(args) -> int:
    if shutil.which("dotnet") is None:
        sys.exit("dotnet is not on PATH (CLAUDE.md, 'Build and test')")
    root = repo_root()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    seeds = [int(s) for s in args.seeds.split(",") if s]
    trees = {"before": prepare(root, out, "before", args.before), "after": prepare(root, out, "after", args.after)}
    jobs = []
    for seed in seeds:  # interleave the two arms, so a run stopped partway still leaves pairs behind
        for label in ("before", "after"):
            log = os.path.join(out, f"{label}-{seed}.txt")
            if finished(log):
                print(f"have {os.path.basename(log)}", flush=True)
            else:
                jobs.append((trees[label], log, seed))
    print(f"{len(jobs)} runs of {args.days} days, {args.jobs} at a time; logs in {out}", flush=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        futures = [pool.submit(run_one, tree, log, seed, args.days, args.bench_args) for tree, log, seed in jobs]
        for fut in concurrent.futures.as_completed(futures):
            log, seconds = fut.result()
            print(f"done {os.path.basename(log)} in {seconds / 60:.0f} min", flush=True)
    report = compare([parse(os.path.join(out, f"before-{s}.txt")) for s in seeds],
                     [parse(os.path.join(out, f"after-{s}.txt")) for s in seeds])
    header = f"## {args.before} -> {args.after}, seeds {args.seeds}, {args.days} days\n\n"
    with open(os.path.join(out, "report.md"), "w", encoding="utf-8") as f:
        f.write(header + report + "\n")
    print()
    print(header + report)
    return 0


def cmd_report(args) -> int:
    before = sorted(p for g in args.before for p in glob.glob(g))
    after = sorted(p for g in args.after for p in glob.glob(g))
    if not before or not after:
        sys.exit("no logs matched")
    print(compare([parse(p) for p in before], [parse(p) for p in after]))
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    run = sub.add_parser("run", help="build two commits, run every seed on each, report")
    run.add_argument("--before", required=True, help="git ref of the baseline")
    run.add_argument("--after", required=True, help="git ref of the change")
    run.add_argument("--seeds", default=DEFAULT_SEEDS, help=f"comma-separated, at least four (default {DEFAULT_SEEDS})")
    run.add_argument("--days", type=int, default=600)
    run.add_argument("--jobs", type=int, default=os.cpu_count() or 1, help="runs at once (default: one per core)")
    run.add_argument("--out", default="artifacts/compare", help="worktrees, logs and report.md (default artifacts/compare)")
    run.add_argument("bench_args", nargs="*", help="after --: extra bench arguments for both arms, e.g. -- --edicts auto")
    report = sub.add_parser("report", help="compare logs that already exist")
    report.add_argument("--before", nargs="+", required=True, help="log paths or globs")
    report.add_argument("--after", nargs="+", required=True, help="log paths or globs")
    args = parser.parse_args()
    if args.command == "run":
        if len([s for s in args.seeds.split(",") if s]) < 4:
            print("warning: fewer than four seeds cannot tell most changes from noise", file=sys.stderr)
        return cmd_run(args)
    return cmd_report(args)


if __name__ == "__main__":
    sys.exit(main())
