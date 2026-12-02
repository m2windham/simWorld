using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Research;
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
    /// Backlog item 10: an infant sleeps in its own family's house. It is not carried to a neighbour's bed because its
    /// own house is warm on a summer afternoon, it is brought home from one once home is fit for it, and a house whose
    /// baby lies elsewhere lights its own hearth so it can come home. In the 600-day seed-2025 arc a fifth of the hourly
    /// samples found a baby in another family's bed.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BabyHomeTests : ContentTestBase
    {
        public BabyHomeTests(CoreContentFixture content) : base(content)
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

        /// <summary>A generated tribal start with two of its households in finished House_Meso, as BabyShelterTests
        /// sets one up.</summary>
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
            v.FamilyA = families[0];
            v.FamilyB = families[1];
            DwellingDef meso = ShelterKit.Rung("House_Meso");
            v.HouseA = ShelterKit.RaiseOnPlot(v.Map, meso, v.FamilyA, v.Settlement.faction)!;
            v.HouseB = ShelterKit.RaiseOnPlot(v.Map, meso, v.FamilyB, v.Settlement.faction)!;
            return v;
        }

        private static Pawn BabyIn(Village v, int family, Thing bed)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: v.Settlement.faction);
            baby.relations.familyId = family;
            v.Settlement.AddCitizen(baby);
            GenSpawn.Spawn(baby, bed.GetSleepingSlotPos(), v.Map);
            v.Game.TickManager.DoSingleTick();
            Assert.True(baby.Downed && baby.InBed());
            return baby;
        }

        private static Pawn Member(Village v, int family) =>
            v.Settlement.Citizens.First(p => !p.Dead && p.Spawned && p.relations.familyId == family
                && p.ageTracker.CurLifeStage?.developmentalStage != DevelopmentalStage.Baby);

        private static RoomGroup Air(CoreMap map, Thing bed) => map.roomTracker.RoomAt(bed.GetSleepingSlotPos())!.Group;

        [Fact]
        public void A_baby_stays_home_in_a_warm_house_and_is_moved_only_when_the_heat_would_harm_it()
        {
            Village v = NewVillage("baby-home-warm");
            Thing own = v.HouseA.Beds(v.Map).First();
            Pawn baby = BabyIn(v, v.FamilyA, own);
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            FloatRange safe = TemperatureInjuryUtility.SafeTemperatureRange(baby);
            var giver = new WorkGiver_RescueDowned();
            Pawn neighbour = Member(v, v.FamilyB);

            // A hot afternoon: above comfort, short of harm. Nobody carries it out of its own house.
            Air(v.Map, own).temperature = comfy.max + 4f;
            Assert.False(BabySafetyUtility.NeedsMovingForTemperature(baby));
            Assert.False(giver.HasJobOnThing(neighbour, baby));

            // Heat that would give it heatstroke: now it is moved.
            Air(v.Map, own).temperature = safe.max + 2f;
            Assert.True(BabySafetyUtility.NeedsMovingForTemperature(baby));

            // Already taken by the heat, it sheds heatstroke only in comfortable air, so a warm room no longer will do.
            Air(v.Map, own).temperature = comfy.max + 4f;
            HealthUtility.AdjustSeverity(baby, TemperatureDefOf.Heatstroke, 0.05f);
            Assert.True(BabySafetyUtility.NeedsMovingForTemperature(baby));
        }

        [Fact]
        public void A_baby_in_a_neighbours_bed_is_carried_home_to_a_warm_house()
        {
            Village v = NewVillage("baby-home-back");
            Thing strangers = v.HouseB.Beds(v.Map).First();
            Pawn baby = BabyIn(v, v.FamilyA, strangers);
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            Air(v.Map, strangers).temperature = (comfy.min + comfy.max) / 2f;
            Air(v.Map, v.HouseA.Beds(v.Map).First()).temperature = comfy.max + 4f;

            var giver = new WorkGiver_RescueDowned();
            Pawn neighbour = Member(v, v.FamilyB);
            Assert.True(giver.HasJobOnThing(neighbour, baby), "a baby in a neighbour's bed was left there while its own house was only warm");
            Assert.Same(v.HouseA, DwellingUtility.DwellingOfBed(giver.JobOnThing(neighbour, baby)!.GetTarget(TargetIndex.B).Thing!));
        }

        [Fact]
        public void A_house_whose_baby_lies_elsewhere_lights_its_hearth_so_the_baby_can_come_home()
        {
            Village v = NewVillage("baby-home-hearth");
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("Fire"));
            v.Map.outdoorTemperature = 2f;
            Thing strangers = v.HouseB.Beds(v.Map).First();
            Pawn baby = BabyIn(v, v.FamilyA, strangers);
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            Air(v.Map, strangers).temperature = comfy.min + 3f;
            RoomGroup home = Air(v.Map, v.HouseA.Beds(v.Map).First());
            // Nobody of household A is at home: the only one who needs the house warm is its baby, away.
            foreach (Pawn p in v.Settlement.Citizens.Where(p => p.relations.familyId == v.FamilyA && p != baby && p.Spawned).ToList())
                p.DeSpawn();

            home.temperature = comfy.min - 6f;
            SettlementClimate.Tick(v.Settlement, v.Map);
            IntVec3 spot = v.HouseA.Spots(DwellingPartKind.HearthSpot).Single();
            if (v.Map.thingGrid.ThingsListAt(spot).OfType<Blueprint>().FirstOrDefault() is Blueprint bp)
                bp.ReplaceWithFrame().CompleteConstruction(Member(v, v.FamilyB));
            SettlementClimate.Tick(v.Settlement, v.Map);
            var fire = (ThingWithComps)v.Map.thingGrid.ThingsListAt(spot).First(t => ReferenceEquals(t.def, ShelterThingDefOf.Campfire));
            Assert.True(fire.GetComp<CompFlickable>()!.WantSwitchOn, "the empty house's hearth stayed out with its baby lying at a neighbour's");

            // Home warm again: nobody needs it lit.
            home.temperature = comfy.min + 8f;
            SettlementClimate.Tick(v.Settlement, v.Map);
            Assert.False(fire.GetComp<CompFlickable>()!.WantSwitchOn);
        }
    }
}
