using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimWorld.Scenario;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Where the founding band settles, over many seeds: the seat's latitude, biome, the mean of its coldest and
    /// warmest twelfth, its growing period, and whether its winter brings frost. Founds exactly as --suite arc does
    /// (TribalStart, subdivision 3 unless --subdivisions names one, the --solo world, a band of 20, --temperature) and ticks nothing, so a seed costs
    /// only its world generation. Seeds are --seeds, or 1 to 40 by default.
    /// <para/>
    /// Also reads the rest of the world the band could have chosen (<see cref="FoundingSite.Survey"/>): how many
    /// tiles were open (eligible and spaced), how many of those have frost, and how many of the good ones (score at least half the best) have frost, so
    /// a run can tell "the world has no cold farmland" from "the picker never takes it".
    /// </summary>
    internal static class FoundingSuite
    {
        /// <summary>The coldest twelfth's nights fall below freezing: its mean less the day/night swing.</summary>
        private static bool FrostNights(in FoundingSite.Candidate c) =>
            c.ColdestTwelfthC - SimWorld.Weather.TemperatureTuning.DailyTempVariationAmplitude < 0f;

        public static void Run(BenchOptions opt)
        {
            int[] seeds = opt.Seeds.Length > 0 ? opt.Seeds : Enumerable.Range(1, 40).ToArray();
            Report.Heading("Founding sites — " + Report.Int(seeds.Length) + " seeds, temperature " + opt.Temperature
                + ", " + (opt.Solo ? "solo" : "populated") + " world");

            var rows = new List<string[]>();
            int frost = 0, frostNights = 0, ineligible = 0;
            var bands = new int[4];
            var lats = new List<double>();
            // The world's offer by |latitude| band, summed over every seed: land, farms, grows long enough,
            // eligible, eligible with frost, eligible and spaced, and the summed score share of the eligible.
            var offer = new double[6, 7];
            foreach (int seed in seeds)
            {
                Bootstrap.ResetSim(seed);
                Game game = Game.NewGame(
                    ScenarioDefOf.TribalStart.scenario,
                    seed.ToString(CultureInfo.InvariantCulture),
                    temperature: opt.Temperature,
                    subdivisionOverride: opt.Subdivisions[0],
                    soloStart: opt.Solo,
                    bandSize: 20);
                int seat = game.CivilizationTarget.Tile;
                List<FoundingSite.Candidate> all = FoundingSite.Survey(game.World!, ignoreTile: seat);
                FoundingSite.Candidate c = all.First(x => x.Tile == seat);
                List<FoundingSite.Candidate> open = all.Where(x => x.Eligible && x.Spaced).ToList();
                float best = open.Count > 0 ? open.Max(x => x.Score) : 0f;
                List<FoundingSite.Candidate> good = open.Where(x => x.Score >= 0.5f * best).ToList();
                int goodFrost = good.Count(x => x.HasFrost);
                float bestAny = all.Where(x => x.Eligible).Select(x => x.Score).DefaultIfEmpty(0f).Max();
                foreach (FoundingSite.Candidate x in all)
                {
                    int b = Math.Min(5, (int)(Math.Abs(x.Latitude) / 15f));
                    offer[b, 0]++;
                    if (x.Farms) offer[b, 1]++;
                    if (x.GrowsLongEnough) offer[b, 2]++;
                    if (!x.Eligible) continue;
                    offer[b, 3]++;
                    if (x.HasFrost) offer[b, 4]++;
                    if (x.Spaced) offer[b, 5]++;
                    offer[b, 6] += bestAny > 0f ? x.Score / bestAny : 0f;
                }

                if (c.HasFrost) frost++;
                if (FrostNights(c)) frostNights++;
                if (!c.Eligible) ineligible++;
                float absLat = Math.Abs(c.Latitude);
                bands[absLat < 15f ? 0 : absLat < 30f ? 1 : absLat < 45f ? 2 : 3]++;
                lats.Add(absLat);

                rows.Add(new[]
                {
                    seed.ToString(CultureInfo.InvariantCulture),
                    Report.Num(c.Latitude, 1),
                    game.World!.grid.Tiles[seat].biome?.defName ?? "-",
                    Report.Num(game.World!.grid.Tiles[seat].temperature, 1),
                    Report.Num(c.ColdestTwelfthC, 1),
                    Report.Num(c.WarmestTwelfthC, 1),
                    Report.Int(c.GrowingTwelfths * GenDate.DaysPerTwelfth),
                    FoundingSite.WinterOf(c).ToString(),
                    (c.Eligible ? "" : "NOT ELIGIBLE ") + Report.Num(best > 0f ? c.Score / best : 0f, 2),
                    Report.Num(best > 0f ? open.Where(x => x.ColdestTwelfthC < 7f).Select(x => x.Score).DefaultIfEmpty(0f).Max() / best : 0f, 2) + " / "
                    + Report.Num(best > 0f ? open.Where(x => x.HasFrost).Select(x => x.Score).DefaultIfEmpty(0f).Max() / best : 0f, 2),
                    Report.Int(open.Count) + " / " + Report.Int(open.Count(x => x.HasFrost)) + " / " + Report.Int(good.Count) + " / " + Report.Int(goodFrost),
                });
            }

            Report.Table(new[]
            {
                "seed", "latitude", "biome", "annual C", "coldest twelfth C", "warmest twelfth C", "growing days",
                "winter", "score / best", "best frost-night / hard-frost open site vs best", "open / open with frost / good / good with frost",
            }, rows);

            var offerRows = new List<string[]>();
            for (int b = 0; b < 6; b++)
            {
                offerRows.Add(new[]
                {
                    (b * 15).ToString(CultureInfo.InvariantCulture) + "-" + (b == 5 ? "90" : ((b + 1) * 15).ToString(CultureInfo.InvariantCulture)),
                    Report.Int((int)offer[b, 0]), Report.Int((int)offer[b, 1]), Report.Int((int)offer[b, 2]),
                    Report.Int((int)offer[b, 3]), Report.Int((int)offer[b, 4]), Report.Int((int)offer[b, 5]),
                    Report.Num(offer[b, 3] > 0 ? offer[b, 6] / offer[b, 3] : 0, 2),
                });
            }
            Report.SubHeading("What the worlds offered, by |latitude|, summed over all seeds");
            Report.Table(new[] { "|lat|", "land", "farms", "grows long enough", "eligible", "eligible with frost", "eligible and spaced", "mean score / best" }, offerRows);

            lats.Sort();
            Report.Note("Seats with a hard winter (coldest twelfth below 0 C): " + Report.Int(frost) + " of " + Report.Int(seeds.Length)
                + ". With frost nights (coldest twelfth's nights below 0 C): " + Report.Int(frostNights)
                + ". Not on farmland whose crop ripens: " + Report.Int(ineligible) + ". By |latitude|: 0-15 " + Report.Int(bands[0]) + ", 15-30 " + Report.Int(bands[1]) + ", 30-45 "
                + Report.Int(bands[2]) + ", 45+ " + Report.Int(bands[3]) + ". Median |latitude| "
                + Report.Num(lats[lats.Count / 2], 1) + ".");
        }
    }
}
