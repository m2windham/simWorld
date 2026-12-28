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
    /// Raiders do not pick small children as targets (<see cref="SparedChildren"/>, backlog 94): round 5 had fourteen
    /// children aged 3 to 7 shot, beaten or cut in raids. A teenager who takes up arms is still fought.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SparedChildrenTests : ContentTestBase
    {
        public SparedChildrenTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static (Faction Ours, Faction Theirs) HostilePair()
        {
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            return (ours, theirs);
        }

        private static Pawn Spawn(CoreMap map, IntVec3 cell, Faction faction, string name, float age, string? weapon = null)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            p.ageTracker.DebugSetAge(age);
            if (weapon != null) p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(weapon)));
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static CoreMap NewMap() => new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);

        private static Job? Fight(Pawn pawn) => new JobGiver_AIFightEnemies().TryIssueJobPackage(pawn).Job;

        [Fact]
        public void A_raider_beside_a_child_and_a_grown_man_goes_for_the_man()
        {
            (Faction ours, Faction theirs) = HostilePair();
            CoreMap map = NewMap();
            Pawn raider = Spawn(map, new IntVec3(10, 0, 10), theirs, "Raider", 30f, "MeleeWeapon_Club");
            // The armoury arms children too, so the child carries a club and stands nearer.
            Pawn child = Spawn(map, new IntVec3(11, 0, 10), ours, "Child", 6f, "MeleeWeapon_Club");
            Pawn man = Spawn(map, new IntVec3(14, 0, 10), ours, "Man", 30f);

            Assert.Same(man, AttackTargetFinder.BestAttackTarget(raider, CombatAITuning.TargetAcquireRadius));
            Assert.Same(man, AttackTargetFinder.BestAttackTargetUncached(raider, CombatAITuning.TargetAcquireRadius));
            Job? job = Fight(raider);
            Assert.NotNull(job);
            Assert.Same(man, job!.GetTarget(TargetIndex.A).Thing);
            Assert.NotSame(child, job.GetTarget(TargetIndex.A).Thing);
        }

        [Fact]
        public void A_raider_with_only_a_child_in_reach_does_not_attack_it_and_heads_off()
        {
            (Faction ours, Faction theirs) = HostilePair();
            CoreMap map = NewMap();
            Pawn raider = Spawn(map, new IntVec3(10, 0, 10), theirs, "Raider", 30f, "MeleeWeapon_Club");
            Pawn child = Spawn(map, new IntVec3(11, 0, 10), ours, "Child", 5f, "MeleeWeapon_Club");
            Pawn toddler = Spawn(map, new IntVec3(9, 0, 10), ours, "Toddler", 3.2f);
            LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, new[] { raider }.ToList());

            Assert.Null(AttackTargetFinder.BestAttackTarget(raider, TurnOut.WholeMap(map)));
            Assert.Null(Fight(raider));
            // No enemy worth the march: the band's own plan, which for a lone raider with no target is the map edge.
            Assert.Null(ApproachUtility.AssaultTargetFor(raider));
            Assert.True(SparedChildren.Spares(raider, child));
            Assert.True(SparedChildren.Spares(raider, toddler));
        }

        [Fact]
        public void An_armed_teenager_is_still_a_target()
        {
            (Faction ours, Faction theirs) = HostilePair();
            CoreMap map = NewMap();
            Pawn raider = Spawn(map, new IntVec3(10, 0, 10), theirs, "Raider", 30f, "MeleeWeapon_Club");
            Pawn teen = Spawn(map, new IntVec3(12, 0, 10), ours, "Teen", 15f, "MeleeWeapon_Club");

            Assert.False(SparedChildren.Spares(raider, teen));
            Job? job = Fight(raider);
            Assert.NotNull(job);
            Assert.Same(teen, job!.GetTarget(TargetIndex.A).Thing);
        }

        [Fact]
        public void A_cornered_child_still_swings_at_a_raider_and_the_raider_does_not_turn_on_it()
        {
            (Faction ours, Faction theirs) = HostilePair();
            CoreMap map = NewMap();
            Pawn raider = Spawn(map, new IntVec3(10, 0, 10), theirs, "Raider", 30f, "MeleeWeapon_Club");
            Pawn child = Spawn(map, new IntVec3(11, 0, 10), ours, "Child", 7f, "MeleeWeapon_Club");

            Job? childJob = Fight(child);
            Assert.NotNull(childJob);
            Assert.Same(raider, childJob!.GetTarget(TargetIndex.A).Thing);
            Assert.Null(Fight(raider));

            // A fight that somehow had a child as its target ends.
            Assert.True(FightEndUtility.FightIsOver(raider, new Job(CombatAIDefOf.AttackMelee, child)));
            Assert.False(FightEndUtility.FightIsOver(child, childJob));
        }

        [Fact]
        public void A_beast_has_no_such_rule()
        {
            (Faction ours, Faction _) = HostilePair();
            CoreMap map = NewMap();
            Pawn child = Spawn(map, new IntVec3(11, 0, 10), ours, "Child", 7f);
            var husky = new Pawn(Husky, "Husky");
            GenSpawn.Spawn(husky, new IntVec3(10, 0, 10), map);

            Assert.False(SparedChildren.Spares(husky, child));
        }
    }
}
