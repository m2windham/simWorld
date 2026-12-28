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
    /// Backlog 94, Dec 28: a baby is wrapped in a spare garment from the stores (<see cref="WorkGiver_DressBaby"/>).
    /// Before, every baby went naked until it could walk, though the tailor made it a shirt, and babies were the first
    /// to die in every cold snap and heat wave. Pinned as behaviour: a grown-up wraps a naked baby and the wrap keeps it
    /// warmer; nobody swaddles a baby in armour; a dressed baby gets no second garment where it has one; a walking child
    /// dresses itself in the town's clothes.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DressBabyTests : ContentTestBase
    {
        public DressBabyTests(CoreContentFixture content) : base(content)
        {
            Ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Find.FactionManager.Add(Ours);
        }

        private Faction Ours { get; }

        private static WorkGiver_DressBaby Giver => (WorkGiver_DressBaby)DefDatabase<WorkGiverDef>.GetNamed("DressBabies").Worker;

        private static CoreMap NewMap() => new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 20f };

        private static ThingWithComps Make(string def)
        {
            ThingDef d = DefDatabase<ThingDef>.GetNamed(def);
            return (ThingWithComps)ThingMaker.MakeThing(d, GenStuff.DefaultStuffFor(d));
        }

        private static ThingWithComps Spare(CoreMap map, string def, int x = 8)
        {
            ThingWithComps t = Make(def);
            GenSpawn.Spawn(t, new IntVec3(x, 0, 2), map);
            return t;
        }

        private Pawn Carer(CoreMap map, string name = "Carer")
        {
            Pawn carer = NewHuman(name);
            carer.faction = Ours;
            GenSpawn.Spawn(carer, new IntVec3(2, 0, 2), map);
            return carer;
        }

        private Pawn Baby(CoreMap map)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: Ours);
            baby.faction = Ours;
            GenSpawn.Spawn(baby, new IntVec3(15, 0, 15), map);
            Find.TickManager.DoSingleTick();
            Assert.True(baby.Downed);
            return baby;
        }

        private static void RunJob(Pawn carer, Job job, System.Func<bool> done)
        {
            carer.jobs!.StartJob(job);
            for (int i = 0; i < 4000 && !done(); i++) RunTicks(1, carer);
        }

        [Fact]
        public void The_giver_loads_from_content_as_everyday_chores()
        {
            Assert.Empty(Content.Result.Errors);
            WorkGiverDef def = DefDatabase<WorkGiverDef>.GetNamed("DressBabies");
            Assert.IsType<WorkGiver_DressBaby>(def.Worker);
            Assert.Equal("BasicWorker", def.workType.defName);
        }

        [Fact]
        public void A_grown_up_wraps_a_naked_baby_in_a_spare_robe_and_it_is_warmer_for_it()
        {
            CoreMap map = NewMap();
            Pawn baby = Baby(map);
            float nakedMin = TemperatureInjuryUtility.ComfortableTemperatureRange(baby).min;
            float nakedMax = TemperatureInjuryUtility.ComfortableTemperatureRange(baby).max;
            ThingWithComps robe = Spare(map, "Apparel_TribalRobe");
            Pawn carer = Carer(map);

            Assert.True(Giver.HasJobOnThing(carer, baby));
            Job job = Giver.JobOnThing(carer, baby)!;
            Assert.Same(DressPatientJobDefOf.DressPatient, job.def);
            Assert.Same(robe, job.GetTarget(TargetIndex.B).Thing);
            RunJob(carer, job, () => baby.apparel.WornApparel.Contains(robe));

            Assert.Contains(robe, baby.apparel.WornApparel);
            Assert.Null(carer.carryTracker.CarriedThing);
            FloatRange dressed = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            Assert.True(dressed.min < nakedMin, "wrapped, the cold harms it later: " + dressed.min + " vs " + nakedMin);
            Assert.True(dressed.max > nakedMax, "and the heat too: " + dressed.max + " vs " + nakedMax);
            Assert.False(Giver.HasJobOnThing(carer, baby), "wrapped: nothing more on that layer");
        }

        [Fact]
        public void Nobody_swaddles_a_baby_in_armour_and_a_child_is_not_a_carer()
        {
            CoreMap map = NewMap();
            Pawn baby = Baby(map);
            Spare(map, "Apparel_HideArmor");
            Pawn carer = Carer(map);
            Assert.Null(WorkGiver_DressBaby.FindWrapFor(carer, baby));
            Assert.False(Giver.HasJobOnThing(carer, baby));

            Spare(map, "Apparel_Shirt", 10);
            Pawn child = Carer(map, "Child");
            child.ageTracker.DebugSetAge(7f);
            Assert.True(Giver.HasJobOnThing(carer, baby));
            Assert.False(Giver.HasJobOnThing(child, baby));
        }

        [Fact]
        public void A_baby_wearing_a_shirt_gets_a_robe_over_it_but_no_second_shirt()
        {
            CoreMap map = NewMap();
            Pawn baby = Baby(map);
            baby.apparel.Wear(Make("Apparel_Shirt"));
            Spare(map, "Apparel_Shirt");
            Pawn carer = Carer(map);
            Assert.Null(WorkGiver_DressBaby.FindWrapFor(carer, baby));

            ThingWithComps robe = Spare(map, "Apparel_TribalRobe", 10);
            Assert.Same(robe, WorkGiver_DressBaby.FindWrapFor(carer, baby));
        }

        [Fact]
        public void A_walking_child_dresses_itself_in_the_towns_clothes()
        {
            CoreMap map = NewMap();
            Pawn child = Carer(map, "Child");
            child.ageTracker.DebugSetAge(6f);
            ThingWithComps robe = Spare(map, "Apparel_TribalRobe");
            Job? job = new JobGiver_OptimizeApparel().TryIssueJobPackage(child).Job;
            Assert.NotNull(job);
            Assert.Same(robe, job!.targetA.Thing);
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_babys_wrap()
        {
            CoreMap map = NewMap();
            Pawn baby = Baby(map);
            ThingWithComps robe = Spare(map, "Apparel_TribalRobe");
            Pawn carer = Carer(map);
            RunJob(carer, Giver.JobOnThing(carer, baby)!, () => baby.apparel.WornApparel.Contains(robe));

            string xml = Scribe.SaveToString(map, "map");
            Find.TickManager.DeRegisterAllTickabilityFor(carer);
            Find.TickManager.DeRegisterAllTickabilityFor(baby);
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.All(errors, e => Assert.Contains("Pawn.faction", e));
            Pawn loadedBaby = loaded.mapPawns.AllPawns.Single(p => p.thingIDNumber == baby.thingIDNumber);
            Assert.Contains(loadedBaby.apparel.WornApparel, a => a.def.defName == "Apparel_TribalRobe");
        }
    }
}
