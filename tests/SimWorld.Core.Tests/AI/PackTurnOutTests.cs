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
    /// The unarmed go out against a maddened pack (<see cref="TurnOut.TurnsOutAgainstPack"/>), as villagers did with
    /// staves and pitchforks, while still keeping out of a raid's way. A beast, and only a beast, at range.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PackTurnOutTests : ContentTestBase
    {
        public PackTurnOutTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static (Faction Ours, Faction Theirs) Factions()
        {
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            return (ours, theirs);
        }

        private static Pawn Person(CoreMap map, IntVec3 cell, Faction faction, string name, float age = 30f, string? weapon = null)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            p.ageTracker.DebugSetAge(age);
            if (weapon != null) p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(weapon)));
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Pawn MadBeast(CoreMap map, IntVec3 cell)
        {
            var beast = new Pawn(Husky, "Beast");
            GenSpawn.Spawn(beast, cell, map);
            beast.mindState.manhunterUntilTick = Find.TickManager.TicksGame + GenDate.TicksPerDay;
            return beast;
        }

        private static Job? Fight(Pawn pawn) => new JobGiver_AIFightEnemies().TryIssueJobPackage(pawn).Job;

        [Fact]
        public void An_unarmed_grown_citizen_goes_for_a_beast_within_reach_and_a_child_does_not()
        {
            (Faction ours, Faction _) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn farmer = Person(map, new IntVec3(10, 0, 10), ours, "Farmer");
            Pawn teen = Person(map, new IntVec3(10, 0, 12), ours, "Teen", age: 15f);
            Pawn child = Person(map, new IntVec3(10, 0, 14), ours, "Child", age: 9f);

            Assert.False(TurnOut.UnderPack(farmer));
            Pawn beast = MadBeast(map, new IntVec3(25, 0, 10));
            Assert.True((beast.Position - farmer.Position).LengthHorizontal > CombatAITuning.MeleeReachCells);

            Assert.True(TurnOut.UnderPack(farmer));
            Assert.True(TurnOut.TurnsOutAgainstPack(farmer));
            Assert.Same(beast, Fight(farmer)?.targetA.Thing);
            Assert.Same(beast, Fight(teen)?.targetA.Thing);
            Assert.False(TurnOut.TurnsOutAgainstPack(child));
            Assert.Null(Fight(child));
        }

        [Fact]
        public void The_unarmed_still_keep_out_of_a_raid_while_a_pack_is_loose()
        {
            (Faction ours, Faction theirs) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn farmer = Person(map, new IntVec3(10, 0, 10), ours, "Farmer");
            Pawn raider = Person(map, new IntVec3(16, 0, 10), theirs, "Raider", weapon: "MeleeWeapon_Club");
            LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, new[] { raider }.ToList());
            Pawn beast = MadBeast(map, new IntVec3(30, 0, 10));

            // The raider is nearer, but a stick is no answer to a man with a club: the farmer goes for the beast.
            Assert.Same(beast, Fight(farmer)?.targetA.Thing);

            beast.health.Kill(null, null);
            Assert.False(TurnOut.UnderPack(farmer));
            Assert.Null(Fight(farmer));
        }

        [Fact]
        public void A_badly_hurt_defender_falls_back_from_a_pack()
        {
            (Faction ours, Faction _) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn farmer = Person(map, new IntVec3(10, 0, 10), ours, "Farmer", weapon: "MeleeWeapon_Club");
            MadBeast(map, new IntVec3(25, 0, 10));
            Assert.False(TurnOut.FallsBack(farmer));

            BodyPartRecord torso = farmer.RaceProps.body!.corePart!;
            for (int i = 0; i < 200 && farmer.health.summaryHealth.SummaryHealthPercent >= TurnOut.FallBackHealth; i++)
            {
                DamageDefOf.Blunt.Worker.Apply(new DamageInfo(DamageDefOf.Blunt, 1.5f, 0f, null, hitPart: torso), farmer);
            }
            Assert.False(farmer.Dead || farmer.Downed, "the bruising put the farmer down");
            Assert.True(TurnOut.FallsBack(farmer));
            Assert.False(TurnOut.TurnsOutAgainstPack(farmer));
        }

        [Fact]
        public void The_whole_tree_sends_an_unarmed_farmer_at_the_beast_and_a_child_indoors()
        {
            (Faction ours, Faction _) = Factions();
            var map = new CoreMap(60, 60, TerrainDefOf.Soil);
            Pawn farmer = Person(map, new IntVec3(10, 0, 10), ours, "Farmer");
            Pawn child = Person(map, new IntVec3(10, 0, 14), ours, "Child", age: 9f);
            Pawn beast = MadBeast(map, new IntVec3(25, 0, 10));

            Job? job = ThinkTreeDefOf.Humanlike.thinkRoot.TryIssueJobPackage(farmer).Job;
            Assert.Same(CombatAIDefOf.AttackMelee, job?.def);
            Assert.Same(beast, job!.targetA.Thing);
            Assert.True(JobGiver_ChildTakeCover.ShouldTakeCover(child), "a child stays out while a beast is loose");
        }

        [Fact]
        public void A_hurt_unarmed_citizen_falls_back_only_with_a_beast_near_and_a_hurt_raider_never_for_a_beast()
        {
            (Faction ours, Faction theirs) = Factions();
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            Pawn farmer = Person(map, new IntVec3(10, 0, 10), ours, "Farmer");
            Pawn raider = Person(map, new IntVec3(12, 0, 10), theirs, "Raider", weapon: "MeleeWeapon_Club");
            Bruise(farmer);
            Bruise(raider);

            Pawn beast = MadBeast(map, new IntVec3(110, 0, 110));
            Assert.True((beast.Position - farmer.Position).LengthHorizontal > CombatAITuning.TargetAcquireRadius);
            Assert.False(TurnOut.FallsBack(farmer), "a beast at the far end of the map keeps nobody indoors");
            Assert.False(TurnOut.TurnsOutAgainstPack(farmer), "hurt below half, the farmer does not go out");

            beast.DeSpawn();
            GenSpawn.Spawn(beast, new IntVec3(30, 0, 10), map);
            Assert.True(TurnOut.FallsBack(farmer));
            Assert.False(TurnOut.FallsBack(raider), "a beast loose is no reason for a raider to change how it fights");
        }

        /// <summary>Bruises the torso until below <see cref="TurnOut.FallBackHealth"/> and still on its feet.</summary>
        private static void Bruise(Pawn pawn)
        {
            BodyPartRecord torso = pawn.RaceProps.body!.corePart!;
            for (int i = 0; i < 200 && pawn.health.summaryHealth.SummaryHealthPercent >= TurnOut.FallBackHealth; i++)
            {
                DamageDefOf.Blunt.Worker.Apply(new DamageInfo(DamageDefOf.Blunt, 1.5f, 0f, null, hitPart: torso), pawn);
            }
            Assert.False(pawn.Dead || pawn.Downed, "the bruising put " + pawn.Label + " down");
        }
    }
}
