using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using SimWorld.Building;
using SimWorld.Defs;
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
    /// A house is built with a bed for each member of the household it is for, not every bed its plan has room for,
    /// and one to spare, and a household that grows into it gets another on a spare spot
    /// (<see cref="Dwelling.bedsRequired"/>, backlog item 49). Before, a couple's medieval house stood with five beds
    /// and a 44-person town slept in 98.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HouseholdBedsTests : ContentTestBase
    {
        public HouseholdBedsTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap() => new CoreMap(120, 120, TerrainDefOf.Soil);

        /// <summary>Longhouses (four bed spots) are the newest rung, so a couple's house, built with three, has a
        /// spot left to grow into.</summary>
        private static void KnowLonghouses()
        {
            foreach (string project in new[] { "WindbreakShelters", "PitDwellings", "Shelter" })
            {
                Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));
            }
            Assert.Equal("House_Neo", DwellingUtility.PreferredDwellingDef()!.defName);
            Assert.Equal(4, DwellingUtility.PreferredDwellingDef()!.BedCount);
        }

        /// <summary>Ten couples: a band of fewer founds no compound to lay a street out from.</summary>
        private static Settlement Couples(int couples = 10)
        {
            KnowLonghouses();
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Village", 0);
            for (int i = 0; i < couples; i++)
            {
                Pawn a = NewHuman("A" + i), b = NewHuman("B" + i);
                settlement.AddCitizen(a);
                settlement.AddCitizen(b);
                Find.FamilyManager.FoundHousehold(a, b, 0);
            }
            return settlement;
        }

        private static void Pass(Settlement settlement, CoreMap map, int pass)
        {
            Find.TickManager.DebugSetTicksGame(pass * ConstructionInitiativeTuning.IntervalTicks);
            SettlementConstructionInitiative.TickSettlement(settlement, map);
        }

        private static void BuildEverythingPlanned(CoreMap map)
        {
            Pawn builder = NewHuman("Builder");
            foreach (Blueprint bp in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
            {
                bp.ReplaceWithFrame().CompleteConstruction(builder);
            }
        }

        /// <summary>Passes, building whatever each one planned, until a pass plans nothing. Returns the next pass.</summary>
        private static int Settle(Settlement settlement, CoreMap map)
        {
            // The first passes lay out the compound and plan the dormitory before any house (DwellingTests).
            for (int pass = 0; pass < 40; pass++) Pass(settlement, map, pass);
            BuildEverythingPlanned(map);
            for (int pass = 40; pass < 440; pass++)
            {
                int before = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Count;
                Pass(settlement, map, pass);
                if (map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Count == before) return pass + 1;
                BuildEverythingPlanned(map);
            }
            Assert.Fail("still planning after 400 passes");
            return 0;
        }

        private static int BedBlueprintsIn(CoreMap map, Dwelling d) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Count(bp => ReferenceEquals(bp.EntityToBuild, ConstructionThingDefOf.Bed) && d.footprint.Contains(bp.Position));

        [Fact]
        public void The_beds_a_house_is_built_with_are_its_household_s_never_fewer_than_one_nor_more_than_its_plan_has()
        {
            DwellingDef medieval = ShelterKit.Rung("House_Medieval");
            int spots = medieval.BedCount;
            Assert.True(spots >= 3, "the test wants a rung with spare bed spots");
            var d = new Dwelling(medieval, new CellRect(0, 0, medieval.Size.x, medieval.Size.z), Rot4.North);

            Assert.Equal(spots, d.RequiredBeds); // a house from before beds were sized: every bed of its plan
            d.bedsRequired = 2;
            Assert.Equal(2, d.RequiredBeds);
            Assert.Equal(2, d.Parts.Count(p => p.Kind == DwellingPartKind.Bed));
            Assert.Equal(spots, d.BedSpots.Count());
            // The beds it is built with are the first of the plan's spots, in its order.
            Assert.Equal(d.BedSpots.Take(2).Select(s => s.Cell), d.Parts.Where(p => p.Kind == DwellingPartKind.Bed).Select(p => p.Cell));
            d.bedsRequired = 0;
            Assert.Equal(1, d.RequiredBeds);
            d.bedsRequired = spots + 7;
            Assert.Equal(spots, d.RequiredBeds);
        }

        [Fact]
        public void A_couple_s_house_is_built_with_a_bed_each_and_one_to_spare_and_stands_whole_with_them()
        {
            CoreMap map = NewMap();
            Settlement settlement = Couples();
            Settle(settlement, map);
            DwellingUtility.AssignHomes(settlement, map);

            IReadOnlyList<Dwelling> houses = DwellingUtility.DwellingsOn(map);
            Assert.Equal(10, houses.Count);
            Assert.All(houses, d =>
            {
                Assert.Equal("House_Neo", d.def.defName);
                Assert.Equal(2 + DwellingTuning.SpareBeds, d.RequiredBeds);
                Assert.Equal(2 + DwellingTuning.SpareBeds, d.Beds(map).Count);
                Assert.True(d.IsComplete(map));
                Assert.NotEqual(Pawn_RelationsTracker.None, d.householdId);
            });
            Assert.Equal(20, DwellingUtility.HousedCitizens(settlement, map));
        }

        [Fact]
        public void A_household_that_grows_into_its_spare_bed_gets_another_and_its_house_stays_whole_meanwhile()
        {
            CoreMap map = NewMap();
            Settlement settlement = Couples();
            int pass = Settle(settlement, map);
            DwellingUtility.AssignHomes(settlement, map);
            Dwelling home = DwellingUtility.DwellingsOn(map).First();
            int family = home.householdId;
            Assert.Equal(3, home.Beds(map).Count);

            // The first child takes the spare bed, and a new spare is planned on the plan's last spot.
            Pawn child = NewHuman("Child");
            child.relations.familyId = family;
            settlement.AddCitizen(child);
            Pass(settlement, map, pass++);

            Assert.Equal(1, BedBlueprintsIn(map, home));
            Assert.True(home.IsComplete(map), "a house waiting for a child's bed is still whole");
            Assert.False(home.IsInDisrepair(map));
            BuildEverythingPlanned(map);
            Assert.Equal(4, home.Beds(map).Count);
            Assert.Equal(3, home.RequiredBeds); // what the house was built with does not change
            Assert.Equal(21, DwellingUtility.HousedCitizens(settlement, map));

            // A fourth member in a plan of four spots: there is no spot left, so nothing more is planned here.
            Pawn second = NewHuman("Child2");
            second.relations.familyId = family;
            settlement.AddCitizen(second);
            Pass(settlement, map, pass++);
            Assert.Equal(0, BedBlueprintsIn(map, home));
        }

        [Fact]
        public void The_beds_a_house_was_built_with_round_trip_through_Scribe_and_an_older_save_reads_as_every_bed()
        {
            CoreMap original = NewMap();
            Settlement settlement = Couples();
            Settle(settlement, original);
            Assert.All(DwellingUtility.DwellingsOn(original), d => Assert.Equal(2 + DwellingTuning.SpareBeds, d.bedsRequired));

            string xml = Scribe.SaveToString(original, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(DwellingUtility.DwellingsOn(original).Select(d => d.bedsRequired), DwellingUtility.DwellingsOn(loaded).Select(d => d.bedsRequired));

            string older = Regex.Replace(xml, @"\s*<bedsRequired>[^<]*</bedsRequired>", string.Empty);
            Assert.NotEqual(xml, older);
            CoreMap fromOlder = Scribe.Load<CoreMap>(older, "map", out errors);
            Assert.Empty(errors);
            Assert.All(DwellingUtility.DwellingsOn(fromOlder), d => Assert.Equal(Dwelling.AllBeds, d.bedsRequired));
        }
    }
}
