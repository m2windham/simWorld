using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A town that knows a metal and has run out of its ore finds a new seam in its hills
    /// (<see cref="ProspectingInitiative"/>). Measured: seed 40/201 mined its one iron deposit out by year two and
    /// smelted no iron, and so made no steel and raised no generator, for the eight years after.
    /// </summary>
    public class ProspectingInitiativeTests : ContentTestBase
    {
        public ProspectingInitiativeTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef IronOre => Def("IronOre");

        private static ThingDef IronVein => Def("MineableSteel");

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        private static Settlement Town() => new Settlement(WorldObjectDefOf.Settlement, 0, null, "Hilltown", 0);

        /// <summary>A 12x12 block of plain limestone in a 40x40 field: open faces all round, rock behind them.</summary>
        private static CoreMap Hills()
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            for (int z = 14; z < 26; z++)
            {
                for (int x = 14; x < 26; x++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("Limestone")), new IntVec3(x, 0, z), map);
            }
            return map;
        }

        private static List<IntVec3> CellsOf(CoreMap map, ThingDef def) =>
            map.listerThings.ThingsOfDef(def).Where(t => t.Spawned).Select(t => t.Position).OrderBy(c => c.x).ThenBy(c => c.z).ToList();

        private static int RockCells(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Building).Count(t => t.Spawned && t.def.mineable);

        [Fact]
        public void A_town_looks_only_for_the_ores_of_metals_it_has_learned()
        {
            CoreMap map = Hills();
            Settlement town = Town();
            Assert.Empty(ProspectingInitiative.OresSought(town, map));

            Learn("Iron");
            Assert.Contains(IronOre, ProspectingInitiative.OresSought(town, map));
            Assert.DoesNotContain(Def("Tin"), ProspectingInitiative.OresSought(town, map));

            // A newer technique's ore is looked for first.
            Learn("Copper");
            List<ThingDef> sought = ProspectingInitiative.OresSought(town, map);
            Assert.Contains(Def("CopperOre"), sought);
            Assert.True(sought.IndexOf(IronOre) < sought.IndexOf(Def("CopperOre")), string.Join(",", sought.Select(d => d.defName)));
        }

        [Fact]
        public void Ore_held_or_left_in_reach_is_enough_and_one_cell_of_a_vein_is_not()
        {
            CoreMap map = Hills();
            Settlement town = Town();
            Learn("Iron");

            // One cell of iron at an open face: a vein in reach, but sixty ore is not five bloomery loads.
            Thing face = map.edificeGrid[new IntVec3(14, 0, 20)]!;
            face.Destroy();
            GenSpawn.Spawn(ThingMaker.MakeThing(IronVein), new IntVec3(14, 0, 20), map);
            Assert.True(MaterialLadder.HasReachableVein(map, IronOre));
            Assert.Contains(IronOre, ProspectingInitiative.OresSought(town, map));

            // Plenty in the ledger: nobody goes looking.
            town.AddStore(IronOre, 500);
            Assert.DoesNotContain(IronOre, ProspectingInitiative.OresSought(town, map));
            town.AddStore(IronOre, -500);

            // A whole row of iron in reach: nobody goes looking either.
            for (int z = 14; z < 26; z++)
            {
                var c = new IntVec3(15, 0, z);
                map.edificeGrid[c]!.Destroy();
                GenSpawn.Spawn(ThingMaker.MakeThing(IronVein), c, map);
            }
            Assert.DoesNotContain(IronOre, ProspectingInitiative.OresSought(town, map));
        }

        [Fact]
        public void A_find_turns_plain_rock_into_a_seam_the_miners_can_reach()
        {
            CoreMap map = Hills();
            Settlement town = Town();
            Learn("Iron");
            int rockBefore = RockCells(map);
            var storyteller = new global::SimWorld.Director.Storyteller();
            Find.Storyteller = storyteller;

            ThingDef? found = ProspectingInitiative.TryProspect(town, map, new RandomStream(7));

            Assert.Same(IronVein, found);
            List<IntVec3> seam = CellsOf(map, IronVein);
            IntRange lump = IronVein.mineableScatterLumpSizeRange;
            Assert.InRange(seam.Count, 1, lump.max);
            Assert.True(seam.Count < lump.min, "a prospected seam is smaller than the deposits the map started with: " + seam.Count);
            Assert.Equal(rockBefore, RockCells(map));   // rock turned to ore, none added or taken away
            Assert.All(seam, c => Assert.InRange(c.x, 14, 25));
            Assert.True(MaterialLadder.HasReachableVein(map, IronOre));
            Assert.Contains(storyteller.Chronicle, e => MomentCurator().Invoke(e.incidentDefName) == ProspectingInitiative.ChronicleCategory);

            // Found, it is no longer looked for.
            Assert.DoesNotContain(IronOre, ProspectingInitiative.OresSought(town, map));
            Assert.Null(ProspectingInitiative.TryProspect(town, map, new RandomStream(8)));
        }

        [Fact]
        public void A_find_of_the_same_ore_is_chronicled_once_a_year_and_the_seam_is_still_found()
        {
            // Round 4 review: one 600-day run chronicled "found iron ore in the hills" 28 times.
            CoreMap map = Hills();
            Settlement town = Town();
            Learn("Iron");
            var storyteller = new global::SimWorld.Director.Storyteller();
            Find.Storyteller = storyteller;
            int Told() => storyteller.Chronicle.Count(e => e.incidentDefName.StartsWith(ProspectingInitiative.ChronicleCategory, System.StringComparison.Ordinal));
            void MineOut()
            {
                foreach (Thing t in map.listerThings.ThingsOfDef(IronVein).Where(t => t.Spawned).ToList()) t.Destroy();
            }

            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay);
            Assert.Same(IronVein, ProspectingInitiative.TryProspect(town, map, new RandomStream(7)));
            Assert.Equal(1, Told());

            MineOut();
            Find.TickManager.DebugSetTicksGame(20 * GenDate.TicksPerDay);
            Assert.Same(IronVein, ProspectingInitiative.TryProspect(town, map, new RandomStream(9)));
            Assert.Equal(1, Told());

            MineOut();
            Find.TickManager.DebugSetTicksGame((2 + ProspectingInitiative.RetellDays) * GenDate.TicksPerDay);
            Assert.Same(IronVein, ProspectingInitiative.TryProspect(town, map, new RandomStream(11)));
            Assert.Equal(2, Told());
            // The second telling is a new seam, not the first discovery made again (round 6 review, rusher seed 101).
            Assert.Contains(storyteller.Chronicle, e => e.incidentDefName.Contains("found a new seam of iron ore"));
            Assert.Single(storyteller.Chronicle, e => e.incidentDefName.EndsWith("found iron ore in the hills.", System.StringComparison.Ordinal));
        }

        private static System.Func<string, string> MomentCurator() => global::SimWorld.Director.MomentCurator.CategoryForFreeform;

        [Fact]
        public void Nothing_is_found_where_there_is_no_rock_to_find_it_in()
        {
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil);
            Settlement town = Town();
            Learn("Iron");

            Assert.Null(ProspectingInitiative.TryProspect(town, map, new RandomStream(7)));
            Assert.Empty(CellsOf(map, IronVein));
        }

        [Fact]
        public void A_town_that_knows_no_metal_finds_nothing_and_changes_nothing()
        {
            CoreMap map = Hills();
            int rockBefore = RockCells(map);

            Assert.Null(ProspectingInitiative.TryProspect(Town(), map, new RandomStream(7)));
            Assert.Equal(rockBefore, map.listerThings.ThingsOfDef(Def("Limestone")).Count);
        }

        [Fact]
        public void The_same_seed_finds_the_same_seam()
        {
            Learn("Iron");
            CoreMap a = Hills(), b = Hills();
            ProspectingInitiative.TryProspect(Town(), a, new RandomStream(42));
            ProspectingInitiative.TryProspect(Town(), b, new RandomStream(42));

            Assert.NotEmpty(CellsOf(a, IronVein));
            Assert.Equal(CellsOf(a, IronVein), CellsOf(b, IronVein));
        }

        [Fact]
        public void Ore_country_is_prospected_faster_than_a_plain_but_never_for_certain()
        {
            Settlement town = Town();
            float chance = ProspectingInitiative.FindChance(town);
            Assert.InRange(chance, 0.01f, 0.99f);
            Assert.True(ProspectingTuning.BaseChance + ProspectingTuning.OreChance < 1f);
            Assert.True(ProspectingTuning.OreChance > 0f);
        }

        [Fact]
        public void Scribe_round_trip_keeps_a_found_seam()
        {
            CoreMap map = Hills();
            Learn("Iron");
            ProspectingInitiative.TryProspect(Town(), map, new RandomStream(3));
            List<IntVec3> seam = CellsOf(map, IronVein);
            Assert.NotEmpty(seam);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(seam, CellsOf(loaded, IronVein));
            Assert.DoesNotContain(IronOre, ProspectingInitiative.OresSought(Town(), loaded));
        }
    }
}
