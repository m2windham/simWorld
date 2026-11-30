using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Thoughts;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// A house that lost a wall is still a home, in disrepair (<see cref="Dwelling.IsInDisrepair"/>): its household
    /// counts as housed, and sleeps better there than in the dormitory but worse than in the same house whole, until
    /// it is repaired. A long arc run (seed 99, threats on) had a quake take a wall from every house, and every
    /// household of the town was counted homeless at once though nobody had moved.
    /// </summary>
    public class DwellingDisrepairTests : ContentTestBase
    {
        public DwellingDisrepairTests(CoreContentFixture content) : base(content)
        {
        }

        private static readonly IntVec3 Origin = new IntVec3(30, 0, 30);

        /// <summary>A couple and their finished paleolithic house, roofed, stamped as having stood whole.</summary>
        private (CoreMap Map, Settlement Settlement, Dwelling House, Pawn A, Pawn B) Home()
        {
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Village", 0);
            Pawn a = NewHuman("A"), b = NewHuman("B");
            settlement.AddCitizen(a);
            settlement.AddCitizen(b);
            Find.FamilyManager.FoundHousehold(a, b, 0);
            Dwelling house = ShelterKit.Raise(map, ShelterKit.Rung("House_Paleo"), Origin, householdId: a.relations.familyId);
            ShelterKit.Roof(map, house);
            house.completedTick = 0;
            return (map, settlement, house, a, b);
        }

        private static List<IntVec3> Walls(Dwelling house) =>
            house.Parts.Where(p => p.Kind == DwellingPartKind.Wall).Select(p => p.Cell).ToList();

        private static void Knock(CoreMap map, IntVec3 cell) => map.edificeGrid[cell]!.Destroy();

        private static void Rebuild(CoreMap map, Dwelling house)
        {
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in house.Parts)
            {
                if (Dwelling.IsBuilt(map, kind, cell)) continue;
                (ThingDef def, ThingDef? stuff) = DwellingUtility.PartDef(map, house, kind);
                if (def.MadeFromStuff) stuff ??= GenStuff.DefaultStuffFor(def);
                GenSpawn.Spawn(ThingMaker.MakeThing(def, stuff), cell, map, rot);
            }
        }

        private static float SleepMood(Pawn p, Thing? bed)
        {
            BedThoughtUtility.ApplyBedThoughts(p, bed);
            return p.needs.mood!.thoughts.memories.Memories
                .Where(m => m.def == SleepThoughtDefOf.SleptInBedroom || m.def == SleepThoughtDefOf.SleptInBarracks)
                .Sum(m => m.MoodOffset());
        }

        [Fact]
        public void A_house_that_lost_a_wall_still_houses_its_household_until_most_of_it_is_gone()
        {
            (CoreMap map, Settlement settlement, Dwelling house, _, _) = Home();
            Assert.True(house.IsComplete(map));
            Assert.False(house.IsInDisrepair(map));
            Assert.Equal(2, DwellingUtility.HousedCitizens(settlement, map));

            List<IntVec3> walls = Walls(house);
            Knock(map, walls[0]);
            Assert.False(house.IsComplete(map));
            Assert.True(house.IsInDisrepair(map));
            Assert.True(house.IsHabitable(map));
            Assert.Equal(2, DwellingUtility.HousedCitizens(settlement, map));

            // Past half its walls it is a ruin, not a home.
            int standing = walls.Count - 1;
            for (int i = 1; standing >= walls.Count * Dwelling.DisrepairWallShareStanding; i++, standing--) Knock(map, walls[i]);
            Assert.False(house.IsInDisrepair(map));
            Assert.Equal(0, DwellingUtility.HousedCitizens(settlement, map));

            Rebuild(map, house);
            Assert.True(house.IsComplete(map));
            Assert.Equal(2, DwellingUtility.HousedCitizens(settlement, map));
        }

        [Fact]
        public void A_house_still_going_up_is_not_one_in_disrepair()
        {
            (CoreMap map, Settlement settlement, Dwelling house, _, _) = Home();
            house.completedTick = global::SimWorld.Building.Building.UnknownBuiltTick;
            Knock(map, Walls(house)[0]);

            Assert.False(house.IsInDisrepair(map));
            Assert.Equal(0, DwellingUtility.HousedCitizens(settlement, map));
        }

        [Fact]
        public void A_house_being_pulled_down_is_not_one_in_disrepair()
        {
            (CoreMap map, _, Dwelling house, _, _) = Home();
            house.beingDemolished = true;
            Knock(map, Walls(house)[0]);

            Assert.False(house.IsInDisrepair(map));
        }

        [Fact]
        public void A_night_in_a_house_needing_repair_beats_the_dormitory_but_not_the_same_house_whole()
        {
            (CoreMap map, _, Dwelling house, Pawn a, _) = Home();
            Thing bed = house.Beds(map)[0];
            Thing dormitoryBed = GenSpawn.Spawn(ThingMaker.MakeThing(ConstructionThingDefOf.Bed), new IntVec3(10, 0, 10), map);
            Pawn lodger = NewHuman("Lodger");

            float whole = SleepMood(a, bed);
            int wholeStage = house.wholeBedroomStage;
            Assert.True(wholeStage >= 0, "a night in the whole house is remembered");

            Knock(map, Walls(house)[0]);
            Assert.True(house.IsInDisrepair(map));
            float damaged = SleepMood(a, bed);
            float dormitory = SleepMood(lodger, dormitoryBed);

            Assert.True(damaged > dormitory, "disrepair " + damaged + " vs dormitory " + dormitory);
            if (wholeStage > 0) Assert.True(whole > damaged, "whole " + whole + " vs disrepair " + damaged);
            else Assert.Equal(whole, damaged);   // a hovel is already the lowest stage
            // The broken room reads as mediocre, open to the sky; the night is still judged against the house whole.
            Assert.Equal(System.Math.Max(0, wholeStage - 1), BedThoughtUtility.HomeStage(bed));

            Rebuild(map, house);
            ShelterKit.Roof(map, house);
            Assert.Equal(whole, SleepMood(a, bed));
        }

        [Fact]
        public void A_well_kept_house_damaged_sleeps_a_stage_below_what_it_gave_whole()
        {
            (CoreMap map, _, Dwelling house, Pawn a, _) = Home();
            Thing bed = house.Beds(map)[0];
            house.wholeBedroomStage = RoomStats.MediocreStage + 2;
            Knock(map, Walls(house)[0]);

            Assert.Equal(RoomStats.MediocreStage + 1, BedThoughtUtility.HomeStage(bed));
            float damaged = SleepMood(a, bed);
            Assert.True(damaged > 0f, "a fine house with a wall down is still a good night: " + damaged);
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_whole_house_stage()
        {
            (CoreMap map, _, Dwelling house, _, _) = Home();
            house.wholeBedroomStage = 4;

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loadedMap = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Dwelling loaded = Assert.Single(DwellingUtility.DwellingsOn(loadedMap));
            Assert.Equal(4, loaded.wholeBedroomStage);
            Assert.Equal(house.completedTick, loaded.completedTick);
            Knock(loadedMap, Walls(loaded)[0]);
            Assert.True(loaded.IsInDisrepair(loadedMap));
            Assert.Equal(-1, new Dwelling().wholeBedroomStage);
        }
    }
}
