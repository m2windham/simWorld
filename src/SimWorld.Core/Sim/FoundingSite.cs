using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Weather;

namespace SimWorld.Sim
{
    /// <summary>
    /// What a world offers a founding band: every land tile read the way <c>Game.PickStartingTile</c> reads it
    /// (site score times soil, whether the band can farm it, whether its summer is long enough, whether it keeps
    /// its distance from towns already there) together with the climate a player would read off it before
    /// settling: latitude, the mean of its coldest and warmest twelfth, and its growing period.
    /// </summary>
    public static class FoundingSite
    {
        /// <summary>One land tile, as a founding band would weigh it.</summary>
        public readonly struct Candidate
        {
            public Candidate(int tile, float score, bool farms, bool growsLongEnough, bool spaced, float clearance,
                float latitude, float coldestTwelfthC, float warmestTwelfthC, int growingTwelfths)
            {
                Tile = tile;
                Score = score;
                Farms = farms;
                GrowsLongEnough = growsLongEnough;
                Spaced = spaced;
                Clearance = clearance;
                Latitude = latitude;
                ColdestTwelfthC = coldestTwelfthC;
                WarmestTwelfthC = warmestTwelfthC;
                GrowingTwelfths = growingTwelfths;
            }

            public int Tile { get; }

            /// <summary><c>SiteScorer.Score</c> times <c>FoundingGround.SoilFactor</c>.</summary>
            public float Score { get; }

            /// <summary>Score above zero and ground a food crop can be sown in (<c>FoundingGround.CanFarm</c>).</summary>
            public bool Farms { get; }

            /// <summary>The growing period covers <see cref="Game.FoundingGrowingDaysNeeded"/>.</summary>
            public bool GrowsLongEnough { get; }

            /// <summary>No settlement already stands within the founding spacing.</summary>
            public bool Spaced { get; }

            /// <summary>Tiles to the nearest settlement already standing; <see cref="float.PositiveInfinity"/> on an empty world.</summary>
            public float Clearance { get; }

            public float Latitude { get; }
            public float ColdestTwelfthC { get; }
            public float WarmestTwelfthC { get; }
            public int GrowingTwelfths { get; }

            /// <summary>Its coldest twelfth averages below freezing: fields lie under frost for part of the year.</summary>
            public bool HasFrost => ColdestTwelfthC < 0f;

            /// <summary>Everything the founding band needs: farmland whose crop ripens before the cold.</summary>
            public bool Eligible => Farms && GrowsLongEnough;
        }

        /// <summary>Every land tile of <paramref name="world"/>, as <see cref="Candidate"/>s. <paramref name="ignoreTile"/>
        /// is left out of the spacing check (a bench reading a world whose player seat already stands).</summary>
        public static List<Candidate> Survey(SimWorld.World.World world, int ignoreTile = -1)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            SimWorld.World.WorldGrid grid = world.grid;
            SimWorld.World.Siting.SiteWeightDef weights = FoundingWeights();

            var taken = new List<int>();
            foreach (SimWorld.World.WorldObject obj in world.worldObjects)
            {
                if (obj is SimWorld.World.Settlement && obj.tile != ignoreTile) taken.Add(obj.tile);
            }
            int minDistance = SimWorld.World.Gen.WorldGenStep_Factions.MinSettlementDistance(grid.TilesCount);
            float growingDaysNeeded = Game.FoundingGrowingDaysNeeded();

            var result = new List<Candidate>();
            for (int i = 0; i < grid.TilesCount; i++)
            {
                if (grid.Tiles[i].WaterCovered) continue;
                float score = SimWorld.World.Siting.SiteScorer.Score(grid, i, weights) * SimWorld.World.Siting.FoundingGround.SoilFactor(grid, i);
                bool farms = score > 0f && SimWorld.World.Siting.FoundingGround.CanFarm(grid.Tiles[i]);
                float clearance = float.PositiveInfinity;
                for (int t = 0; t < taken.Count; t++)
                {
                    float d = grid.ApproxDistanceInTiles(i, taken[t]);
                    if (d < clearance) clearance = d;
                }
                bool spaced = clearance >= minDistance;

                MapClimate? climate = MapClimate.ForTile(world, i);
                float lat = 0f, cold = grid.Tiles[i].temperature, warm = grid.Tiles[i].temperature;
                int growing = GenDate.TwelfthsPerYear;
                bool grows = true;
                if (climate != null)
                {
                    lat = climate.latitude;
                    cold = float.PositiveInfinity;
                    warm = float.NegativeInfinity;
                    for (int m = 0; m < GenDate.TwelfthsPerYear; m++)
                    {
                        float t = TwelfthUtility.AverageTemperatureForTwelfth(climate, m);
                        if (t < cold) cold = t;
                        if (t > warm) warm = t;
                    }
                    growing = TwelfthUtility.GrowingTwelfths(climate);
                    grows = growing * GenDate.DaysPerTwelfth >= growingDaysNeeded;
                }
                result.Add(new Candidate(i, score, farms, grows, spaced, clearance, lat, cold, warm, growing));
            }
            return result;
        }

        /// <summary>The winter a site has, read from its coldest twelfth.</summary>
        public enum Winter
        {
            /// <summary>No frost: even the coldest twelfth's nights stay above freezing (the Nile, the Indus, the
            /// tropics).</summary>
            None,

            /// <summary>Frost on winter nights, but the coldest twelfth's days thaw it (Mesopotamia's uplands, the
            /// Yellow River, the Mediterranean, the highlands of Mexico and the Andes).</summary>
            Frost,

            /// <summary>A hard winter: the coldest twelfth averages below freezing, with snow, frozen ground and a
            /// season when nothing grows (northern China, Europe beyond the Alps, Köppen's D climates).</summary>
            Hard,
        }

        /// <summary>The winter of <paramref name="c"/>: <see cref="Winter.Hard"/> when its coldest twelfth averages
        /// below 0 °C, <see cref="Winter.Frost"/> when that twelfth's nights (its mean less the day/night swing,
        /// <see cref="TemperatureTuning.DailyTempVariationAmplitude"/>) fall below 0 °C.</summary>
        public static Winter WinterOf(in Candidate c) =>
            c.ColdestTwelfthC < 0f ? Winter.Hard
            : c.ColdestTwelfthC - TemperatureTuning.DailyTempVariationAmplitude < 0f ? Winter.Frost
            : Winter.None;

        /// <summary>How the founding seat is drawn (<see cref="Pick(SimWorld.World.World, RandomStream, Tuning)"/>).</summary>
        public sealed class Tuning
        {
            /// <summary>A belt counts only if its best open site scores at least this share of the world's best:
            /// the band does not leave a world of good land to settle on scrap.</summary>
            public float BeltFloorShareOfBest = 0.1f;

            /// <summary>The chance the seat is drawn from the land with frost when the world offers both belts.
            /// Of the places farming began on its own, about half knew frost.</summary>
            public float FrostBeltChance = 0.5f;

            /// <summary>How far each step of the world's overall temperature away from Normal moves
            /// <see cref="FrostBeltChance"/>: colder worlds found under frost more often, warmer ones less. A colder
            /// Earth puts more of its farmland under winter, but this world's cold land mostly fails the growing-season
            /// rule rather than becoming frosty farmland, so without this a Cold world founds under frost no more often
            /// than a Normal one (200 seeds each: 46% and 46%), only colder when it does.</summary>
            public float FrostBeltChancePerStep = 0.12f;

            /// <summary><see cref="FrostBeltChance"/> on a world of <paramref name="temperature"/>.</summary>
            public float FrostBeltChanceFor(SimWorld.World.OverallTemperature temperature)
            {
                int steps = (int)SimWorld.World.OverallTemperature.Normal - (int)temperature;
                return GenMath.Clamp(FrostBeltChance + steps * FrostBeltChancePerStep, 0.05f, 0.95f);
            }

            /// <summary>Within the drawn belt, sites at least this share of the belt's best are the choices, drawn
            /// in proportion to score: the band takes one of its homeland's best sites, not always the very best.</summary>
            public float ChoiceShareOfBeltBest = 0.6f;

            /// <summary>In the frost-free belt, the gap between the warmest and the coldest twelfth (°C) at or above
            /// which a site counts as fully seasonal (<see cref="SeasonFactor"/>). The Nile and the Indus swing about
            /// 14 °C between their coolest and hottest month; the everwet equator swings 2 to 7.</summary>
            public float FullSeasonSwingC = 14f;

            /// <summary>What an everwet, seasonless site keeps of its score in the frost-free belt: a band can still
            /// found there, but a land with a cool or dry season draws it first.</summary>
            public float SeasonlessShare = 0.2f;

            /// <summary>How much of its score a frost-free site keeps for its seasons: from <see cref="SeasonlessShare"/>
            /// with no swing up to 1 at <see cref="FullSeasonSwingC"/>.</summary>
            public float SeasonFactor(in Candidate c)
            {
                float swing = c.WarmestTwelfthC - c.ColdestTwelfthC;
                return SeasonlessShare + (1f - SeasonlessShare) * GenMath.Clamp01(swing / FullSeasonSwingC);
            }

            /// <summary>The shipped tuning.</summary>
            public static readonly Tuning Default = new Tuning();
        }

        /// <summary>
        /// The founding band's seat on <paramref name="world"/>, drawn with <paramref name="rand"/>.
        /// <para/>
        /// <b>First the hard rules</b>, as before: farmland (<see cref="Candidate.Farms"/>) whose crop ripens before
        /// the cold (<see cref="Candidate.GrowsLongEnough"/>), clear of the towns already standing
        /// (<see cref="Candidate.Spaced"/>). If every such site is crowded, the band still founds on farmland, in
        /// the widest gap between its neighbours, rather than on open ground where nothing grows: seed 102 on a
        /// cold populated world once founded on a tundra with a 4 °C summer because its farmland was all taken.
        /// <para/>
        /// <b>Then the winter.</b> The first farming towns did not all rise in the warmest place on Earth. Of the
        /// places farming began on its own, about half knew no frost (the Nile, the Indus, New Guinea, the Maya
        /// lowlands) and about half did (the uplands of the Fertile Crescent, the Yellow River near 35° N, the
        /// highlands of Mexico and the Andes, eastern North America), and the towns of the later ages spread to
        /// Europe from 40 to 55° N with hard winters. So the seat is drawn first by whether its winter brings frost
        /// (<see cref="Tuning.FrostBeltChance"/>, when the world offers good land both ways), then among the best
        /// sites of that belt in proportion to score. Taking the single best-scored site on the whole world, as this
        /// used to, put every Normal-world town in the tropics (40 seeds, not one with a frost), because warm land
        /// always scores a little higher on game and timber.
        /// <para/>
        /// <b>Then, in the frost-free belt, the seasons.</b> Even after the winter draw, 27 of 40 Normal seats lay
        /// within 15° of the equator (median 7.6°), most of them in rainforest. The frost-free places where farming
        /// began were seasonal ones: the Nile and the Indus near 25 to 30° with a cool season and a flood, the
        /// Sahel's summer rains, the Maya lowlands' dry season. Wild grasses that store their seed for a dry or cool
        /// season are what the first fields were sown from; the everwet equator grew tubers in shifting plots and
        /// its towns came late. So a frost-free site's score is weighed by how far its warmest and coldest twelfth
        /// lie apart (<see cref="Tuning.SeasonFactor"/>), and a seasonless site keeps only part of it.
        /// <para/>
        /// Our own rule (translation): RimWorld's player picks the tile. Pinned by behaviour, not by its shares.
        /// </summary>
        public static int Pick(SimWorld.World.World world, RandomStream rand, Tuning? tuning = null)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (rand == null) throw new ArgumentNullException(nameof(rand));
            return Pick(Survey(world), rand, tuning ?? Tuning.Default, world.info?.overallTemperature ?? SimWorld.World.OverallTemperature.Normal);
        }

        /// <summary><see cref="Pick(SimWorld.World.World, RandomStream, Tuning)"/> over a <see cref="Survey"/> already taken.</summary>
        public static int Pick(List<Candidate> survey, RandomStream rand, Tuning tuning,
            SimWorld.World.OverallTemperature temperature = SimWorld.World.OverallTemperature.Normal)
        {
            if (survey == null) throw new ArgumentNullException(nameof(survey));
            var open = new List<Candidate>();
            foreach (Candidate c in survey)
            {
                if (c.Eligible && c.Spaced) open.Add(c);
            }

            if (open.Count == 0)
            {
                // Every farmland site is crowded: the widest gap, then the better land.
                Candidate? roomiest = null;
                foreach (Candidate c in survey)
                {
                    if (!c.Eligible) continue;
                    if (roomiest == null || Roomier(c, roomiest.Value)) roomiest = c;
                }
                if (roomiest != null) return roomiest.Value.Tile;

                // No farmland whose crop ripens anywhere: the old order, the best habitable site, spaced if it can be.
                Candidate? best = null;
                foreach (Candidate c in survey)
                {
                    if (c.Score <= 0f && best != null) continue;
                    if (best == null || Outranks(c, best.Value)) best = c;
                }
                if (best != null) return best.Value.Tile;
                throw new InvalidOperationException("World generation produced no habitable tile to found a settlement on.");
            }

            float worldBest = open.Max(c => c.Score);
            float frostFreeBest = open.Where(c => WinterOf(c) == Winter.None).Select(c => c.Score).DefaultIfEmpty(-1f).Max();
            float frostBest = open.Where(c => WinterOf(c) != Winter.None).Select(c => c.Score).DefaultIfEmpty(-1f).Max();
            bool frostFreeCounts = frostFreeBest >= 0f && frostFreeBest >= tuning.BeltFloorShareOfBest * worldBest;
            bool frostCounts = frostBest >= 0f && frostBest >= tuning.BeltFloorShareOfBest * worldBest;
            // The world's best site always qualifies its own belt, so at least one counts. One draw either way, so a
            // world offering one belt spends the same draw as one offering both.
            bool frostRoll = rand.Value < tuning.FrostBeltChanceFor(temperature);
            bool frostBelt = frostCounts && (!frostFreeCounts || frostRoll);

            List<Candidate> inBelt = open.Where(c => (WinterOf(c) != Winter.None) == frostBelt).ToList();
            // In the frost-free belt the seasons weigh as well as the land: see the remarks on this method.
            Func<Candidate, float> weigh = frostBelt
                ? (Candidate c) => Math.Max(c.Score, 0f)
                : (Candidate c) => Math.Max(c.Score, 0f) * tuning.SeasonFactor(c);
            float top = inBelt.Max(weigh);
            List<Candidate> choices = inBelt.Where(c => weigh(c) >= tuning.ChoiceShareOfBeltBest * top).ToList();
            float total = choices.Sum(weigh);
            if (total <= 0f) return choices[0].Tile;
            float roll = rand.Value * total;
            foreach (Candidate c in choices)
            {
                roll -= weigh(c);
                if (roll < 0f) return c.Tile;
            }
            return choices[choices.Count - 1].Tile;
        }

        private static bool Roomier(in Candidate a, in Candidate b)
        {
            float ra = (float)Math.Floor(a.Clearance), rb = (float)Math.Floor(b.Clearance);
            return ra != rb ? ra > rb : a.Score > b.Score;
        }

        private static bool Outranks(in Candidate a, in Candidate b)
        {
            bool aOk = a.Score > 0f, bOk = b.Score > 0f;
            if (aOk != bOk) return aOk;
            if (a.Farms != b.Farms) return a.Farms;
            if (a.Spaced != b.Spaced) return a.Spaced;
            return a.Score > b.Score;
        }

        /// <summary>The founding era's site weights: the earliest era that has any.</summary>
        internal static SimWorld.World.Siting.SiteWeightDef FoundingWeights() =>
            DefDatabase<SimWorld.World.Siting.SiteWeightDef>.AllDefsListForReading
                .OrderBy(w => w.era?.order ?? int.MaxValue)
                .First();
    }
}
