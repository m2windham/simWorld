using System.Linq;

using SimWorld.AI;
using SimWorld.AI.Group;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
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
    /// Guard dogs (<see cref="AttackTargetsUtility.IsGuardAnimal"/>, lane L4): a grown, tamed dog goes out against
    /// raiders and maddened beasts inside the town's home area, and a pack turns on it; livestock runs from danger and
    /// fights only when cornered, and a pack goes for it too. Before, every tamed animal charged a raider within 40
    /// cells, a chicken included, no tamed animal ever met a pack, and livestock never ran.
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

        private static Pawn Tame(CoreMap map, IntVec3 cell, Faction ours, string race, float age = 3f)
        {
            var animal = new Pawn(Race(race), race);
            animal.faction = ours;
            animal.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(animal, cell, map);
            return animal;
        }

        private static Pawn MadBeast(CoreMap map, IntVec3 cell)
        {
            var beast = new Pawn(Husky, "Beast");
            beast.ageTracker.DebugSetAge(3f);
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

        private static Job? Flee(Pawn pawn) => new JobGiver_AnimalFlee().TryIssueJobPackage(pawn).Job;

        [Fact]
        public void A_grown_dog_goes_for_a_maddened_beast_and_livestock_and_a_pup_do_not()
        {
            (Faction ours, Faction _) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn dog = Tame(map, new IntVec3(10, 0, 10), ours, "Husky");
            Pawn pup = Tame(map, new IntVec3(10, 0, 12), ours, "Husky", age: 0.3f);
            Pawn ox = Tame(map, new IntVec3(10, 0, 14), ours, "Muffalo");
            Pawn beast = MadBeast(map, new IntVec3(25, 0, 12));

            Assert.True(AttackTargetsUtility.IsGuardAnimal(dog));
            Assert.False(AttackTargetsUtility.IsGuardAnimal(pup));
            Assert.False(AttackTargetsUtility.IsGuardAnimal(ox));
            Assert.False(AttackTargetsUtility.IsGuardAnimal(beast), "a wild beast guards nothing");
            Assert.Same(beast, Fight(dog)?.targetA.Thing);
            Assert.Null(Fight(pup));
            Assert.Null(Fight(ox));
        }

        [Fact]
        public void A_pack_goes_for_the_dogs_and_the_stock_and_the_stock_runs()
        {
            (Faction ours, Faction _) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn dog = Tame(map, new IntVec3(20, 0, 10), ours, "Husky");
            Pawn ox = Tame(map, new IntVec3(30, 0, 10), ours, "Muffalo");
            Pawn beast = MadBeast(map, new IntVec3(24, 0, 10));

            Assert.True(AttackTargetsUtility.HostileTo(beast, ox));
            Assert.True(AttackTargetsUtility.HostileTo(beast, dog));
            foreach (Pawn searcher in new[] { beast, dog, ox })
            {
                Assert.Same(AttackTargetFinder.BestAttackTargetUncached(searcher, CombatAITuning.TargetAcquireRadius),
                    AttackTargetFinder.BestAttackTarget(searcher, CombatAITuning.TargetAcquireRadius));
            }
            Assert.Same(dog, AttackTargetFinder.BestAttackTarget(beast, CombatAITuning.TargetAcquireRadius));

            Job? run = Flee(ox);
            Assert.NotNull(run);
            Assert.True((run!.targetA.Cell - beast.Position).LengthHorizontal > (ox.Position - beast.Position).LengthHorizontal, "the ox ran toward the beast");
            Assert.Null(Flee(dog));
        }

        [Fact]
        public void A_grown_dog_goes_for_a_raider_inside_the_home_area_and_livestock_runs()
        {
            (Faction ours, Faction theirs) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            for (int x = 0; x < 30; x++)
                for (int z = 0; z < 30; z++) map.areaManager.Home[new IntVec3(x, 0, z)] = true;
            Pawn dog = Tame(map, new IntVec3(10, 0, 10), ours, "Husky");
            Pawn hen = Tame(map, new IntVec3(10, 0, 12), ours, "Chicken");
            Pawn raider = Raider(map, new IntVec3(40, 0, 12), theirs);
            LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, new[] { raider }.ToList());

            Assert.Null(Fight(dog));
            raider.DeSpawn();
            GenSpawn.Spawn(raider, new IntVec3(25, 0, 12), map);
            Assert.Same(raider, Fight(dog)?.targetA.Thing);
            Assert.Null(Fight(hen));

            // The hen runs once the raider is near, and is cornered only at arm's length.
            raider.DeSpawn();
            GenSpawn.Spawn(raider, hen.Position + new IntVec3(5, 0, 0), map);
            Assert.NotNull(Flee(hen));
            raider.DeSpawn();
            GenSpawn.Spawn(raider, hen.Position + new IntVec3(1, 0, 0), map);
            Assert.Same(raider, Fight(hen)?.targetA.Thing);
        }

        [Fact]
        public void A_dog_goes_for_cattle_thieves_and_the_herd_does_not_run_from_them()
        {
            (Faction ours, Faction theirs) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn dog = Tame(map, new IntVec3(10, 0, 10), ours, "Husky");
            Pawn ox = Tame(map, new IntVec3(20, 0, 10), ours, "Muffalo");
            Pawn reiver = Raider(map, new IntVec3(23, 0, 10), theirs);
            LordMaker.MakeNewLord(theirs, new LordJob_CattleRaid(theirs, ours), map, new[] { reiver }.ToList());

            Assert.Same(reiver, Fight(dog)?.targetA.Thing);
            Assert.True(LordJob_CattleRaid.FightValidator(reiver)!(dog), "the thieves fight the dog");
            Assert.False(LordJob_CattleRaid.FightValidator(reiver)!(ox), "and leave the herd they came for");
            Assert.Null(Flee(ox));
        }

        [Fact]
        public void A_badly_hurt_dog_fights_only_when_cornered()
        {
            (Faction ours, Faction _) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn dog = Tame(map, new IntVec3(10, 0, 10), ours, "Husky");
            MadBeast(map, new IntVec3(25, 0, 10));
            Assert.NotNull(Fight(dog));

            BodyPartRecord torso = dog.RaceProps.body!.corePart!;
            for (int i = 0; i < 200 && dog.health.summaryHealth.SummaryHealthPercent >= TurnOut.FallBackHealth; i++)
            {
                DamageDefOf.Blunt.Worker.Apply(new DamageInfo(DamageDefOf.Blunt, 1f, 0f, null, hitPart: torso), dog);
            }
            Assert.False(dog.Dead || dog.Downed, "the bruising put the dog down");
            Assert.Null(Fight(dog));
        }
    }
}
