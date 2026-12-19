using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Conditions;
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
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// Warmth after a quake (warmth lane). In the 600-day 40/201 arc on integ-r15 a late quake left houses damaged in a
    /// frost. Six babies then froze in their own beds over the next thirty hours. Every damaged house had been skipped by
    /// the thermostat, so its hearth stayed cold even in a room that still stood sealed. No bed anywhere was fully safe,
    /// so nobody carried the babies anywhere. A RimWorld player keeps a fire in the room that stands, and carries a baby
    /// to the warmest place there is.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WarmthTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public WarmthTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private sealed class Village
        {
            public Game Game = null!;
            public Settlement Settlement = null!;
            public CoreMap Map = null!;
            public int First, Second;
        }

        /// <summary>A generated tribal start in a cold snap held for <paramref name="days"/>, with two households.</summary>
        private static Village NewWinterVillage(string seed, int days)
        {
            var v = new Village
            {
                Game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20),
            };
            v.Settlement = v.Game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(v.Settlement.tile);
            v.Map = v.Settlement.InteriorMap!;
            Run(v.Game, 2 * ConstructionInitiativeTuning.IntervalTicks);
            List<int> families = DwellingUtility.Households(v.Settlement).Keys.ToList();
            Assert.True(families.Count >= 2, "the band has fewer than two households");
            v.First = families[0];
            v.Second = families[1];
            int lerp = GameCondition_TemperatureOffset.LerpTicks;
            v.Map.gameConditionManager.RegisterCondition(
                GameConditionMaker.MakeCondition(DefDatabase<GameConditionDef>.GetNamed("ColdSnap"), days * GenDate.TicksPerDay + 2 * lerp));
            Run(v.Game, lerp);
            return v;
        }

        private static Dwelling House(Village v, int family)
        {
            Dwelling house = ShelterKit.RaiseOnPlot(v.Map, ShelterKit.Rung("House_Meso"), family, v.Settlement.faction)!;
            Assert.NotNull(house);
            return house;
        }

        private static Thing Hearth(Village v, Dwelling house, float fuel)
        {
            IntVec3 spot = house.Spots(DwellingPartKind.HearthSpot).First();
            Thing hearth = ThingMaker.MakeThing(ShelterThingDefOf.Campfire);
            hearth.SetFaction(v.Settlement.faction);
            GenSpawn.Spawn(hearth, spot, v.Map, Rot4.North);
            CompRefuelable tank = ((ThingWithComps)hearth).GetComp<CompRefuelable>()!;
            tank.ConsumeFuel(tank.Fuel);
            if (fuel > 0f) tank.Refuel(fuel);
            return hearth;
        }

        /// <summary>Knocks down a wall that borders the house's inside (not a corner), as a quake does, and lets the
        /// rooms rebuild: the house is open to the outdoors.</summary>
        private static void KnockDownWall(Village v, Dwelling house)
        {
            IntVec3 wall = house.Parts.First(p => p.Kind == DwellingPartKind.Wall
                && GenAdj.CellsAdjacentCardinal(p.Cell).Any(house.InteriorContains)).Cell;
            v.Map.edificeGrid[wall]!.Destroy();
            Run(v.Game, 1);
        }

        private static bool Lit(Thing hearth) => ((ThingWithComps)hearth).GetComp<CompFlickable>()!.WantSwitchOn;

        private static Pawn Newborn(Village v, int family, IntVec3 cell)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: v.Settlement.faction);
            baby.relations.familyId = family;
            v.Settlement.AddCitizen(baby);
            GenSpawn.Spawn(baby, cell, v.Map);
            Run(v.Game, 1);
            Assert.True(baby.Downed, "a newborn is downed by its life stage");
            return baby;
        }

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private static RoomGroup RoomOf(Village v, IntVec3 c) => v.Map.roomTracker.RoomAt(c)!.Group;

        /// <summary>
        /// A baby in its own bed in a house a quake has opened, in a frost. Nowhere is fully safe for it: the only
        /// standing house is sealed but unheated, colder than a baby's comfort, with no fuel in its hearth. The baby is
        /// still carried to that house's bed, the warmest place there is, rather than left where it lies.
        /// </summary>
        [Fact]
        public void A_cold_baby_in_a_damaged_house_goes_to_the_warmest_bed_when_none_is_safe()
        {
            Village v = NewWinterVillage("warmth-warmest", 2);
            Dwelling sealedHouse = House(v, v.First);
            Hearth(v, sealedHouse, 0f);
            Dwelling opened = House(v, v.Second);
            KnockDownWall(v, opened);
            Assert.False(opened.IsComplete(v.Map));

            Thing own = opened.Beds(v.Map).First();
            Pawn baby = Newborn(v, v.Second, own.GetSleepingSlotPos());
            Assert.True(baby.InBed() && DwellingUtility.IsOwnHomeBed(baby, own));
            Pawn carer = v.Settlement.Citizens.First(p => p.Spawned && !p.Downed && p.ageTracker.CurLifeStage?.developmentalStage == DevelopmentalStage.Adult);

            // The sealed house stands at 8 C: warmer than the opened one, below the baby's comfortable minimum.
            RoomGroup warmRoom = RoomOf(v, sealedHouse.Beds(v.Map).First().GetSleepingSlotPos());
            Assert.False(warmRoom.UsesOutdoorTemperature);
            warmRoom.temperature = 8f;
            float here = TemperatureInjuryUtility.AmbientTemperature(baby);
            float comfyMin = TemperatureInjuryUtility.ComfortableTemperatureRange(baby).min;
            output.WriteLine("opened house air " + here.ToString("0.0") + ", sealed house air 8, comfyMin " + comfyMin);
            Assert.True(here + BabySafetyUtility.WarmerByAtLeast <= 8f && 8f < comfyMin, "the scene is not cold enough");

            // The generated village may have raised other walled rooms with beds (a dormitory, an early hut), and how
            // warm they still are depends on the world the seed drew. The scene is two houses, so every other room is
            // held as cold as the opened house: the sealed house is then the one warmer place, whatever else stands.
            foreach (Thing other in v.Map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed))
            {
                IntVec3 slot = other.GetSleepingSlotPos();
                if (sealedHouse.InteriorContains(other.Position) || opened.InteriorContains(other.Position)) continue;
                RoomGroup room = RoomOf(v, slot);
                if (!room.UsesOutdoorTemperature) room.temperature = here;
            }
            Assert.True(BabySafetyUtility.NeedsMovingForTemperature(baby));
            Assert.Null(BabySafetyUtility.SafeBedFor(baby, carer));

            Thing? bed = WorkGiver_RescueDowned.BedFor(baby, carer);
            Assert.NotNull(bed);
            Assert.True(sealedHouse.InteriorContains(bed!.Position), "the baby was not sent to the warmest bed: " + bed.Position);
            Assert.True(new WorkGiver_RescueDowned().HasJobOnThing(carer, baby), "nobody is offered the carry");

            // Nowhere warmer by the margin: it is left in its bed, not shuffled to a bed no warmer.
            warmRoom.temperature = here + BabySafetyUtility.WarmerByAtLeast / 2f;
            Assert.Null(WorkGiver_RescueDowned.BedFor(baby, carer));
        }

        /// <summary>
        /// A house a quake has damaged but whose room still stands sealed (a bed is gone, the walls stand): its hearth
        /// stays on the thermostat, is lit for the cold baby in it, and warms the room. The same house with a wall down
        /// is open to the sky, and its hearth is not lit.
        /// </summary>
        [Fact]
        public void The_sealed_room_of_a_damaged_house_keeps_its_fire_and_an_open_one_does_not()
        {
            Village v = NewWinterVillage("warmth-damaged", 2);
            Dwelling house = House(v, v.First);
            Thing hearth = Hearth(v, house, 20f);
            List<Thing> beds = house.Beds(v.Map);
            Assert.True(beds.Count >= 2);
            beds[0].Destroy();
            Run(v.Game, 1); // the rooms are rebuilt on the tick
            Assert.False(house.IsComplete(v.Map));
            IntVec3 inside = beds[1].GetSleepingSlotPos();
            Assert.False(RoomOf(v, inside).UsesOutdoorTemperature, "losing a bed opened the room");

            Pawn baby = Newborn(v, v.First, inside);
            float outdoors = v.Map.outdoorTemperature;
            Assert.True(TemperatureInjuryUtility.AmbientTemperature(baby) < TemperatureInjuryUtility.ComfortableTemperatureRange(baby).min);

            SettlementClimate.Tick(v.Settlement, v.Map);
            Assert.True(Lit(hearth), "the hearth of the damaged house's sealed room was not lit");
            Assert.True(SettlementClimate.WillWarm(v.Map, beds[1]), "the sealed room's bed is not counted as warmed");
            Run(v.Game, 6 * GenDate.TicksPerHour);
            float air = RotUtility.AmbientTemperatureAt(v.Map, inside);
            output.WriteLine("outdoors " + outdoors.ToString("0.0") + ", room after 6 h " + air.ToString("0.0"));
            Assert.True(air > v.Map.outdoorTemperature + 10f, "the fire did not warm the room: " + air);

            // A wall down: the room is the outdoors, the fire would warm the sky.
            KnockDownWall(v, house);
            Assert.True(RoomOf(v, inside).UsesOutdoorTemperature);
            SettlementClimate.Tick(v.Settlement, v.Map);
            Assert.False(Lit(hearth), "the hearth of an open room was left burning");
            Assert.False(SettlementClimate.WillWarm(v.Map, beds[1]));
        }

        /// <summary>
        /// The same damaged house with nothing in its hearth's tank and wood lying on the map: once the thermostat lights
        /// the hearth for the cold baby, a hauler fills it (RimWorld: <c>WorkGiver_Refuel</c>; the wiki's Campfire page,
        /// read: "Fuel is delivered to the campfire by a haulers as long as refueling is enabled"), and the room warms.
        /// </summary>
        [Fact]
        public void An_empty_hearth_in_a_damaged_house_is_refuelled_from_wood_on_the_map()
        {
            Village v = NewWinterVillage("warmth-refuel", 2);
            Dwelling house = House(v, v.First);
            Thing hearth = Hearth(v, house, 0f);
            CompRefuelable tank = ((ThingWithComps)hearth).GetComp<CompRefuelable>()!;
            List<Thing> beds = house.Beds(v.Map);
            beds[0].Destroy();
            Run(v.Game, 1);
            Assert.False(house.IsComplete(v.Map));
            IntVec3 inside = beds[1].GetSleepingSlotPos();
            Assert.False(RoomOf(v, inside).UsesOutdoorTemperature);
            Pawn baby = Newborn(v, v.First, inside);
            // The cold baby, made so from the start (minor hypothermia, from 0.2 in Hediffs_Temperature.xml): the
            // thermostat lights its family's hearth for it (SettlementClimate.SomeoneHomeIsCold). Left to the night,
            // whether the baby reached that stage within 12 h hung on where everyone else happened to be working, so
            // the test asked the weather rather than the refuelling.
            Hediff cold = HediffMaker.MakeHediff(TemperatureDefOf.Hypothermia, baby);
            cold.Severity = 0.25f;
            baby.health.AddHediff(cold);

            ThingDef log = DefDatabase<ThingDef>.GetNamed("WoodLog");
            Pawn walker = v.Settlement.Citizens.First(p => p.Spawned && !p.Downed);
            IntVec3 pile = v.Map.AllCells.OrderBy(c => (c - inside).LengthHorizontalSquared)
                .First(c => !house.footprint.Contains(c) && GenGrid.Standable(c, v.Map) && v.Map.thingGrid.ThingsListAt(c).Count == 0
                    && Reachability.CanReach(walker, new LocalTargetInfo(c), PathEndMode.Touch));
            Thing wood = ThingMaker.MakeThing(log);
            wood.stackCount = 60;
            GenSpawn.Spawn(wood, pile, v.Map);
            Assert.Equal(0f, tank.Fuel);

            int filledAt = -1;
            for (int hour = 0; hour < 12 && filledAt < 0; hour++)
            {
                Run(v.Game, GenDate.TicksPerHour);
                if (tank.Fuel > 0f) filledAt = hour;
            }
            output.WriteLine("refuelled at h" + filledAt + ", fuel " + tank.Fuel.ToString("0.0") + ", lit " + Lit(hearth)
                + ", room " + RotUtility.AmbientTemperatureAt(v.Map, inside).ToString("0.0") + ", out " + v.Map.outdoorTemperature.ToString("0.0"));
            Assert.True(filledAt >= 0, "nobody refuelled the lit hearth of the damaged house within 12 h");
        }
    }
}
