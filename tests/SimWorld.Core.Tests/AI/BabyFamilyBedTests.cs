using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Building;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// Backlog item 10, part 2: an infant sleeps where its family does. Moved from an unsafe bed, it went to the
    /// nearest safe bed whoever's it was, and once lodged in a neighbour's house it stayed there; in the 600-day
    /// seed-2025 arc about a fifth of the hourly samples found a baby in another family's bed. Now its own house comes
    /// first, then the dormitory, and a neighbour's house only when nothing closer to its family is safe (the exposure
    /// lanes' fallback, which keeps babies alive in a hard frost); and a lodged baby is fetched back once its family's
    /// side is comfortable again.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BabyFamilyBedTests : ContentTestBase
    {
        public BabyFamilyBedTests(CoreContentFixture content) : base(content)
        {
        }

        private sealed class Village
        {
            public Game Game = null!;
            public Settlement Settlement = null!;
            public CoreMap Map = null!;
            public int FamilyA, FamilyB;
            public Dwelling HouseA = null!, HouseB = null!;
        }

        /// <summary>A generated tribal start with two of its households in finished House_Meso, no hearth in either, as
        /// BabyHomeTests sets them up.</summary>
        private static Village NewVillage(string seed)
        {
            var v = new Village
            {
                Game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20),
            };
            v.Settlement = v.Game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(v.Settlement.tile);
            v.Map = v.Settlement.InteriorMap!;
            for (int i = 0; i < 2 * ConstructionInitiativeTuning.IntervalTicks; i++) v.Game.TickManager.DoSingleTick();
            List<int> families = DwellingUtility.Households(v.Settlement).Keys.ToList();
            Assert.True(families.Count >= 2, "the band has fewer than two households");
            v.FamilyA = families[0];
            v.FamilyB = families[1];
            DwellingDef meso = ShelterKit.Rung("House_Meso");
            v.HouseA = ShelterKit.RaiseOnPlot(v.Map, meso, v.FamilyA, v.Settlement.faction)!;
            v.HouseB = ShelterKit.RaiseOnPlot(v.Map, meso, v.FamilyB, v.Settlement.faction)!;
            Assert.NotNull(v.HouseA);
            Assert.NotNull(v.HouseB);
            return v;
        }

        private static Pawn BabyAt(Village v, int family, IntVec3 cell)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: v.Settlement.faction);
            baby.relations.familyId = family;
            v.Settlement.AddCitizen(baby);
            GenSpawn.Spawn(baby, cell, v.Map);
            v.Game.TickManager.DoSingleTick();
            Assert.True(baby.Downed, "a newborn is downed by its life stage");
            return baby;
        }

        /// <summary>A grown member of <paramref name="family"/> who can walk to both houses (a house raised where
        /// somebody stood can wall them in).</summary>
        private static Pawn Member(Village v, int family) =>
            v.Settlement.Citizens.First(p => !p.Dead && p.Spawned && !p.Downed && p.relations.familyId == family
                && p.ageTracker.CurLifeStage?.developmentalStage != DevelopmentalStage.Baby
                && Reachability.CanReach(p, new LocalTargetInfo(v.HouseA.Beds(v.Map).First().Position), PathEndMode.OnCell)
                && Reachability.CanReach(p, new LocalTargetInfo(v.HouseB.Beds(v.Map).First().Position), PathEndMode.OnCell));

        private static RoomGroup Air(CoreMap map, Thing bed) => map.roomTracker.RoomAt(bed.GetSleepingSlotPos())!.Group;

        private static void SetAir(CoreMap map, Thing bed, float t)
        {
            RoomGroup g = Air(map, bed);
            if (g.UsesOutdoorTemperature) map.outdoorTemperature = t;
            else g.temperature = t;
        }

        /// <summary>The air at every bed that is in neither of the two houses (the dormitory, the open ground, any other
        /// house), set to <paramref name="t"/>.</summary>
        private static void SetAirElsewhere(Village v, float t)
        {
            v.Map.outdoorTemperature = t;
            foreach (Thing bed in v.Map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed))
            {
                Dwelling? d = DwellingUtility.DwellingOfBed(bed);
                if (ReferenceEquals(d, v.HouseA) || ReferenceEquals(d, v.HouseB)) continue;
                SetAir(v.Map, bed, t);
            }
        }

        /// <summary>Open ground, in no house, out of doors, reachable, ordered by distance from <paramref name="from"/>.</summary>
        private static IEnumerable<IntVec3> OpenGround(Village v, IntVec3 from)
        {
            Pawn walker = v.Settlement.Citizens.First(p => p.Spawned && !p.Downed);
            return v.Map.AllCells.OrderBy(c => (c - from).LengthHorizontalSquared).Where(c => GenGrid.Standable(c, v.Map)
                && v.Map.roomTracker.RoomAt(c)?.Group.UsesOutdoorTemperature != false
                && DwellingUtility.DwellingAt(v.Map, c) == null && v.Map.thingGrid.ThingsListAt(c).Count == 0
                && Reachability.CanReach(walker, new LocalTargetInfo(c), PathEndMode.Touch));
        }

        /// <summary>A bed out of doors in nobody's house, farther from <paramref name="from"/> than
        /// <paramref name="fartherThanSq"/>: a dormitory bed, with its air the outdoors'.</summary>
        private static Thing NobodysBed(Village v, IntVec3 from, int fartherThanSq)
        {
            foreach (IntVec3 c in OpenGround(v, from).Where(c => (c - from).LengthHorizontalSquared > fartherThanSq))
            {
                if (!GenConstruct.CanPlaceBlueprintAt(ConstructionThingDefOf.Bed, c, v.Map, out _)) continue;
                Thing bed = ThingMaker.MakeThing(ConstructionThingDefOf.Bed,
                    ConstructionThingDefOf.Bed.MadeFromStuff ? GenStuff.DefaultStuffFor(ConstructionThingDefOf.Bed) : null);
                bed.SetFaction(v.Settlement.faction);
                GenSpawn.Spawn(bed, c, v.Map, Rot4.North);
                if (v.Map.roomTracker.RoomAt(bed.GetSleepingSlotPos())?.Group.UsesOutdoorTemperature == true
                    && DwellingUtility.DwellingOfBed(bed) == null) return bed;
                bed.Destroy();
            }
            throw new Xunit.Sdk.XunitException("no open ground for a bed");
        }

        private static int DistSq(Pawn baby, Thing bed) => (bed.Position - baby.Position).LengthHorizontalSquared;

        private static Thing? CarriedTo(Village v, Pawn baby)
        {
            var giver = new WorkGiver_RescueDowned();
            Pawn carrier = Member(v, v.FamilyB);
            if (!giver.HasJobOnThing(carrier, baby)) return null;
            return giver.JobOnThing(carrier, baby)?.GetTarget(TargetIndex.B).Thing;
        }

        [Fact]
        public void A_baby_whose_household_has_a_bed_is_laid_in_it_though_a_neighbours_bed_is_nearer()
        {
            Village v = NewVillage("baby-family-own");
            Thing neighbours = v.HouseB.Beds(v.Map).First();
            // In the cold, on the ground just outside the neighbours' house.
            IntVec3 cell = OpenGround(v, neighbours.Position).First();
            Pawn baby = BabyAt(v, v.FamilyA, cell);
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            SetAirElsewhere(v, comfy.min - 8f);
            foreach (Thing bed in v.HouseA.Beds(v.Map).Concat(v.HouseB.Beds(v.Map))) SetAir(v.Map, bed, (comfy.min + comfy.max) / 2f);
            Assert.True(BabySafetyUtility.NeedsMovingForTemperature(baby));
            Assert.True(v.HouseB.Beds(v.Map).Min(b => DistSq(baby, b)) < v.HouseA.Beds(v.Map).Min(b => DistSq(baby, b)),
                "precondition: the neighbours' bed is not the nearer");

            Thing? to = CarriedTo(v, baby);
            Assert.NotNull(to);
            Assert.Same(v.HouseA, DwellingUtility.DwellingOfBed(to!));
        }

        [Fact]
        public void A_baby_from_a_cold_house_goes_to_the_dormitory_before_a_nearer_neighbours_house()
        {
            Village v = NewVillage("baby-family-dorm");
            Thing own = v.HouseA.Beds(v.Map).First();
            Pawn baby = BabyAt(v, v.FamilyA, own.GetSleepingSlotPos());
            Assert.True(baby.InBed());
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            int nearestNeighbour = v.HouseB.Beds(v.Map).Min(b => DistSq(baby, b));
            Thing dorm = NobodysBed(v, baby.Position, nearestNeighbour);
            SetAirElsewhere(v, (comfy.min + comfy.max) / 2f);
            foreach (Thing bed in v.HouseB.Beds(v.Map)) SetAir(v.Map, bed, (comfy.min + comfy.max) / 2f);
            // Home has gone cold, and with no hearth nothing will warm it.
            foreach (Thing bed in v.HouseA.Beds(v.Map)) SetAir(v.Map, bed, comfy.min - 6f);
            Assert.True(BabySafetyUtility.NeedsMovingForTemperature(baby));
            Assert.True(DistSq(baby, dorm) > nearestNeighbour, "precondition: the dormitory bed is not the farther");

            Thing? to = CarriedTo(v, baby);
            Assert.NotNull(to);
            Assert.Equal(BabySafetyUtility.NobodysBed, BabySafetyUtility.Belonging(baby, to!));
        }

        [Fact]
        public void With_nowhere_of_its_familys_safe_a_neighbour_still_takes_the_baby_in()
        {
            Village v = NewVillage("baby-family-fallback");
            Thing own = v.HouseA.Beds(v.Map).First();
            Pawn baby = BabyAt(v, v.FamilyA, own.GetSleepingSlotPos());
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            int nearestNeighbour = v.HouseB.Beds(v.Map).Min(b => DistSq(baby, b));
            NobodysBed(v, baby.Position, nearestNeighbour);
            // A hard frost: the dormitory is as cold as the outdoors, home is cold with an empty hearth.
            SetAirElsewhere(v, comfy.min - 6f);
            foreach (Thing bed in v.HouseA.Beds(v.Map)) SetAir(v.Map, bed, comfy.min - 6f);
            foreach (Thing bed in v.HouseB.Beds(v.Map)) SetAir(v.Map, bed, (comfy.min + comfy.max) / 2f);
            Assert.True(BabySafetyUtility.NeedsMovingForTemperature(baby));

            Thing? to = CarriedTo(v, baby);
            Assert.NotNull(to);
            Assert.Equal(BabySafetyUtility.NeighboursHouse, BabySafetyUtility.Belonging(baby, to!));
            Assert.True(BabySafetyUtility.IsSafeBedFor(baby, to!));
        }

        [Fact]
        public void A_baby_lodged_with_neighbours_is_fetched_back_once_the_dormitory_is_comfortable_and_not_before()
        {
            Village v = NewVillage("baby-family-back");
            Thing neighbours = v.HouseB.Beds(v.Map).First();
            Pawn baby = BabyAt(v, v.FamilyA, neighbours.GetSleepingSlotPos());
            Assert.True(baby.InBed());
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            NobodysBed(v, baby.Position, 0);
            foreach (Thing bed in v.HouseA.Beds(v.Map)) SetAir(v.Map, bed, comfy.min - 6f);
            foreach (Thing bed in v.HouseB.Beds(v.Map)) SetAir(v.Map, bed, (comfy.min + comfy.max) / 2f);

            // Dusk: the dormitory only just comfortable. It stays where it is warm rather than be carried out again in
            // an hour.
            SetAirElsewhere(v, comfy.min + 0.5f);
            Assert.False(BabySafetyUtility.NeedsMovingForTemperature(baby));
            Assert.Null(CarriedTo(v, baby));

            // Morning: the dormitory is comfortable. It goes back to where its family sleeps.
            SetAirElsewhere(v, comfy.min + BabySafetyUtility.WarmerByAtLeast + 2f);
            Thing? to = CarriedTo(v, baby);
            Assert.NotNull(to);
            Assert.Equal(BabySafetyUtility.NobodysBed, BabySafetyUtility.Belonging(baby, to!));

            // Home warm again comes before the dormitory.
            foreach (Thing bed in v.HouseA.Beds(v.Map)) SetAir(v.Map, bed, (comfy.min + comfy.max) / 2f);
            to = CarriedTo(v, baby);
            Assert.NotNull(to);
            Assert.Same(v.HouseA, DwellingUtility.DwellingOfBed(to!));
        }

        [Fact]
        public void Belonging_ranks_own_house_then_nobodys_then_a_neighbours()
        {
            Village v = NewVillage("baby-family-rank");
            Thing own = v.HouseA.Beds(v.Map).First();
            Pawn baby = BabyAt(v, v.FamilyA, own.GetSleepingSlotPos());
            Thing dorm = NobodysBed(v, baby.Position, 0);
            Assert.Equal(BabySafetyUtility.OwnHouse, BabySafetyUtility.Belonging(baby, own));
            Assert.Equal(BabySafetyUtility.NobodysBed, BabySafetyUtility.Belonging(baby, dorm));
            Assert.Equal(BabySafetyUtility.NeighboursHouse, BabySafetyUtility.Belonging(baby, v.HouseB.Beds(v.Map).First()));
        }
    }
}
