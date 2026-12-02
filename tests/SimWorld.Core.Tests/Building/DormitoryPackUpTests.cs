using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Backlog item 10: the founders' camp is packed up as families move into houses (<see cref="DormitoryPackUp"/>).
    /// Pinned as what is left standing against who still needs it, not as a schedule.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DormitoryPackUpTests : ContentTestBase
    {
        public DormitoryPackUpTests(CoreContentFixture content) : base(content)
        {
        }

        private static Settlement Band(int couples, int singles = 0)
        {
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("WindbreakShelters"));
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Village", 0);
            for (int i = 0; i < couples; i++)
            {
                Pawn a = NewHuman("A" + i), b = NewHuman("B" + i);
                settlement.AddCitizen(a);
                settlement.AddCitizen(b);
                Find.FamilyManager.FoundHousehold(a, b, 0);
            }
            for (int i = 0; i < singles; i++) settlement.AddCitizen(NewHuman("S" + i));
            return settlement;
        }

        private static void Pass(Settlement settlement, CoreMap map, int pass)
        {
            Find.TickManager.DebugSetTicksGame(pass * ConstructionInitiativeTuning.IntervalTicks);
            SettlementConstructionInitiative.TickSettlement(settlement, map);
        }

        /// <summary>Builds whatever is planned and takes down whatever is marked to come down, as the town's hands
        /// would.</summary>
        private static void Work(CoreMap map)
        {
            Pawn builder = NewHuman("Builder");
            foreach (Blueprint bp in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                bp.ReplaceWithFrame().CompleteConstruction(builder);
            foreach (Thing bed in map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed).ToList())
                if (Marked(map, bed)) bed.Destroy();
        }

        private static void Settle(Settlement settlement, CoreMap map, int from)
        {
            for (int pass = from; pass < from + 400; pass++)
            {
                Pass(settlement, map, pass);
                Work(map);
            }
        }

        private static bool Marked(CoreMap map, Thing bed) =>
            map.designationManager.DesignationOn(bed, PlayerDesignationDefOf.Deconstruct) != null;

        private static List<Thing> DormitoryBeds(CoreMap map) =>
            map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed).Where(b => DwellingUtility.DwellingAt(map, b.Position) == null).ToList();

        private static int Unhoused(Settlement settlement, CoreMap map) =>
            settlement.Citizens.Count - DwellingUtility.HousedCitizens(settlement, map);

        [Fact]
        public void Once_every_family_has_a_house_the_camp_keeps_only_the_spare_places()
        {
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            Settlement settlement = Band(couples: 10, singles: 1);
            Settle(settlement, map, 0);

            Assert.Equal(1, Unhoused(settlement, map));
            Assert.Equal(1 + DormitoryPackUp.SpareBeds, DormitoryBeds(map).Count);
            // What is left is a camp inside the compound, not beds scattered outside it.
            Assert.All(DormitoryBeds(map), b => Assert.True(map.settlementCompound!.Interior.Contains(b.Position)));

            // Packed up, it stays packed up: no bed is planned again for nobody.
            Settle(settlement, map, 400);
            Assert.Equal(1 + DormitoryPackUp.SpareBeds, DormitoryBeds(map).Count);
            Assert.DoesNotContain(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>(),
                bp => ReferenceEquals(bp.EntityToBuild, ConstructionThingDefOf.Bed) && DwellingUtility.DwellingAt(map, bp.Position) == null);
        }

        [Fact]
        public void Newcomers_with_no_house_get_beds_again_and_a_marked_bed_is_unmarked_before_one_is_built()
        {
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            Settlement settlement = Band(couples: 10);
            for (int pass = 0; pass < 400; pass++)
            {
                Pass(settlement, map, pass);
                Pawn builder = NewHuman("Builder");
                foreach (Blueprint bp in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                    bp.ReplaceWithFrame().CompleteConstruction(builder);
            }
            Assert.Equal(0, Unhoused(settlement, map));
            int marked = DormitoryBeds(map).Count(b => Marked(map, b));
            Assert.Equal(DormitoryBeds(map).Count - DormitoryPackUp.SpareBeds, marked);
            Assert.True(marked >= 5, "the comparison is empty: only " + marked + " beds were marked");

            // Five loners join before the camp is taken down: five beds are unmarked, none built.
            int standing = DormitoryBeds(map).Count;
            for (int i = 0; i < 5; i++) settlement.AddCitizen(NewHuman("Newcomer" + i));
            Pass(settlement, map, 400);
            Assert.Equal(standing, DormitoryBeds(map).Count);
            Assert.Equal(5 + DormitoryPackUp.SpareBeds, DormitoryBeds(map).Count(b => !Marked(map, b)));
            Assert.DoesNotContain(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>(),
                bp => ReferenceEquals(bp.EntityToBuild, ConstructionThingDefOf.Bed) && DwellingUtility.DwellingAt(map, bp.Position) == null);
        }

        [Fact]
        public void The_camp_is_not_struck_while_a_family_still_waits_for_its_house()
        {
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            Settlement settlement = Band(couples: 10);
            for (int pass = 0; pass < 400; pass++)
            {
                Pass(settlement, map, pass);
                Pawn builder = NewHuman("Builder");
                foreach (Blueprint bp in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                    bp.ReplaceWithFrame().CompleteConstruction(builder);
            }
            foreach (Thing bed in DormitoryBeds(map))
                if (map.designationManager.DesignationOn(bed, PlayerDesignationDefOf.Deconstruct) is Designation d) map.designationManager.RemoveDesignation(d);

            // A new couple sets up house and has none yet: they sleep in the camp, and it stands around them.
            Pawn x = NewHuman("X"), y = NewHuman("Y");
            settlement.AddCitizen(x);
            settlement.AddCitizen(y);
            Find.FamilyManager.FoundHousehold(x, y, 0);
            Assert.Equal(2, Unhoused(settlement, map));
            Assert.Equal(0, DormitoryPackUp.Tick(settlement, map));

            // Their house goes up: now the camp is packed up to the spare places.
            for (int pass = 400; pass < 800; pass++)
            {
                Pass(settlement, map, pass);
                Pawn builder = NewHuman("Builder");
                foreach (Blueprint bp in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                    bp.ReplaceWithFrame().CompleteConstruction(builder);
            }
            Assert.Equal(0, Unhoused(settlement, map));
            Assert.Equal(DormitoryPackUp.SpareBeds, DormitoryBeds(map).Count(b => !Marked(map, b)));
        }

        [Fact]
        public void A_bed_somebody_lies_in_is_not_taken_from_under_them()
        {
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            Settlement settlement = Band(couples: 10);
            for (int pass = 0; pass < 400; pass++)
            {
                Pass(settlement, map, pass);
                Pawn builder = NewHuman("Builder");
                foreach (Blueprint bp in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                    bp.ReplaceWithFrame().CompleteConstruction(builder);
            }
            Assert.Equal(0, Unhoused(settlement, map));
            List<Thing> beds = DormitoryBeds(map);
            Assert.True(beds.Count > DormitoryPackUp.SpareBeds + 2, "the comparison is empty: " + beds.Count + " dormitory beds");
            foreach (Thing bed in beds)
                if (map.designationManager.DesignationOn(bed, PlayerDesignationDefOf.Deconstruct) is Designation d) map.designationManager.RemoveDesignation(d);

            // Somebody naps in every dormitory bed but two: only those two can be marked.
            foreach (Thing bed in beds.Skip(2)) GenSpawn.Spawn(NewHuman("Napper"), bed.GetSleepingSlotPos(), map);
            Assert.Equal(2, DormitoryPackUp.Tick(settlement, map));
            Assert.All(beds.Take(2), b => Assert.True(Marked(map, b)));
            Assert.DoesNotContain(beds.Skip(2), b => Marked(map, b));
        }

        [Fact]
        public void A_packed_up_camp_round_trips_through_Scribe()
        {
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            Settlement settlement = Band(couples: 10);
            for (int pass = 0; pass < 400; pass++)
            {
                Pass(settlement, map, pass);
                Pawn builder = NewHuman("Builder");
                foreach (Blueprint bp in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                    bp.ReplaceWithFrame().CompleteConstruction(builder);
            }
            int marked = DormitoryBeds(map).Count(b => Marked(map, b));
            Assert.True(marked > 0);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(marked, DormitoryBeds(loaded).Count(b => Marked(loaded, b)));
            Assert.Equal(0, DormitoryPackUp.Tick(settlement, loaded));
        }
    }
}
