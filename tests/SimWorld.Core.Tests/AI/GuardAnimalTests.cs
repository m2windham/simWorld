using System.Linq;

using SimWorld.AI;
using SimWorld.AI.Group;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// Guard dogs (<see cref="AttackTargetsUtility.IsGuardAnimal"/>, lane L4): a tamed dog trained to obey goes out
    /// against raiders and maddened beasts near home, and a pack turns on it; livestock keeps to its pen and fights
    /// only when cornered. Before, every tamed animal charged a raider within 40 cells, a chicken included, and no
    /// tamed animal ever met a pack.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GuardAnimalTests : ContentTestBase
    {
        public GuardAnimalTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static ThingDef Race(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static (Faction Ours, Faction Theirs) Factions()
        {
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            return (ours, theirs);
        }

        private static Pawn Tame(CoreMap map, IntVec3 cell, Faction ours, string race, bool obeys)
        {
            var animal = new Pawn(Race(race), race);
            animal.faction = ours;
            if (obeys) animal.training.Train(TrainableDefOf.Obedience, null);
            GenSpawn.Spawn(animal, cell, map);
            return animal;
        }

        private static Pawn MadBeast(CoreMap map, IntVec3 cell)
        {
            var beast = new Pawn(Husky, "Beast");
            GenSpawn.Spawn(beast, cell, map);
            beast.mindState.manhunterUntilTick = Find.TickManager.TicksGame + GenDate.TicksPerDay;
            return beast;
        }

        private static Pawn Raider(CoreMap map, IntVec3 cell, Faction theirs)
        {
            Pawn p = NewHuman("Raider");
            p.faction = theirs;
            p.ageTracker.DebugSetAge(30f);
            p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Club")));
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Job? Fight(Pawn pawn) => new JobGiver_AIFightEnemies().TryIssueJobPackage(pawn).Job;

        [Fact]
        public void A_trained_dog_goes_for_a_maddened_beast_and_livestock_and_an_untrained_dog_do_not()
        {
            (Faction ours, Faction _) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn dog = Tame(map, new IntVec3(10, 0, 10), ours, "Husky", obeys: true);
            Pawn pup = Tame(map, new IntVec3(10, 0, 12), ours, "Husky", obeys: false);
            Pawn ox = Tame(map, new IntVec3(10, 0, 14), ours, "Muffalo", obeys: true);
            Pawn beast = MadBeast(map, new IntVec3(25, 0, 12));

            Assert.True(AttackTargetsUtility.IsGuardAnimal(dog));
            Assert.False(AttackTargetsUtility.IsGuardAnimal(pup));
            Assert.False(AttackTargetsUtility.IsGuardAnimal(ox));
            Assert.Same(beast, Fight(dog)?.targetA.Thing);
            Assert.Null(Fight(pup));
            Assert.Null(Fight(ox));
        }

        [Fact]
        public void A_pack_turns_on_the_guard_dog_nearest_it_and_the_index_agrees_with_the_whole_map()
        {
            (Faction ours, Faction _) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn dog = Tame(map, new IntVec3(20, 0, 10), ours, "Husky", obeys: true);
            Pawn ox = Tame(map, new IntVec3(24, 0, 10), ours, "Muffalo", obeys: true);
            Pawn farmer = NewHuman("Farmer");
            farmer.faction = ours;
            GenSpawn.Spawn(farmer, new IntVec3(5, 0, 10), map);
            Pawn beast = MadBeast(map, new IntVec3(26, 0, 10));

            Pawn? cached = AttackTargetFinder.BestAttackTarget(beast, CombatAITuning.TargetAcquireRadius);
            Pawn? full = AttackTargetFinder.BestAttackTargetUncached(beast, CombatAITuning.TargetAcquireRadius);
            Assert.Same(full, cached);
            Assert.Same(dog, cached);
            Assert.False(AttackTargetsUtility.HostileTo(beast, ox), "the pack leaves penned livestock alone");
        }

        [Fact]
        public void A_trained_dog_goes_for_a_raider_and_livestock_waits_to_be_cornered()
        {
            (Faction ours, Faction theirs) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn dog = Tame(map, new IntVec3(10, 0, 10), ours, "Husky", obeys: true);
            Pawn hen = Tame(map, new IntVec3(10, 0, 12), ours, "Chicken", obeys: false);
            Pawn ox = Tame(map, new IntVec3(10, 0, 14), ours, "Muffalo", obeys: true);
            Pawn raider = Raider(map, new IntVec3(25, 0, 12), theirs);
            LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, new[] { raider }.ToList());

            Assert.Same(raider, Fight(dog)?.targetA.Thing);
            Assert.Null(Fight(hen));
            Assert.Null(Fight(ox));

            // Cornered is cornered.
            ox.DeSpawn();
            GenSpawn.Spawn(ox, raider.Position + new IntVec3(-1, 0, 0), map);
            Assert.Same(raider, Fight(ox)?.targetA.Thing);
        }
    }
}
