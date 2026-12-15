using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Weather;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Heat lane: a house on cold land is heated for the people in it with their coats off, from the first houses with
    /// a hearth, and through the industrial age with an iron stove. On a cold world (seed 14, boreal forest) the arc's
    /// houses stood with no fire while the household, in parkas, counted itself comfortable down to -33 C, and the
    /// occupied houses sat below 16 C for most of the hours. Pinned as bands and comparisons, not as heat curves.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HomeHeatTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public HomeHeatTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static void Finish(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private sealed class Home
        {
            public Settlement Settlement = null!;
            public CoreMap Map = null!;
            public Dwelling House = null!;
            public List<Pawn> People = new List<Pawn>();
        }

        /// <summary>A finished, roofed house of <paramref name="rung"/> on a map whose air stands at
        /// <paramref name="outdoor"/>, with two adults of its household in parkas standing inside it (held still: their
        /// own wandering is not what is under test), the room as cold as the outdoors.</summary>
        private Home ColdHouse(string rung, float outdoor)
        {
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = outdoor };
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Town", 0);
            Pawn a = NewHuman("A"), b = NewHuman("B");
            settlement.AddCitizen(a);
            settlement.AddCitizen(b);
            Find.FamilyManager.FoundHousehold(a, b, 0);
            Dwelling house = ShelterKit.Raise(map, ShelterKit.Rung(rung), new IntVec3(8, 0, 10), householdId: a.relations.familyId);
            ShelterKit.Roof(map, house);
            map.MapTick();
            IntVec3 hearthSpot = house.Spots(DwellingPartKind.HearthSpot).Single();
            List<IntVec3> floor = house.Interior.Where(c => c != hearthSpot && GenGrid.Standable(c, map)).OrderBy(c => c.z).ThenBy(c => c.x).ToList();
            int i = 0;
            foreach (Pawn p in new[] { a, b })
            {
                p.apparel!.Wear((ThingWithComps)ThingMaker.MakeThing(Def("Apparel_Parka"), Def("Cloth")));
                GenSpawn.Spawn(p, floor[i++], map);
                Find.TickManager.DeRegisterAllTickabilityFor(p);
            }
            Room(map, house).Group.temperature = outdoor;
            return new Home { Settlement = settlement, Map = map, House = house, People = { a, b } };
        }

        private static Room Room(CoreMap map, Dwelling d) => map.roomTracker.RoomAt(d.Interior.First())!;

        private static List<Thing> AtHearthSpot(CoreMap map, Dwelling d) =>
            map.thingGrid.ThingsListAt(d.Spots(DwellingPartKind.HearthSpot).Single()).ToList();

        /// <summary>The settlement's tick builds the house's heat source, and a builder finishes it.</summary>
        private ThingWithComps BuildHeatSource(Home h)
        {
            SettlementClimate.Tick(h.Settlement, h.Map);
            Blueprint? bp = AtHearthSpot(h.Map, h.House).OfType<Blueprint>().FirstOrDefault();
            Assert.True(bp != null, "no heat source was planned for a cold house of " + h.House.def.defName);
            bp!.ReplaceWithFrame().CompleteConstruction(NewHuman("Builder"));
            return (ThingWithComps)HomeHeat.HearthAt(h.Map, h.House.Spots(DwellingPartKind.HearthSpot).Single())!;
        }

        /// <summary>Runs <paramref name="days"/> with the settlement's thermostat on its own interval and the
        /// household keeping the fire fed (a hauler tops it up when it runs low, as the refuel work does); returns the
        /// room's air every half hour after the first two hours, and the fuel the fire burned.</summary>
        private static (List<float> Air, float Fuel) Live(Home h, ThingWithComps fire, float days)
        {
            var air = new List<float>();
            float fuel = 0f;
            CompRefuelable tank = fire.GetComp<CompRefuelable>()!;
            int ticks = (int)(days * GenDate.TicksPerDay);
            for (int t = 1; t <= ticks; t++)
            {
                float before = tank.Fuel;
                Find.TickManager.DoSingleTick();
                h.Map.MapTick();
                if (t % ConstructionInitiativeTuning.IntervalTicks == 0) SettlementClimate.Tick(h.Settlement, h.Map);
                fuel += System.Math.Max(0f, before - tank.Fuel);
                if (tank.FuelPercentOfTarget < 0.3f) tank.Refuel(tank.TargetFuelLevel - tank.Fuel);
                if (t > 2 * GenDate.TicksPerHour && t % (GenDate.TicksPerHour / 2) == 0) air.Add(Room(h.Map, h.House).Temperature);
            }
            return (air, fuel);
        }

        [Fact]
        public void A_coat_does_not_stand_in_for_a_fire_at_home()
        {
            Home h = ColdHouse("House_Medieval", outdoor: -10f);
            foreach (Pawn p in h.People)
            {
                float worn = TemperatureInjuryUtility.ComfortableTemperatureRange(p).min;
                // The comparison is real: dressed for the outdoors, they count -10 C as comfortable.
                Assert.True(worn < -10f, "a parka no longer makes -10 C comfortable (" + worn + "); the test needs a colder coat");
                float home = HomeHeat.HomeComfortMin(p);
                Assert.InRange(home, 10f, 22f);
                Assert.True(home > worn);
                Assert.True(SettlementClimate.WarmEnoughAt(p, lit: false) >= home);
            }
        }

        [Theory]
        [InlineData("House_Meso", "PitDwellings")]
        [InlineData("House_Chalco", "Copper")]
        [InlineData("House_Medieval", "GuildHalls")]
        public void A_household_in_coats_keeps_its_house_in_the_home_band_through_a_hard_winter(string rung, string project)
        {
            Finish("Fire", project);
            Home h = ColdHouse(rung, outdoor: -10f);
            ThingWithComps fire = BuildHeatSource(h);
            Assert.Same(ShelterThingDefOf.Campfire, fire.def);

            (List<float> air, float fuel) = Live(h, fire, days: 2f);
            Assert.True(air.Count > 80, "only " + air.Count + " half-hours were sampled");
            output.WriteLine(rung + ": air mean " + air.Average().ToString("0.0") + " C, min " + air.Min().ToString("0.0") + ", max " + air.Max().ToString("0.0")
                + "; wood burned " + (fuel / 2f).ToString("0.0") + " a day");
            float inBand = air.Count(t => t >= 15f && t <= SettlementClimate.HomeHeatCeiling + 1.5f) / (float)air.Count;
            Assert.True(inBand >= 0.9f, rung + ": the house was in the home band only " + inBand.ToString("P0") + " of the time (mean " + air.Average().ToString("0.0") + " C)");
            Assert.InRange(air.Average(), 16f, SettlementClimate.HomeHeatCeiling + 1f);
            // It was the fire, and it ate wood: in a -10 C winter it burns most of the day.
            Assert.True(fuel > 0f, "the fire burned nothing");
        }

        [Fact]
        public void Without_its_hearth_the_same_house_sits_near_the_outdoor_cold()
        {
            // The control for the band above: no Fire, no hearth, and two people's body heat is all the house has.
            Finish("GuildHalls");
            Home h = ColdHouse("House_Medieval", outdoor: -10f);
            SettlementClimate.Tick(h.Settlement, h.Map);
            Assert.Null(HomeHeat.HearthAt(h.Map, h.House.Spots(DwellingPartKind.HearthSpot).Single()));
            for (int t = 0; t < GenDate.TicksPerDay; t++)
            {
                Find.TickManager.DoSingleTick();
                h.Map.MapTick();
            }
            Assert.True(Room(h.Map, h.House).Temperature < 10f, "an unheated house held " + Room(h.Map, h.House).Temperature);
        }

        [Fact]
        public void The_first_houses_get_their_hearth_on_a_cool_day_though_nobody_in_a_coat_feels_cold()
        {
            Finish("Fire", "WindbreakShelters");
            Home h = ColdHouse("House_Paleo", outdoor: 8f);
            Assert.All(h.People, p => Assert.True(TemperatureInjuryUtility.ComfortableTemperatureRange(p).min < 8f));
            ThingWithComps fire = BuildHeatSource(h);
            Assert.Same(ShelterThingDefOf.Campfire, fire.def);
            SettlementClimate.Tick(h.Settlement, h.Map);
            Assert.True(fire.GetComp<CompFlickable>()!.WantSwitchOn, "the household left its fire unlit in an 8 C house");
        }

        /// <summary>The house a household moves into when its old one is renewed gets its fire as soon as it stands,
        /// on land whose winter calls for one, even on a summer day when nobody needs it yet; on land with no cold
        /// season it waits for one.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void A_renewed_house_on_cold_land_has_its_hearth_built_as_it_stands_even_in_summer(bool coldLand)
        {
            Finish("Fire", "Sanitation", "GuildHalls");
            Home h = ColdHouse("House_Classical", outdoor: 20f);
            var climate = new MapClimate { averageTemperature = 0f, latitude = 60f };
            h.Map.weatherManager.Climate = climate;
            // Summer now: the hemisphere whose season is warm at this tick (the swing flips with the latitude's sign).
            if (GenTemperature.OffsetFromSeasonCycle(Find.TickManager.TicksAbs, 60f, 0f) < 0f) climate.latitude = -60f;
            if (!coldLand) climate.latitude = 0f;
            // Today's mean set to a warm 20 C; the swing decides the winter.
            float shift = SettlementClimate.Outlook(h.Map).DailyMean - climate.averageTemperature;
            climate.averageTemperature = 20f - shift;
            float home = h.People.Max(HomeHeat.HomeComfortMin);
            Assert.True(SettlementClimate.Outlook(h.Map).DailyMean > home);
            Assert.Equal(coldLand, HomeHeat.ColdestSeasonMean(h.Map) < home);

            // The old house is pulled down and the household moves into its replacement.
            h.House.beingDemolished = true;
            Dwelling renewed = ShelterKit.Raise(h.Map, ShelterKit.Rung("House_Medieval"), new IntVec3(18, 0, 10), householdId: h.House.householdId);
            ShelterKit.Roof(h.Map, renewed);
            renewed.replacesId = h.House.id;
            h.House.householdId = Pawn_RelationsTracker.None;
            h.Map.MapTick();
            SettlementClimate.Tick(h.Settlement, h.Map);

            bool planned = AtHearthSpot(h.Map, renewed).Any(t => t is Blueprint);
            Assert.True(coldLand == planned, "complete " + renewed.IsComplete(h.Map) + ", can place " + GenConstruct.CanPlaceBlueprintAt(ShelterThingDefOf.Campfire, renewed.Spots(DwellingPartKind.HearthSpot).Single(), h.Map, out string? why) + " " + why + ", things " + string.Join(",", AtHearthSpot(h.Map, renewed).Select(t => t.def.defName)));
        }

        [Fact]
        public void With_coke_smelted_iron_to_hand_a_new_hearth_is_an_iron_stove_that_heats_as_well_on_less_wood()
        {
            Finish("Fire", "GuildHalls");
            Home open = ColdHouse("House_Medieval", outdoor: -10f);
            ThingWithComps hearth = BuildHeatSource(open);
            Assert.Same(ShelterThingDefOf.Campfire, hearth.def);
            (List<float> openAir, float openFuel) = Live(open, hearth, days: 2f);

            Finish("CokeSmelting");
            Home iron = ColdHouse("House_Medieval", outdoor: -10f);
            Thing stack = ThingMaker.MakeThing(Def("Iron"));
            stack.stackCount = 100;
            GenSpawn.Spawn(stack, new IntVec3(2, 0, 25), iron.Map);
            ThingWithComps stove = BuildHeatSource(iron);
            Assert.Same(HeatThingDefOf.IronStove, stove.def);
            (List<float> stoveAir, float stoveFuel) = Live(iron, stove, days: 2f);

            output.WriteLine("hearth: air " + openAir.Average().ToString("0.0") + " C on " + (openFuel / 2f).ToString("0.0") + " wood a day; stove: air "
                + stoveAir.Average().ToString("0.0") + " C on " + (stoveFuel / 2f).ToString("0.0") + " a day");
            // The stove holds the same home band...
            Assert.InRange(stoveAir.Average(), openAir.Average() - 1.5f, openAir.Average() + 1.5f);
            Assert.Equal(SettlementClimate.HomeHeatCeiling, stove.GetComp<CompHeatPusherGated>()!.TendedMaxTemperature);
            // ...on well under the open fire's wood.
            Assert.True(stoveFuel < openFuel * 0.6f, "the stove took " + stoveFuel + " against the hearth's " + openFuel);
        }

        [Fact]
        public void Without_the_iron_the_house_gets_an_open_hearth_rather_than_waiting_on_a_stove()
        {
            Finish("Fire", "GuildHalls", "CokeSmelting");
            Home h = ColdHouse("House_Medieval", outdoor: -10f);
            Assert.Same(ShelterThingDefOf.Campfire, HomeHeat.HearthDefFor(h.Settlement, h.Map));
            ThingWithComps fire = BuildHeatSource(h);
            Assert.Same(ShelterThingDefOf.Campfire, fire.def);
        }

        /// <summary>The hearth is lit by whoever sits beside it, there and then; with only a baby in the house nobody
        /// there can, and the fire waits for somebody to come and light it (the flick job), as before.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Somebody_in_the_room_lights_the_fire_at_once_and_a_baby_alone_waits_for_someone_to_come(bool adultsHome)
        {
            Finish("Fire", "GuildHalls");
            Home h = ColdHouse("House_Medieval", outdoor: -10f);
            ThingWithComps fire = BuildHeatSource(h);
            CompFlickable flick = fire.GetComp<CompFlickable>()!;
            flick.SetWantSwitchOn(false);
            if (flick.SwitchIsOn) flick.DoFlick();
            FlickUtility.UpdateFlickDesignation(fire);

            Pawn baby = NewHuman("Baby");
            baby.ageTracker.DebugSetAge(0.1f);
            baby.relations.familyId = h.House.householdId;
            h.Settlement.AddCitizen(baby);
            GenSpawn.Spawn(baby, h.House.Beds(h.Map).First().GetSleepingSlotPos(), h.Map);
            if (!adultsHome)
            {
                foreach (Pawn p in h.People) p.Position = new IntVec3(2, 0, 2);
            }
            Room(h.Map, h.House).Group.temperature = 5f;

            SettlementClimate.Tick(h.Settlement, h.Map);
            Assert.True(flick.WantSwitchOn, "the hearth was not asked to burn for a cold house");
            Assert.Equal(adultsHome, flick.SwitchIsOn);
            bool marked = h.Map.designationManager.DesignationOn(fire, FlickDesignationDefOf.Flick) != null;
            Assert.Equal(!adultsHome, marked);
        }

        [Fact]
        public void An_iron_stoves_tended_ceiling_and_fuel_round_trip_through_Scribe()
        {
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 0f };
            var stove = (ThingWithComps)GenSpawn.Spawn(ThingMaker.MakeThing(HeatThingDefOf.IronStove), new IntVec3(5, 0, 5), map);
            stove.GetComp<CompHeatPusherGated>()!.TendedMaxTemperature = SettlementClimate.HomeHeatCeiling;
            CompRefuelable tank = stove.GetComp<CompRefuelable>()!;
            tank.ConsumeFuel(tank.Fuel / 2f);
            float fuel = tank.Fuel;

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            var again = (ThingWithComps)loaded.listerThings.ThingsOfDef(HeatThingDefOf.IronStove).Single();
            Assert.Equal(SettlementClimate.HomeHeatCeiling, again.GetComp<CompHeatPusherGated>()!.TendedMaxTemperature);
            Assert.Equal(fuel, again.GetComp<CompRefuelable>()!.Fuel, 3);
            Assert.True(HomeHeat.IsHearth(again.def));
        }
    }
}
