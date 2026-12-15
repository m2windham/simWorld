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
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Backlog item 27: a lived-in house is kept at 18 to 21 C, as real homes are, not run up to the campfire's own
    /// 28 C ceiling while the switch waits for somebody to walk over and douse it. Pinned as the band and as a
    /// comparison with an untended fire, not as a heat curve.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HomeHeatBandTests : ContentTestBase
    {
        public HomeHeatBandTests(CoreContentFixture content) : base(content)
        {
        }

        private static void Finish(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        /// <summary>A roofed town house with a baby of its household lying in it at <paramref name="air"/>, on a
        /// map at <paramref name="outdoor"/>.</summary>
        private (Settlement, CoreMap, Dwelling, Pawn) HouseWithBaby(float outdoor, float air)
        {
            Finish("Fire", "WindbreakShelters", "Copper", "Windcatchers");
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = outdoor };
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Town", 0);
            Pawn a = NewHuman("A"), b = NewHuman("B");
            settlement.AddCitizen(a);
            settlement.AddCitizen(b);
            Find.FamilyManager.FoundHousehold(a, b, 0);
            Dwelling house = ShelterKit.Raise(map, ShelterKit.Rung("House_Chalco"), new IntVec3(8, 0, 10), householdId: a.relations.familyId);
            ShelterKit.Roof(map, house);
            map.MapTick();
            Pawn baby = NewHuman("Baby");
            baby.ageTracker.DebugSetAge(0.1f);
            baby.relations.familyId = house.householdId;
            settlement.AddCitizen(baby);
            GenSpawn.Spawn(baby, house.Beds(map).First().GetSleepingSlotPos(), map);
            Room(map, house).Group.temperature = air;
            return (settlement, map, house, baby);
        }

        private static Room Room(CoreMap map, Dwelling d) => map.roomTracker.RoomAt(d.Interior.First())!;

        private static ThingWithComps HearthOf(CoreMap map, Dwelling d) =>
            (ThingWithComps)map.thingGrid.ThingsListAt(d.Spots(DwellingPartKind.HearthSpot).Single())
                .First(t => ReferenceEquals(t.def, ShelterThingDefOf.Campfire));

        /// <summary>Builds the house's hearth and has the settlement light it for the cold baby.</summary>
        private static ThingWithComps LitHearth(Settlement settlement, CoreMap map, Dwelling house)
        {
            SettlementClimate.Tick(settlement, map);
            var bp = (Blueprint)map.thingGrid.ThingsListAt(house.Spots(DwellingPartKind.HearthSpot).Single()).First(t => t is Blueprint);
            bp.ReplaceWithFrame().CompleteConstruction(NewHuman("Builder"));
            SettlementClimate.Tick(settlement, map);
            ThingWithComps fire = HearthOf(map, house);
            Assert.True(fire.GetComp<CompFlickable>()!.WantSwitchOn, "the hearth was not lit for a cold baby");
            Assert.True(fire.GetComp<CompFlickable>()!.SwitchIsOn);
            return fire;
        }

        /// <summary>Runs the room for <paramref name="ticks"/> with the fire burning and nobody to douse it, and
        /// returns the warmest the room got.</summary>
        private static float Burn(CoreMap map, Dwelling house, ThingWithComps fire, int ticks)
        {
            float warmest = float.MinValue;
            for (int i = 0; i < ticks; i++)
            {
                Find.TickManager.DoSingleTick();
                map.MapTick();
                fire.GetComp<CompRefuelable>()!.Refuel(1f);
                warmest = System.Math.Max(warmest, Room(map, house).Temperature);
            }
            return warmest;
        }

        [Fact]
        public void A_tended_hearth_holds_the_house_at_the_top_of_the_home_band_where_an_untended_one_runs_on()
        {
            (Settlement settlement, CoreMap map, Dwelling house, _) = HouseWithBaby(outdoor: 10f, air: 12f);
            ThingWithComps fire = LitHearth(settlement, map, house);
            var heat = fire.GetComp<CompHeatPusherGated>()!;
            Assert.Equal(SettlementClimate.HomeHeatCeiling, heat.TendedMaxTemperature);

            // Six hours of a lit hearth that nobody switches off: the household stops feeding it at 21 C.
            float tended = Burn(map, house, fire, 6 * 2500);
            Assert.InRange(tended, SettlementClimate.HomeHeatCeiling - 2f, SettlementClimate.HomeHeatCeiling + 2f);

            // The same fire left to its own 28 C ceiling heats the same room well past what anyone lives at.
            heat.TendedMaxTemperature = float.NaN;
            float untended = Burn(map, house, fire, 6 * 2500);
            Assert.True(untended > SettlementClimate.HomeHeatCeiling + 3f, "the comparison is empty: an untended fire reached only " + untended);
        }

        [Fact]
        public void A_lit_hearth_goes_out_inside_the_home_band_and_a_babys_at_its_top()
        {
            (Settlement settlement, CoreMap map, Dwelling house, Pawn baby) = HouseWithBaby(outdoor: 10f, air: 12f);
            LitHearth(settlement, map, house);
            Assert.Equal(SettlementClimate.HomeHeatCeiling, SettlementClimate.WarmEnoughAt(baby, lit: true));
            foreach (Pawn p in settlement.Citizens)
            {
                // Read at home, out of the coat (heat lane): lit at the band's floor, fed to its top.
                float comfyMin = HomeHeat.HomeComfortMin(p);
                Assert.InRange(SettlementClimate.WarmEnoughAt(p, lit: false), comfyMin, System.Math.Max(comfyMin, SettlementClimate.HomeHeatFloor));
                Assert.InRange(SettlementClimate.WarmEnoughAt(p, lit: true),
                    System.Math.Max(comfyMin, SettlementClimate.HomeHeatFloor), System.Math.Max(comfyMin, SettlementClimate.HomeHeatCeiling));
                Assert.True(SettlementClimate.WarmEnoughAt(p, lit: true) > SettlementClimate.WarmEnoughAt(p, lit: false), "the thermostat has no dead band");
            }

            Room(map, house).Group.temperature = SettlementClimate.HomeHeatCeiling - 1f;
            SettlementClimate.Tick(settlement, map);
            Assert.True(HearthOf(map, house).GetComp<CompFlickable>()!.WantSwitchOn, "the hearth went out below the baby's band");
            Room(map, house).Group.temperature = SettlementClimate.HomeHeatCeiling + 0.5f;
            SettlementClimate.Tick(settlement, map);
            Assert.False(HearthOf(map, house).GetComp<CompFlickable>()!.WantSwitchOn, "the hearth kept burning in a warm house");
        }

        [Fact]
        public void A_hearths_tended_ceiling_round_trips_through_Scribe()
        {
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 0f };
            var fire = (ThingWithComps)GenSpawn.Spawn(ThingMaker.MakeThing(ShelterThingDefOf.Campfire), new IntVec3(5, 0, 5), map);
            fire.GetComp<CompHeatPusherGated>()!.TendedMaxTemperature = SettlementClimate.HomeHeatCeiling;
            var cooler = (ThingWithComps)GenSpawn.Spawn(ThingMaker.MakeThing(ShelterThingDefOf.PassiveCooler), new IntVec3(10, 0, 10), map);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            var again = (ThingWithComps)loaded.listerThings.ThingsOfDef(ShelterThingDefOf.Campfire).Single();
            Assert.Equal(SettlementClimate.HomeHeatCeiling, again.GetComp<CompHeatPusherGated>()!.TendedMaxTemperature);
            var coolerAgain = (ThingWithComps)loaded.listerThings.ThingsOfDef(ShelterThingDefOf.PassiveCooler).Single();
            Assert.True(float.IsNaN(coolerAgain.GetComp<CompHeatPusherGated>()!.TendedMaxTemperature));
        }
    }
}
