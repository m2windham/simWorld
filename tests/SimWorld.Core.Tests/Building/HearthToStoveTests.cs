using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Weather;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Heat lane: once a town can make iron stoves, the open hearths of its older houses are swapped for them, as
    /// building work between heating seasons and a few houses at a time (<see cref="HearthToStove"/>). Before, the
    /// stove went only to a hearth spot standing empty, so every first-age hearth burned on to the end of the arc.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HearthToStoveTests : ContentTestBase
    {
        public HearthToStoveTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static void Finish(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private sealed class Town
        {
            public Settlement Settlement = null!;
            public CoreMap Map = null!;
            public List<Dwelling> Houses = new List<Dwelling>();
        }

        /// <summary><paramref name="houses"/> finished, roofed medieval houses with a household of two each and an open
        /// hearth built in each, on cold land (latitude 60, a real winter) on a day whose mean is
        /// <paramref name="todayMean"/>.</summary>
        private Town OldTown(int houses, float todayMean)
        {
            var map = new CoreMap(30 + 12 * houses, 30, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = todayMean };
            var climate = new MapClimate { averageTemperature = 0f, latitude = 60f };
            map.weatherManager.Climate = climate;
            // Pick the hemisphere whose season matches the day asked for, then set the annual mean to land on it.
            bool wantWarm = todayMean >= 10f;
            if ((GenTemperature.OffsetFromSeasonCycle(Find.TickManager.TicksAbs, 60f, 0f) >= 0f) != wantWarm) climate.latitude = -60f;
            float shift = SettlementClimate.Outlook(map).DailyMean - climate.averageTemperature;
            climate.averageTemperature = todayMean - shift;

            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Town", 0);
            var town = new Town { Settlement = settlement, Map = map };
            for (int h = 0; h < houses; h++)
            {
                Pawn a = NewHuman("A" + h), b = NewHuman("B" + h);
                settlement.AddCitizen(a);
                settlement.AddCitizen(b);
                Find.FamilyManager.FoundHousehold(a, b, 0);
                Dwelling house = ShelterKit.Raise(map, ShelterKit.Rung("House_Medieval"), new IntVec3(6 + 12 * h, 0, 10), householdId: a.relations.familyId);
                ShelterKit.Roof(map, house);
                town.Houses.Add(house);
            }
            map.MapTick();
            Finish("Fire", "GuildHalls");
            SettlementClimate.Tick(settlement, map);
            foreach (Dwelling house in town.Houses)
            {
                Blueprint? bp = AtSpot(map, house).OfType<Blueprint>().FirstOrDefault();
                Assert.True(bp != null, "precondition: the old house got its open hearth");
                bp!.ReplaceWithFrame().CompleteConstruction(NewHuman("Builder"));
                Assert.Same(ShelterThingDefOf.Campfire, Hearth(map, house)!.def);
            }
            return town;
        }

        private static List<Thing> AtSpot(CoreMap map, Dwelling d) =>
            map.thingGrid.ThingsListAt(d.Spots(DwellingPartKind.HearthSpot).Single()).ToList();

        private static Thing? Hearth(CoreMap map, Dwelling d) => HomeHeat.HearthAt(map, d.Spots(DwellingPartKind.HearthSpot).Single());

        private static bool Marked(CoreMap map, Thing t) =>
            map.designationManager.DesignationOn(t, PlayerDesignationDefOf.Deconstruct) != null;

        private static void LayIron(CoreMap map, int count)
        {
            Thing stack = ThingMaker.MakeThing(Def("Iron"));
            stack.stackCount = count;
            GenSpawn.Spawn(stack, new IntVec3(2, 0, 25), map);
        }

        [Fact]
        public void Between_heating_seasons_an_old_hearth_comes_down_and_an_iron_stove_is_built_in_its_place()
        {
            Town t = OldTown(1, todayMean: 20f);
            Dwelling house = t.Houses[0];
            Finish("CokeSmelting");
            LayIron(t.Map, 100);

            Assert.Equal(1, HearthToStove.Tick(t.Settlement, t.Map));
            Thing hearth = Hearth(t.Map, house)!;
            Assert.True(Marked(t.Map, hearth), "the open hearth is marked to come down");
            Assert.Equal(DesignationSource.Settlement, t.Map.designationManager.DesignationOn(hearth, PlayerDesignationDefOf.Deconstruct)!.source);

            // The builders take it down (the deconstruct work), and the empty spot is tended like any other.
            hearth.Destroy();
            SettlementClimate.Tick(t.Settlement, t.Map);
            Blueprint? bp = AtSpot(t.Map, house).OfType<Blueprint>().FirstOrDefault();
            Assert.True(bp != null, "the empty spot gets a blueprint");
            Assert.Same(HeatThingDefOf.IronStove, bp!.EntityToBuild);
            bp.ReplaceWithFrame().CompleteConstruction(NewHuman("Builder"));
            Assert.Same(HeatThingDefOf.IronStove, Hearth(t.Map, house)!.def);

            // A stove is never swapped again.
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
        }

        [Fact]
        public void Without_the_research_or_the_iron_the_hearth_stays()
        {
            Town t = OldTown(1, todayMean: 20f);
            Thing hearth = Hearth(t.Map, t.Houses[0])!;
            LayIron(t.Map, 100);
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.False(Marked(t.Map, hearth), "no stove without coke smelting");

            Town poor = OldTown(1, todayMean: 20f);
            Finish("CokeSmelting");
            LayIron(poor.Map, 30);
            Assert.Equal(0, HearthToStove.Tick(poor.Settlement, poor.Map));
            Assert.False(Marked(poor.Map, Hearth(poor.Map, poor.Houses[0])!), "a house is not left fireless waiting on iron the town lacks");
        }

        [Fact]
        public void A_house_keeps_its_fire_through_the_winter_and_is_swapped_when_it_warms()
        {
            Town t = OldTown(1, todayMean: -5f);
            Finish("CokeSmelting");
            LayIron(t.Map, 100);
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.False(Marked(t.Map, Hearth(t.Map, t.Houses[0])!), "nobody pulls out the fire in midwinter");
        }

        [Fact]
        public void Only_a_few_houses_are_between_a_hearth_and_a_stove_at_once()
        {
            Town t = OldTown(5, todayMean: 20f);
            Finish("CokeSmelting");
            LayIron(t.Map, 60 * 5 + 10);

            Assert.Equal(HearthToStove.SwapsUnderWay, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
            List<Thing> hearths = t.Houses.Select(h => Hearth(t.Map, h)!).ToList();
            Assert.Equal(HearthToStove.SwapsUnderWay, hearths.Count(h => Marked(t.Map, h)));

            // One comes down and its stove is built: the next house is taken up.
            Thing first = hearths.First(h => Marked(t.Map, h));
            Dwelling firstHouse = t.Houses[hearths.IndexOf(first)];
            first.Destroy();
            SettlementClimate.Tick(t.Settlement, t.Map);
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
            AtSpot(t.Map, firstHouse).OfType<Blueprint>().Single().ReplaceWithFrame().CompleteConstruction(NewHuman("Builder"));
            Assert.Equal(1, HearthToStove.Tick(t.Settlement, t.Map));
        }

        [Fact]
        public void A_hearth_marked_for_its_stove_is_still_marked_after_a_save_and_load()
        {
            Town t = OldTown(1, todayMean: 20f);
            Finish("CokeSmelting");
            LayIron(t.Map, 100);
            Assert.Equal(1, HearthToStove.Tick(t.Settlement, t.Map));

            string xml = Scribe.SaveToString(t.Map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Thing hearth = loaded.listerThings.ThingsOfDef(ShelterThingDefOf.Campfire).Single();
            Designation? mark = loaded.designationManager.DesignationOn(hearth, PlayerDesignationDefOf.Deconstruct);
            Assert.NotNull(mark);
            Assert.Equal(DesignationSource.Settlement, mark!.source);
        }
    }
}
