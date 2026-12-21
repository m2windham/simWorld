using System;
using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Siting;

namespace SimWorld.AI
{
    /// <summary>The numbers <see cref="ProspectingInitiative"/> runs on. None is RimWorld's: RimWorld places every
    /// vein when the map is made and never another (a player who wants more ore buys it, or drills with a deep drill
    /// and a ground-penetrating scanner, neither of which this port has). Each is pinned by behaviour in the tests,
    /// not by its value.</summary>
    public static class ProspectingTuning
    {
        /// <summary>How often prospectors go out: every five days. Often enough that a town out of ore finds more
        /// within a season or two, rarely enough that a find is an occasion.</summary>
        public const int IntervalTicks = GenDate.TicksPerDay * 5;

        /// <summary>The chance of a find on one outing in hills the world map gives no ore at all. Hills with no
        /// recorded ore still hold some: the world's deposit layer is coarse, one magnitude per tile.</summary>
        public const float BaseChance = 0.15f;

        /// <summary>The chance added at the world's richest ore (<see cref="DepositDefOf.Ore"/> magnitude 1 on the
        /// tile or a neighbour, <see cref="SiteScorer.BestNearbyMagnitude"/>): ore country is found quickly, a
        /// clay plain slowly.</summary>
        public const float OreChance = 0.35f;

        /// <summary>A prospected seam is this share of the size map generation gives the same vein: the great
        /// deposits were there to be seen from the start, and what prospectors turn up later is smaller.</summary>
        public const float SeamScale = 0.5f;

        /// <summary>How many batches of an ore's smelting recipe the town holds (on the map and in the ledger)
        /// before it stops looking for more: below this, a town with no vein left is running out.</summary>
        public const int ReserveBatches = 5;
    }

    /// <summary>
    /// Prospecting: a town that knows how to smelt a metal and has no ore of it left in reach finds a new seam in its
    /// own hills (Doug's rule for the metal lane: "Trade, Discovery Mining, etc. Normal aspects of receiving metal").
    /// <para/>
    /// <b>Why.</b> Every vein on a map was placed when the map was made, and there it stopped. Measured on seed
    /// 40/201 (600 days, threats off): the map's one iron deposit, 37 cells and about 2,200 ore, was mined out by
    /// year two; nine ore was left, the bloomery's bill wanted twenty, and the town never smelted iron again. It
    /// reached the Medieval era and the Electricity research with no steel, so no generator, no power and no
    /// steel blade, and its population stalled below thirty-two. A real town in that position sends people into
    /// the hills to look.
    /// <para/>
    /// <b>Translated, not ported.</b> RimWorld has no such step (see <see cref="ProspectingTuning"/>). What is
    /// RimWorld's is everything after the find: the seam is an ordinary vein of the content's own
    /// <c>Mineable*</c> def, grown as map generation grows one (<c>GenStep_ScatterLumpsMineable</c>), and
    /// <see cref="MiningInitiative"/> designates it and tunnels to it as it would any other.
    /// <para/>
    /// <b>What is looked for.</b> The mined inputs of every metallurgy recipe the town has researched
    /// (<see cref="MaterialLadder.IsMetallurgy"/>, <see cref="Crafting.RecipeDef.AvailableNow"/>), so a town that
    /// has learned iron working looks for iron ore and a stone-age band looks for nothing. Only an ore with less
    /// than <see cref="ProspectingTuning.ReserveBatches"/> batches of it held or left in reach, and only when there is natural rock the
    /// town's miners can reach to find it in. One find per outing, the newest technique's ore first.
    /// <para/>
    /// Holds no state: what is in the hills is the map's veins, saved with the map, and the roll is seeded from the
    /// map, the tile and the tick, so it draws nothing from the shared stream and two identically seeded games find
    /// the same seam on the same day.
    /// </summary>
    public static class ProspectingInitiative
    {
        /// <summary>The chronicle's word for a find (<see cref="Director.MomentCurator.CategoryForFreeform"/>).</summary>
        public const string ChronicleCategory = "Prospecting";

        /// <summary>Days after a find is chronicled before the same find at the same town is chronicled again. A
        /// mining town opened new seams of the ore it already worked as a matter of course: the first find of iron in
        /// the hills was the town's news, the tenth went in the mine's books. Round 4 review: one 600-day run
        /// chronicled "found iron ore in the hills" 28 times. One year (UNSOURCED), pinned by a test on behaviour.</summary>
        public const int RetellDays = GenDate.DaysPerYear;

        /// <summary>Whether <paramref name="line"/> stands in the chronicle within the last <paramref name="days"/>
        /// (<see cref="int.MaxValue"/>: ever).</summary>
        private static bool ToldWithin(string line, int days)
        {
            Director.Storyteller? storyteller = Find.Storyteller;
            if (storyteller == null) return false;
            int since = days == int.MaxValue ? int.MinValue : Find.TickManager.TicksGame - days * GenDate.TicksPerDay;
            IReadOnlyList<Director.ChronicleEntry> chronicle = storyteller.Chronicle;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                Director.ChronicleEntry e = chronicle[i];
                if (e.tick < since) break;
                if (e.incidentDefName == line || e.targetLabel == line) return true;
            }
            return false;
        }

        public static void TickMap(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int tick = Find.TickManager.TicksGame;
            if (tick <= 0 || tick % ProspectingTuning.IntervalTicks != 0) return;
            Settlement? settlement = HuntingInitiative.SettlementFor(map);
            if (settlement == null) return;
            var rand = new RandomStream(MurmurHash.Combine(map.uniqueID, settlement.tile, tick));
            if (rand.Value >= FindChance(settlement)) return;
            TryProspect(settlement, map, rand);
        }

        /// <summary>The chance one outing finds a seam, from the world's ore around the settlement's tile.</summary>
        public static float FindChance(Settlement settlement)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            return ProspectingTuning.BaseChance + ProspectingTuning.OreChance * OreMagnitude(settlement.tile);
        }

        private static float OreMagnitude(int tile)
        {
            WorldGrid? grid = Find.World?.grid;
            if (grid == null || tile < 0 || tile >= grid.Tiles.Count) return 0f;
            return GenMath.Clamp(SiteScorer.BestNearbyMagnitude(grid, tile, DepositDefOf.Ore), 0f, 1f);
        }

        /// <summary>
        /// Looks for the first ore <see cref="OresSought"/> names and, where there is reachable natural rock, turns a
        /// seam of it into that ore's vein. Returns the vein def found, or null when nothing was sought or there was
        /// no rock to find it in.
        /// </summary>
        public static ThingDef? TryProspect(Settlement settlement, Map.Map map, RandomStream rand)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (rand == null) throw new ArgumentNullException(nameof(rand));

            Reach reach = ScanReach(map);
            if (reach.PlainRock.Count == 0) return null;
            List<ThingDef> sought = OresSought(settlement, map, reach);
            if (sought.Count == 0) return null;
            List<IntVec3> rock = reach.PlainRock;

            for (int i = 0; i < sought.Count; i++)
            {
                ThingDef? vein = VeinFor(sought[i]);
                if (vein == null) continue;
                IntVec3 seed = rock[rand.Range(0, rock.Count)];
                int cells = GrowSeam(map, rand, seed, vein);
                if (cells <= 0) continue;
                string ore = sought[i].label ?? sought[i].defName;
                string first = ChronicleCategory + ": " + settlement.name + "'s prospectors found " + ore + " in the hills.";
                string again = ChronicleCategory + ": " + settlement.name + "'s prospectors found a new seam of " + ore + " in the hills.";
                if (!ToldWithin(first, RetellDays) && !ToldWithin(again, RetellDays))
                {
                    // The first find of an ore is the town's news; a later one is a fresh seam once the old ran low,
                    // and says so (round 6 review, rusher seed 101: "found iron ore in the hills" seven times read as
                    // the same discovery made again and again).
                    bool before = ToldWithin(first, int.MaxValue) || ToldWithin(again, int.MaxValue);
                    Find.Storyteller?.RecordChronicle(before ? again : first);
                }
                return vein;
            }
            return null;
        }

        /// <summary>
        /// The ores the town looks for, newest technique first: each mined input of a researched metallurgy recipe
        /// of which the town holds, on the map and in the ledger, and could still dig from the veins in its miners'
        /// reach, less than <see cref="ProspectingTuning.ReserveBatches"/> batches. Measured: seed 40/201 ended its
        /// ten years with one cell of iron left in reach and eighteen ore on the ground, and a vein in reach is not
        /// a supply when one cell of it is left.
        /// </summary>
        public static List<ThingDef> OresSought(Settlement settlement, Map.Map map) => OresSought(settlement, map, ScanReach(map));

        private static List<ThingDef> OresSought(Settlement settlement, Map.Map map, Reach reach) =>
            OreShortfalls(settlement, map, reach, ProspectingTuning.ReserveBatches).ConvertAll(s => s.Ore);

        /// <summary>
        /// Each ore <see cref="OresSought"/> would name if the town wanted <paramref name="batches"/> batches of it
        /// in hand and in reach, with how many units it is short of that, in the same order. The trade that buys
        /// ore in (<see cref="Economy.MetalImport"/>) reads the same need with a caravan's load in place of the
        /// prospectors' reserve, so the two never disagree about which ore the town is out of.
        /// </summary>
        public static List<(ThingDef Ore, int Short)> OreShortfalls(Settlement settlement, Map.Map map, int batches) =>
            OreShortfalls(settlement, map, ScanReach(map), batches);

        private static List<(ThingDef Ore, int Short)> OreShortfalls(Settlement settlement, Map.Map map, Reach reach, int batches)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            var batch = new Dictionary<ThingDef, int>();
            var newest = new Dictionary<ThingDef, float>();
            IReadOnlyList<Crafting.RecipeDef> all = DefDatabase<Crafting.RecipeDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                Crafting.RecipeDef r = all[i];
                if (!MaterialLadder.IsMetallurgy(r) || !r.AvailableNow || r.ingredients == null) continue;
                float research = 0f;
                if (r.researchPrerequisites != null)
                {
                    for (int p = 0; p < r.researchPrerequisites.Count; p++) research = Math.Max(research, r.researchPrerequisites[p].baseCost);
                }
                for (int g = 0; g < r.ingredients.Count; g++)
                {
                    ThingDef? input = Guild.FixedDefOf(r.ingredients[g]);
                    if (input == null || VeinFor(input) == null) continue;
                    batch[input] = Math.Max(batch.TryGetValue(input, out int b) ? b : 0, (int)Math.Ceiling(r.ingredients[g].count));
                    newest[input] = Math.Max(newest.TryGetValue(input, out float n) ? n : 0f, research);
                }
            }

            var sought = new List<(ThingDef Ore, int Short)>();
            foreach (KeyValuePair<ThingDef, int> kv in batch)
            {
                ThingDef ore = kv.Key;
                float inReach = (reach.VeinCells.TryGetValue(ore, out int cells) ? cells : 0) * MiningInitiative.ExpectedYieldPerCell(ore);
                float held = MaterialLadder.OnMap(map, ore) + settlement.StoreCountOf(ore);
                int shortBy = (int)Math.Ceiling(kv.Value * batches - held - inReach);
                if (shortBy <= 0) continue;
                sought.Add((ore, shortBy));
            }
            sought.Sort((a, b) =>
            {
                int byResearch = newest[b.Ore].CompareTo(newest[a.Ore]);
                return byResearch != 0 ? byResearch : string.CompareOrdinal(a.Ore.defName, b.Ore.defName);
            });
            return sought;
        }

        /// <summary>The content's vein that yields <paramref name="ore"/> and that map generation scatters, or null.</summary>
        public static ThingDef? VeinFor(ThingDef ore)
        {
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                ThingDef d = all[i];
                if (d.mineable && d.mineableScatterCommonality > 0f && ReferenceEquals(d.mineableThing, ore)) return d;
            }
            return null;
        }

        /// <summary>Whether <paramref name="t"/> is plain natural rock: mineable, and no vein.</summary>
        private static bool IsPlainRock(Thing? t) => t != null && t.def.mineable && t.def.mineableScatterCommonality <= 0f;

        /// <summary>What the miners can reach: plain rock to find a seam in (in flood order) and the cells of each
        /// vein, by yield.</summary>
        private sealed class Reach
        {
            public readonly List<IntVec3> PlainRock = new List<IntVec3>();
            public readonly Dictionary<ThingDef, int> VeinCells = new Dictionary<ThingDef, int>();
        }

        /// <summary>
        /// The rock a miner can reach, the way <see cref="MaterialLadder.HasReachableVein"/> reads reach: a flood
        /// through mineable rock from every open face the settlement can walk to, in cardinal steps.
        /// </summary>
        private static Reach ScanReach(Map.Map map)
        {
            var reach = new Reach();
            List<IntVec3> found = reach.PlainRock;
            var seen = new HashSet<IntVec3>();
            var open = new Queue<IntVec3>();
            IntVec3? band = Building.SettlementReach.BandCell(map);
            IReadOnlyList<Thing> faces = MiningInitiative.FaceCandidates(map);
            for (int i = 0; i < faces.Count; i++)
            {
                Thing rock = faces[i];
                if (!rock.Spawned || !MiningInitiative.FaceReachable(map, rock.Position, band)) continue;
                if (seen.Add(rock.Position)) open.Enqueue(rock.Position);
            }
            while (open.Count > 0)
            {
                IntVec3 c = open.Dequeue();
                Thing? here = WorkGiver_Miner.FirstMineable(c, map);
                if (IsPlainRock(here))
                {
                    if (map.designationManager.DesignationAt(c, DesignationDefOf.Mine) == null) found.Add(c);
                }
                else if (here?.def.mineableThing is ThingDef yield)
                {
                    reach.VeinCells[yield] = (reach.VeinCells.TryGetValue(yield, out int n) ? n : 0) + 1;
                }
                for (int d = 0; d < GenAdj.CardinalDirections.Length; d++)
                {
                    IntVec3 next = c + GenAdj.CardinalDirections[d];
                    if (!GenGrid.InBounds(next, map) || WorkGiver_Miner.FirstMineable(next, map) == null || !seen.Add(next)) continue;
                    open.Enqueue(next);
                }
            }
            return reach;
        }

        /// <summary>
        /// Turns plain rock at and around <paramref name="seed"/> into <paramref name="vein"/>, to
        /// <see cref="ProspectingTuning.SeamScale"/> of the vein's map-generation lump size, through cardinal
        /// neighbours, never over another vein or a cell marked for mining. Returns the cells turned.
        /// </summary>
        internal static int GrowSeam(Map.Map map, RandomStream rand, IntVec3 seed, ThingDef vein)
        {
            IntRange size = vein.mineableScatterLumpSizeRange;
            int target = Math.Max(1, (int)Math.Round(rand.Range(new IntRange(Math.Max(1, size.min), Math.Max(1, size.max))) * ProspectingTuning.SeamScale));
            var frontier = new List<IntVec3> { seed };
            var tried = new HashSet<IntVec3> { seed };
            int grown = 0;
            while (grown < target && frontier.Count > 0)
            {
                int pick = rand.Range(0, frontier.Count);
                IntVec3 c = frontier[pick];
                frontier[pick] = frontier[frontier.Count - 1];
                frontier.RemoveAt(frontier.Count - 1);
                Thing? rock = map.edificeGrid[c];
                if (!IsPlainRock(rock) || map.designationManager.DesignationAt(c, DesignationDefOf.Mine) != null) continue;
                rock!.Destroy();
                GenSpawn.Spawn(ThingMaker.MakeThing(vein), c, map);
                grown++;
                for (int d = 0; d < GenAdj.CardinalDirections.Length; d++)
                {
                    IntVec3 nb = c + GenAdj.CardinalDirections[d];
                    if (GenGrid.InBounds(nb, map) && tried.Add(nb) && IsPlainRock(map.edificeGrid[nb])) frontier.Add(nb);
                }
            }
            return grown;
        }
    }
}
