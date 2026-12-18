using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.AI;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Wells, town pumps and folds (works lane). A town far from open water digs a well in its street once it is a
    /// village; the well waters a short channel and puts buckets in reach of a fire; the pump replaces it in the
    /// industrial age. A town that keeps a herd fences a fold for it with a gate toward the door, and the herd lies
    /// down inside at rest. Pinned as behaviour (before and after the research, near or far, with a herd or none),
    /// never as the tuning figures.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WellAndFoldTests : ContentTestBase
    {
        public WellAndFoldTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static void Learn(string project) =>
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(project));

        private static Faction Player() => new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Home", "F_Home");

        private static Settlement Town(Faction? faction, int citizens, string name = "Dryhollow")
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, faction, name, 0);
            for (int i = 0; i < citizens; i++) settlement.AddCitizen(NewHuman("Citizen" + i));
            return settlement;
        }

        private static Thing Spawn(CoreMap map, ThingDef def, IntVec3 cell, Faction? faction = null, ThingDef? stuff = null)
        {
            Thing t = ThingMaker.MakeThing(def, stuff ?? (def.MadeFromStuff ? Def("BlocksGranite") : null));
            if (faction != null) t.SetFaction(faction);
            return GenSpawn.Spawn(t, cell, map);
        }

        private static List<Blueprint> Sites(CoreMap map, ThingDef def) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().Where(b => ReferenceEquals(b.EntityToBuild, def)).ToList();

        // ---- the well ----

        [Fact]
        public void The_well_waits_on_villages_and_the_pump_on_town_sanitation()
        {
            Assert.Contains(WellDefOf.Well.researchPrerequisites!, r => r.defName == "Villages");
            Assert.Contains(WellDefOf.WaterPump.researchPrerequisites!, r => r.defName == "UrbanSanitation");
            Assert.Same(WellDefOf.Well, WellWorks.NewestForm());
            Learn("UrbanSanitation");
            Assert.Same(WellDefOf.WaterPump, WellWorks.NewestForm());
            Assert.Equal(Traversability.PassThroughOnly, FenceDefOf.Fence.passability);
        }

        [Fact]
        public void A_town_wants_a_well_only_once_it_is_a_village_and_only_when_open_water_is_not_at_hand()
        {
            var dry = new CoreMap(80, 80, TerrainDefOf.Soil);
            Settlement town = Town(null, 6);
            Assert.Equal(0, WellWorks.WellsWanted(town, dry));
            Learn("Villages");
            Assert.True(WellWorks.WellsWanted(town, dry) >= 1);
            // A bigger town wants more of them, not fewer.
            Settlement city = Town(null, 6 + WellTuning.CitizensPerWell, "Bigwell");
            Assert.True(WellWorks.WellsWanted(city, dry) > WellWorks.WellsWanted(town, dry));

            // A town on a river draws from the river.
            var wet = new CoreMap(80, 80, TerrainDefOf.Soil);
            IntVec3 origin = TownSiting.Origin(wet);
            foreach (IntVec3 c in CellRect.CenteredOn(origin + new IntVec3(6, 0, 0), 2).Cells) wet.terrainGrid.SetTerrain(c, TerrainDefOf.WaterShallow);
            Assert.Equal(0, WellWorks.WellsWanted(town, wet));
        }

        [Fact]
        public void A_village_digs_its_well_in_the_street_and_digs_no_second_one_for_a_small_town()
        {
            Settlement town = Town(null, SettlementTuning.FoundingBandRange.min);
            town.AddStore(Def("WoodLog"), 40 * Def("WoodLog").stackLimit);
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            for (int i = 0; i < 10; i++)
            {
                Find.TickManager.DebugSetTicksGame(i * ConstructionInitiativeTuning.IntervalTicks);
                SettlementConstructionInitiative.TickSettlement(town, map);
            }
            SettlementCompound? compound = map.settlementCompound;
            Assert.NotNull(compound);
            Learn("Villages");

            Assert.Equal(1, WellWorks.Run(town, map));
            Blueprint well = Assert.Single(Sites(map, WellDefOf.Well));
            Assert.Equal(compound!.StreetZ, well.Position.z);
            // In the street, not in the compound's walls, its work yard or on a house plot.
            Assert.False(compound.Footprint.Contains(well.Position), "the well is dug inside the compound");
            Assert.False(compound.WorkYard.Contains(well.Position), "the well is dug in the work yard");
            Assert.DoesNotContain(compound.DwellingPlots(32, map.Size), p => p.Plot.Contains(well.Position));
            Assert.True(SettlementReach.CanReach(map, compound.DoorCell, well.Position + new IntVec3(0, 0, 1))
                || SettlementReach.CanReach(map, compound.DoorCell, well.Position + new IntVec3(0, 0, -1)), "nobody can reach the well");
            // One is enough for a founding band, and a second pass plans none.
            Assert.Equal(0, WellWorks.Run(town, map));
        }

        [Fact]
        public void The_pump_replaces_the_well_in_place_once_town_sanitation_is_known()
        {
            Faction home = Player();
            Settlement town = Town(home, 6);
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Learn("Villages");
            Thing well = Spawn(map, WellDefOf.Well, new IntVec3(30, 0, 30), home);
            Spawn(map, Def("Steel"), new IntVec3(10, 0, 10)).stackCount = Def("Steel").stackLimit;
            Spawn(map, Def("BlocksGranite"), new IntVec3(10, 0, 12)).stackCount = Def("BlocksGranite").stackLimit;
            Assert.Equal(0, WellWorks.Run(town, map));

            Learn("UrbanSanitation");
            Assert.Equal(1, WellWorks.Run(town, map));
            Blueprint pump = Assert.Single(Sites(map, WellDefOf.WaterPump));
            Assert.Same(well, GenConstruct.ThingToReplace(pump));
            // The pump is the same well: no second well is dug beside it, and no second pump is planned.
            Assert.Equal(0, WellWorks.Run(town, map));
        }

        [Fact]
        public void A_channel_beside_a_well_carries_water_a_short_way_and_one_beside_nothing_carries_none()
        {
            var map = new CoreMap(60, 60, TerrainDefOf.Sand);
            var wellCell = new IntVec3(10, 0, 30);
            var cells = new HashSet<int>();
            for (int i = 1; i <= IrrigationTuning.MaxRun; i++) cells.Add(map.cellIndices.CellToIndex(wellCell + new IntVec3(i, 0, 0)));
            Assert.Empty(IrrigationWorks.RunsFromWater(map, cells));

            Thing well = Spawn(map, WellDefOf.Well, wellCell);
            int fromWell = IrrigationWorks.RunsFromWater(map, cells).Count;
            Assert.True(fromWell > 0, "a channel beside a well carries nothing");
            Assert.True(fromWell < cells.Count, "a well waters a channel as far as a river does");

            // A pump lifts more than a bucket: its channel runs further.
            well.Destroy();
            Spawn(map, WellDefOf.WaterPump, wellCell, null, Def("Steel"));
            Assert.True(IrrigationWorks.RunsFromWater(map, cells).Count > fromWell);
        }

        [Fact]
        public void Water_is_to_hand_for_a_fire_near_a_well_and_not_far_from_one()
        {
            var map = new CoreMap(80, 80, TerrainDefOf.Soil);
            var near = new IntVec3(12, 0, 10);
            var far = new IntVec3(70, 0, 70);
            Assert.False(WellWater.ToHand(map, near));
            Spawn(map, WellDefOf.Well, new IntVec3(10, 0, 10));
            Assert.True(WellWater.ToHand(map, near));
            Assert.False(WellWater.ToHand(map, far));
        }

        [Fact]
        public void A_fire_beside_a_well_is_beaten_out_sooner_than_the_same_fire_with_no_water_to_hand()
        {
            int TicksToPutOut(bool well)
            {
                Find.TickManager = new TickManager();
                Rand.Current = new RandomStream(7);
                Pawn.ResetThingIdCounter();
                var map = new CoreMap(10, 10, TerrainDefOf.Soil);
                if (well) Spawn(map, WellDefOf.Well, new IntVec3(8, 0, 8));
                Pawn citizen = NewHuman("Firefighter");
                GenSpawn.Spawn(citizen, new IntVec3(0, 0, 0), map);
                var wallCell = new IntVec3(1, 0, 0);
                Spawn(map, Def("Wall"), wallCell, null, Def("WoodLog"));
                Assert.True(FireUtility.TryStartFireIn(wallCell, map, Fire.MaxFireSize));
                var fire = (Fire)FireUtility.AllFires(map).Single(f => f.Position == wallCell);
                for (int i = 0; i < 6000; i++)
                {
                    Find.TickManager.DoSingleTick();
                    if (!Find.TickManager.TickListFor(TickerType.Normal)!.Contains(citizen)) Find.TickManager.RegisterAllTickabilityFor(citizen);
                    if (fire.Destroyed) return i;
                }
                return int.MaxValue;
            }

            int dry = TicksToPutOut(false), wet = TicksToPutOut(true);
            Assert.True(wet < int.MaxValue && dry < int.MaxValue, "the fire never went out");
            Assert.True(wet < dry, $"water to hand did not help: {wet} vs {dry} ticks");
        }

        // ---- the fold ----

        private static List<Pawn> Herd(CoreMap map, Faction? faction, int count, IntVec3 at)
        {
            var herd = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                var animal = new Pawn(Husky, "Beast" + i);
                if (faction != null) animal.SetFaction(faction);
                GenSpawn.Spawn(animal, at + new IntVec3(i, 0, 0), map);
                herd.Add(animal);
            }
            return herd;
        }

        private static void FenceRing(CoreMap map, CellRect ring, IntVec3? gate)
        {
            foreach (IntVec3 c in ring.EdgeCells)
            {
                if (gate.HasValue && c == gate.Value) continue;
                Spawn(map, FenceDefOf.Fence, c, null, Def("WoodLog"));
            }
        }

        [Fact]
        public void A_ring_of_fence_with_a_gate_is_a_fold_and_a_straight_run_is_not()
        {
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            var ring = new CellRect(5, 5, 6, 5);
            FenceRing(map, ring, new IntVec3(7, 0, 5));
            for (int x = 20; x < 30; x++) Spawn(map, FenceDefOf.Fence, new IntVec3(x, 0, 20), null, Def("WoodLog"));

            CellRect fold = Assert.Single(FoldWorks.Folds(map));
            Assert.Equal(ring.ContractedBy(1), fold);
        }

        [Fact]
        public void A_town_with_no_herd_or_before_husbandry_fences_nothing()
        {
            Faction home = Player();
            Settlement town = Town(home, 6);
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Herd(map, home, 3, new IntVec3(10, 0, 10));
            Assert.Equal(0, FoldWorks.Run(town, map));
            Learn("AnimalHusbandry");
            var empty = new CoreMap(60, 60, TerrainDefOf.Soil);
            Herd(empty, null, 3, new IntVec3(10, 0, 10)); // wild beasts are nobody's herd
            Assert.Equal(0, FoldWorks.Run(town, empty));
            Assert.Empty(Sites(empty, FenceDefOf.Fence));
        }

        [Fact]
        public void A_town_that_keeps_a_herd_fences_a_fold_big_enough_for_it_with_one_gate_toward_its_door()
        {
            Faction home = Player();
            Settlement town = Town(home, 6);
            var map = new CoreMap(80, 80, TerrainDefOf.Soil);
            List<Pawn> herd = Herd(map, home, 6, new IntVec3(10, 0, 10));
            Learn("AnimalHusbandry");

            int placed = FoldWorks.Run(town, map);
            List<Blueprint> fence = Sites(map, FenceDefOf.Fence);
            Assert.Equal(placed, fence.Count);
            var cells = fence.Select(b => b.Position).ToList();
            CellRect ring = CellRect.FromLimits(cells.Min(c => c.x), cells.Min(c => c.z), cells.Max(c => c.x), cells.Max(c => c.z));
            // A closed ring less one gap.
            Assert.Equal(ring.EdgeCells.Count() - 1, fence.Count);
            Assert.True(ring.ContractedBy(1).Area >= FoldWorks.CellsWanted(herd), "the fold is too small for the herd");
            IntVec3 gap = ring.EdgeCells.Single(c => !cells.Contains(c));
            Assert.Equal(FoldWorks.GateCell(ring, TownSiting.Origin(map)), gap);
            // Not a corner: a gate hangs in a side.
            Assert.False((gap.x == ring.minX || gap.x == ring.maxX) && (gap.z == ring.minZ || gap.z == ring.maxZ));
            Assert.All(ring.Cells, c => Assert.True(map.areaManager.Home.TrueCount == 0 || map.areaManager.Home[c]));
            // While it goes up, no second fold is laid out.
            Assert.Equal(0, FoldWorks.Run(town, map));
        }

        [Fact]
        public void A_tame_beast_lies_down_inside_its_fold_and_a_wild_one_does_not()
        {
            Faction home = Player();
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            var ring = new CellRect(20, 20, 7, 7);
            FenceRing(map, ring, new IntVec3(23, 0, 20));
            Pawn tame = Herd(map, home, 1, new IntVec3(5, 0, 5)).Single();
            Pawn wild = Herd(map, null, 1, new IntVec3(5, 0, 8)).Single();

            IntVec3? cell = FoldWorks.RestCellFor(tame);
            Assert.True(cell.HasValue, "a tame beast found no place in its fold");
            Assert.True(ring.ContractedBy(1).Contains(cell!.Value));
            Assert.Null(FoldWorks.RestCellFor(wild));

            // Already inside, it lies where it stands.
            var inside = new IntVec3(22, 0, 23);
            tame.DeSpawn();
            GenSpawn.Spawn(tame, inside, map);
            Assert.Equal(inside, FoldWorks.RestCellFor(tame));
        }

        [Fact]
        public void A_well_a_pump_and_a_fold_round_trip_through_scribe()
        {
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            Spawn(map, WellDefOf.Well, new IntVec3(5, 0, 5));
            Spawn(map, WellDefOf.WaterPump, new IntVec3(30, 0, 5), null, Def("Steel"));
            FenceRing(map, new CellRect(10, 10, 6, 6), new IntVec3(12, 0, 10));
            List<CellRect> folds = FoldWorks.Folds(map);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(2, WellWater.SourcesOn(loaded).Count());
            Assert.Equal(folds, FoldWorks.Folds(loaded));
            Assert.True(WellWater.ToHand(loaded, new IntVec3(7, 0, 7)));
        }
    }
}
