using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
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
    /// Heat lane: once a town can make iron stoves, the open hearths of its older houses are replaced by them in place,
    /// as building work and a few houses at a time, the old fire burning until the stove is in (<see cref="HearthToStove"/>).
    /// Before, the stove went only to a hearth spot standing empty, so every first-age hearth burned on to the end of
    /// the arc.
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

        private static void LayIron(CoreMap map, int count)
        {
            Thing stack = ThingMaker.MakeThing(Def("Iron"));
            stack.stackCount = count;
            GenSpawn.Spawn(stack, new IntVec3(2, 0, 25), map);
        }

        private static Blueprint? StoveOrder(CoreMap map, Dwelling d) =>
            AtSpot(map, d).OfType<Blueprint>().FirstOrDefault(b => ReferenceEquals(b.EntityToBuild, HeatThingDefOf.IronStove));

        [Theory]
        [InlineData(20f)]
        [InlineData(-5f)]
        public void An_old_hearth_burns_on_until_the_iron_stove_ordered_over_it_is_built(float todayMean)
        {
            Town t = OldTown(1, todayMean);
            Dwelling house = t.Houses[0];
            Finish("CokeSmelting");
            LayIron(t.Map, 100);

            Assert.Equal(1, HearthToStove.Tick(t.Settlement, t.Map));
            Blueprint? order = StoveOrder(t.Map, house);
            Assert.True(order != null, "a stove is planned over the old hearth");
            Thing hearth = Hearth(t.Map, house)!;
            Assert.Same(ShelterThingDefOf.Campfire, hearth.def);
            Assert.Same(hearth, GenConstruct.ThingToReplace(order!));

            // While it waits the household's fire is still the hearth, tended as before.
            SettlementClimate.Tick(t.Settlement, t.Map);
            Assert.Same(hearth, Hearth(t.Map, house));
            Assert.False(hearth.Destroyed);

            // Built: the hearth comes down in the same moment the stove goes in.
            order!.ReplaceWithFrame().CompleteConstruction(NewHuman("Builder"));
            Assert.True(hearth.Destroyed);
            Thing stove = Hearth(t.Map, house)!;
            Assert.Same(HeatThingDefOf.IronStove, stove.def);
            SettlementClimate.Tick(t.Settlement, t.Map);
            Assert.Equal(SettlementClimate.HomeHeatCeiling, ((ThingWithComps)stove).GetComp<CompHeatPusherGated>()!.TendedMaxTemperature);

            // A stove is never swapped again.
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
        }

        /// <summary>The town's works come before a stove: while a generator's site waits for steel the town does not
        /// hold, no stove is ordered over an old hearth, and once the steel is to hand the stoves come again. Seed 101,
        /// with no ore of its own, put 840 of its 1,070 iron into 14 stoves while its generator waited for 100 steel from
        /// day 570 to the end of the arc.</summary>
        [Fact]
        public void No_stove_is_ordered_while_a_works_site_waits_for_metal_the_town_lacks()
        {
            Town t = OldTown(1, todayMean: 20f);
            Finish("CokeSmelting");
            LayIron(t.Map, 100);
            ThingDef generator = Def("WoodFiredGenerator");
            Assert.True(generator.costList!.Any(c => c.thingDef.defName == "Steel"), "precondition: the generator is built of steel");
            GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(generator)!), new IntVec3(2, 0, 2), t.Map);

            Assert.True(HearthToStove.WorksShortOfMetal(t.Map));
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.Null(StoveOrder(t.Map, t.Houses[0]));

            // The steel comes in: the works are covered, and the stove follows.
            Thing steel = ThingMaker.MakeThing(Def("Steel"));
            steel.stackCount = 100;
            GenSpawn.Spawn(steel, new IntVec3(3, 0, 25), t.Map);
            Assert.False(HearthToStove.WorksShortOfMetal(t.Map));
            Assert.Equal(1, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.NotNull(StoveOrder(t.Map, t.Houses[0]));
        }

        [Fact]
        public void Without_the_research_the_hearth_stays()
        {
            Town t = OldTown(1, todayMean: 20f);
            LayIron(t.Map, 100);
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.Null(StoveOrder(t.Map, t.Houses[0]));
        }

        /// <summary>A town whose iron is all spoken for still orders its stoves, and the order asks the smelters for
        /// the iron, while the old fire burns on: on the Cold seed 12 arc no iron ever lay idle, so a stove waiting for
        /// idle iron never came.</summary>
        [Fact]
        public void A_stove_ordered_with_no_iron_to_hand_asks_the_smelters_for_it()
        {
            Town t = OldTown(1, todayMean: 20f);
            Finish("CokeSmelting");
            Assert.Equal(0, SimWorld.Crafting.MaterialLadder.OnMap(t.Map, Def("Iron")));

            Assert.Equal(1, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.NotNull(StoveOrder(t.Map, t.Houses[0]));
            Dictionary<ThingDef, int> wanted = SimWorld.Crafting.MaterialLadder.ConstructionMetalWanted(t.Map);
            Assert.True(wanted.TryGetValue(Def("Iron"), out int iron) && iron >= 60, "the stove's iron is in the smelting plan");
            Assert.Same(ShelterThingDefOf.Campfire, Hearth(t.Map, t.Houses[0])!.def);
        }

        [Fact]
        public void Only_a_few_houses_wait_on_a_stove_at_once()
        {
            Town t = OldTown(5, todayMean: 20f);
            Finish("CokeSmelting");
            LayIron(t.Map, 400);

            Assert.Equal(HearthToStove.SwapsUnderWay, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
            List<Dwelling> ordered = t.Houses.Where(h => StoveOrder(t.Map, h) != null).ToList();
            Assert.Equal(HearthToStove.SwapsUnderWay, ordered.Count);

            // One stove goes in: the next house is taken up.
            StoveOrder(t.Map, ordered[0])!.ReplaceWithFrame().CompleteConstruction(NewHuman("Builder"));
            Assert.Equal(1, HearthToStove.Tick(t.Settlement, t.Map));
            Assert.Equal(HearthToStove.SwapsUnderWay, t.Houses.Count(h => StoveOrder(t.Map, h) != null));
        }

        [Fact]
        public void A_house_about_to_be_pulled_down_gets_no_stove()
        {
            Town t = OldTown(1, todayMean: 20f);
            Finish("CokeSmelting");
            t.Houses[0].beingDemolished = true;
            Assert.Equal(0, HearthToStove.Tick(t.Settlement, t.Map));
        }

        [Fact]
        public void A_stove_ordered_over_a_hearth_still_replaces_it_after_a_save_and_load()
        {
            Town t = OldTown(1, todayMean: 20f);
            Finish("CokeSmelting");
            Assert.Equal(1, HearthToStove.Tick(t.Settlement, t.Map));

            string xml = Scribe.SaveToString(t.Map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Thing hearth = loaded.listerThings.ThingsOfDef(ShelterThingDefOf.Campfire).Single();
            Blueprint order = loaded.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Single(b => ReferenceEquals(b.EntityToBuild, HeatThingDefOf.IronStove));
            Assert.Equal(hearth.Position, order.Position);
            Assert.Same(hearth, GenConstruct.ThingToReplace(order));
            Assert.True(HearthToStove.StoveSiteAt(loaded, hearth.Position));
        }
    }
}
