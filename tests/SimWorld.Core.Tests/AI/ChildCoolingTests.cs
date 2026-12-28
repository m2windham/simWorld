using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A grown-up cools a small child with wet cloths in killing heat (<see cref="ChildCooling"/>,
    /// <see cref="WorkGiver_CoolChild"/>). On the VeryHot hands-off run on seed 99 a baby died on day 8 lying in the
    /// shade at 47 C: shade and rest left it at 38 against its safe 36. Pinned as behaviour: a cooled baby takes no
    /// heatstroke there and a dressed one sheds what it has, an uncooled one gets worse; kin go first; the keeper
    /// stays awake and leaves when the heat breaks; the job survives a save.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ChildCoolingTests : ContentTestBase
    {
        private const float DayEightAir = 47f;

        public ChildCoolingTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap ShadedMap(float air)
        {
            var map = new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = air };
            for (int x = 0; x < 16; x++)
            {
                for (int z = 0; z < 16; z++) map.roofGrid.SetRoof(new IntVec3(x, 0, z), RoofDefOf.RoofConstructed);
            }
            map.MapTick();
            return map;
        }

        private static Faction NewFaction()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Band", "F_Band");
            Find.FactionManager.Add(f);
            return f;
        }

        private static Pawn Adult(CoreMap map, Faction f, IntVec3 cell, string name = "Mother")
        {
            Pawn p = NewHuman(name);
            p.faction = f;
            p.needs.food!.CurLevel = p.needs.food.MaxLevel;
            p.needs.rest!.CurLevel = 1f;
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Pawn Baby(CoreMap map, Faction f, IntVec3 cell, Pawn? parent = null, bool shirt = false)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: f);
            baby.faction = f;
            if (parent != null) baby.relations.SetParents(parent.thingIDNumber, Pawn_RelationsTracker.None);
            if (shirt)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamed("Apparel_Shirt");
                baby.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def)));
            }
            GenSpawn.Spawn(baby, cell, map);
            Find.TickManager.DoSingleTick();
            Assert.True(KeptCloseUtility.IsWard(baby));
            return baby;
        }

        private static WorkGiver_CoolChild Giver() => (WorkGiver_CoolChild)DefDatabase<WorkGiverDef>.GetNamed("CoolChild").Worker;

        private static bool Cooling(Pawn keeper) => keeper.jobs.curDriver is JobDriver_CoolChild d && d.Cooling;

        private static void StartCooling(Pawn keeper, Pawn baby)
        {
            Job? job = Giver().JobOnThing(keeper, baby);
            Assert.NotNull(job);
            keeper.jobs.StartJob(job!);
            for (int i = 0; i < 400 && !Cooling(keeper); i++) RunTicks(1, keeper, baby);
            Assert.True(Cooling(keeper), "the keeper never reached the child");
        }

        private static float Heatstroke(Pawn p) => p.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke)?.Severity ?? 0f;

        private static void Heatstruck(Pawn p, float severity) =>
            HealthUtility.AdjustSeverity(p, TemperatureDefOf.Heatstroke, severity);

        [Fact]
        public void The_cooling_job_and_its_emergency_giver_load_from_content()
        {
            Assert.Empty(Content.Result.Errors);
            Assert.NotNull(ChildCoolingDefOf.CoolChild);
            WorkGiverDef def = DefDatabase<WorkGiverDef>.GetNamed("CoolChild");
            Assert.True(def.emergency, "a sleeping parent must be woken for a child in killing heat");
            Assert.IsType<WorkGiver_CoolChild>(def.Worker);
        }

        /// <summary>The day-8 baby: in the shade at 47 C, alone, it gets worse; with its mother cooling it, it does not.</summary>
        [Fact]
        public void A_baby_in_the_shade_at_47_C_gets_worse_alone_and_not_while_cooled()
        {
            CoreMap map = ShadedMap(DayEightAir);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2));
            Pawn cooled = Baby(map, f, new IntVec3(4, 0, 4), mother);
            Pawn alone = Baby(map, f, new IntVec3(13, 0, 13));
            Assert.True(ChildCooling.IsInHarmfulHeat(cooled), "shade and rest alone leave a baby in harmful heat at 47 C");
            Assert.True(Giver().HasJobOnThing(mother, cooled));
            StartCooling(mother, cooled);

            Assert.True(ChildCooling.IsBeingCooled(cooled));
            Assert.False(ChildCooling.IsBeingCooled(alone));
            Assert.True(HeatRelief.Degrees(cooled) >= HeatRelief.ShadeAndRestDegrees(cooled) + ChildCooling.SpongedDegrees - 0.01f);

            for (int i = 0; i < 300; i++)
            {
                TemperatureInjuryUtility.TemperatureInterval(cooled);
                TemperatureInjuryUtility.TemperatureInterval(alone);
            }
            Assert.True(Heatstroke(alone) > 0.05f, "alone " + Heatstroke(alone));
            Assert.Equal(0f, Heatstroke(cooled));
        }

        /// <summary>Wet and fanned in the shade, a dressed baby already heatstruck sheds it; the same baby left alone does not.</summary>
        [Fact]
        public void A_dressed_heatstruck_baby_sheds_heatstroke_while_cooled()
        {
            CoreMap map = ShadedMap(DayEightAir);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2));
            Pawn baby = Baby(map, f, new IntVec3(4, 0, 4), mother, shirt: true);
            Pawn alone = Baby(map, f, new IntVec3(13, 0, 13), shirt: true);
            Heatstruck(baby, 0.3f);
            Heatstruck(alone, 0.3f);
            StartCooling(mother, baby);
            for (int i = 0; i < 100; i++)
            {
                TemperatureInjuryUtility.TemperatureInterval(baby);
                TemperatureInjuryUtility.TemperatureInterval(alone);
            }
            Assert.True(Heatstroke(baby) < 0.25f, "cooled " + Heatstroke(baby));
            Assert.True(Heatstroke(alone) >= 0.3f, "alone " + Heatstroke(alone));
        }

        [Fact]
        public void Kin_go_first_and_anyone_once_the_child_shows_heatstroke()
        {
            CoreMap map = ShadedMap(DayEightAir);
            Faction f = NewFaction();
            Pawn neighbour = Adult(map, f, new IntVec3(10, 0, 2), "Neighbour");
            Pawn away = NewHuman("Mother");
            Pawn baby = Baby(map, f, new IntVec3(4, 0, 4), away);

            Assert.False(Giver().HasJobOnThing(neighbour, baby), "the family's chance first");
            Heatstruck(baby, 0.4f);
            Assert.True(Giver().HasJobOnThing(neighbour, baby), "anyone once it shows heatstroke");

            // The mother comes home: kin always may, but one grown-up to a child.
            away.faction = f;
            away.needs.food!.CurLevel = away.needs.food.MaxLevel;
            away.needs.rest!.CurLevel = 1f;
            GenSpawn.Spawn(away, new IntVec3(2, 0, 2), map);
            Assert.True(Giver().HasJobOnThing(away, baby));
            StartCooling(neighbour, baby);
            Assert.False(Giver().HasJobOnThing(away, baby), "one grown-up to a child");
        }

        [Fact]
        public void No_cooling_in_mild_air_and_none_from_an_exhausted_keeper()
        {
            CoreMap mild = ShadedMap(30f);
            Faction f = NewFaction();
            Pawn mother = Adult(mild, f, new IntVec3(2, 0, 2));
            Pawn baby = Baby(mild, f, new IntVec3(4, 0, 4), mother);
            Assert.False(ChildCooling.IsInHarmfulHeat(baby));
            Assert.False(Giver().HasJobOnThing(mother, baby));

            mild.outdoorTemperature = DayEightAir;
            mild.MapTick();
            Assert.True(Giver().HasJobOnThing(mother, baby));
            mother.needs.rest!.CurLevel = 0f;
            Assert.False(Giver().HasJobOnThing(mother, baby));
            Assert.True(Giver().ShouldSkip(mother));
        }

        [Fact]
        public void The_keeper_stays_awake_and_leaves_when_the_heat_breaks()
        {
            CoreMap map = ShadedMap(DayEightAir);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2));
            Pawn baby = Baby(map, f, new IntVec3(4, 0, 4), mother);
            StartCooling(mother, baby);
            RunTicks(200, mother, baby);
            Assert.True(Cooling(mother));
            Assert.False(mother.Asleep);

            map.outdoorTemperature = 25f;
            map.MapTick();
            RunTicks(200, mother, baby);
            Assert.False(Cooling(mother));
            Assert.False(ChildCooling.IsBeingCooled(baby));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_keeper_on_the_child()
        {
            CoreMap map = ShadedMap(DayEightAir);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2));
            Pawn baby = Baby(map, f, new IntVec3(4, 0, 4), mother);
            StartCooling(mother, baby);

            string xml = Scribe.SaveToString(map, "map");
            Find.TickManager.DeRegisterAllTickabilityFor(mother);
            Find.TickManager.DeRegisterAllTickabilityFor(baby);
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            // A Faction round-trips through the world's save, never a lone map's (as KeptCloseTests records).
            Assert.All(errors, e => Assert.Contains("Pawn.faction", e));
            Pawn loadedMother = loaded.mapPawns.AllPawns.Single(p => p.thingIDNumber == mother.thingIDNumber);
            Pawn loadedBaby = loaded.mapPawns.AllPawns.Single(p => p.thingIDNumber == baby.thingIDNumber);
            loadedMother.faction = f;
            loadedBaby.faction = f;

            Assert.Equal(ChildCoolingDefOf.CoolChild, loadedMother.jobs.curJob?.def);
            Assert.Same(loadedBaby, loadedMother.jobs.curJob!.GetTarget(TargetIndex.A).Thing);
            loaded.MapTick();
            for (int i = 0; i < 400 && !Cooling(loadedMother); i++) RunTicks(1, loadedMother, loadedBaby);
            Assert.True(Cooling(loadedMother), "the loaded mother did not take up cooling her baby again");
            Assert.True(ChildCooling.IsBeingCooled(loadedBaby));
        }
    }
}
