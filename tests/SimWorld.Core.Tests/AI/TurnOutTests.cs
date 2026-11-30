using System.Collections.Generic;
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
    /// A raid turns out every armed grown citizen on the map, not only the ones within
    /// <see cref="CombatAITuning.TargetAcquireRadius"/> of it (<see cref="TurnOut"/>). Measured: in the raids that
    /// killed on seed 20/99, eight of twenty-five armed citizens fought.
    /// </summary>
    [Collection("GlobalDefs")]
    public class TurnOutTests : ContentTestBase
    {
        public TurnOutTests(CoreContentFixture content) : base(content)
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

        private static Pawn Spawn(CoreMap map, IntVec3 cell, Faction faction, string name, string? weapon = null, float age = 30f)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            p.ageTracker.DebugSetAge(age);
            if (weapon != null) p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(weapon)));
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        /// <summary>An 80-cell map: a bowman of ours in one corner, a raider in the far one, well past 40 cells.</summary>
        private static (CoreMap Map, Pawn Bowman, Pawn Raider, Faction Ours, Faction Theirs) FarApart()
        {
            (Faction ours, Faction theirs) = HostilePair();
            var map = new CoreMap(80, 80, SimWorld.Map.TerrainDefOf.Soil);
            Pawn bowman = Spawn(map, new IntVec3(5, 0, 5), ours, "Bowman", "Bow_Short");
            Pawn raider = Spawn(map, new IntVec3(72, 0, 72), theirs, "Raider", "MeleeWeapon_Club");
            Assert.True((raider.Position - bowman.Position).LengthHorizontal > CombatAITuning.TargetAcquireRadius);
            return (map, bowman, raider, ours, theirs);
        }

        private static Lord RaidOf(CoreMap map, Faction theirs, params Pawn[] raiders) =>
            LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, raiders.ToList());

        private static Job? Fight(Pawn pawn) => new JobGiver_AIFightEnemies().TryIssueJobPackage(pawn).Job;

        [Fact]
        public void An_armed_citizen_turns_out_against_a_raid_anywhere_on_the_map_and_not_against_a_stray()
        {
            (CoreMap map, Pawn bowman, Pawn raider, Faction _, Faction theirs) = FarApart();

            // A hostile with no raid behind it (a lone stray): only within the usual radius.
            Assert.False(TurnOut.UnderRaid(bowman));
            Assert.Null(Fight(bowman));

            RaidOf(map, theirs, raider);
            Assert.True(TurnOut.UnderRaid(bowman));
            Job? job = Fight(bowman);
            Assert.NotNull(job);
            Assert.Same(raider, job!.targetA.Thing);
        }

        [Fact]
        public void Nobody_chases_a_raid_that_has_turned_to_leave()
        {
            (CoreMap map, Pawn bowman, Pawn raider, Faction _, Faction theirs) = FarApart();
            RaidOf(map, theirs, raider);
            Assert.NotNull(Fight(bowman));

            raider.mindState.duty = LordDutyDefOf.ExitMapBest;
            Assert.False(TurnOut.UnderRaid(bowman));
            Assert.Null(Fight(bowman));

            raider.mindState.duty = DutyDefOf.AssaultSettlement;
            raider.health.ForceDowned = true;
            Assert.False(TurnOut.UnderRaid(bowman));
        }

        [Fact]
        public void The_unarmed_wait_to_be_cornered_and_a_child_with_a_bow_does_not_take_the_field()
        {
            (CoreMap map, Pawn bowman, Pawn raider, Faction ours, Faction theirs) = FarApart();
            RaidOf(map, theirs, raider);

            Pawn farmer = Spawn(map, new IntVec3(7, 0, 5), ours, "Farmer");
            Assert.Null(Fight(farmer));

            Pawn child = Spawn(map, raider.Position + new IntVec3(-8, 0, 0), ours, "Child", "Bow_Short", age: 9f);
            Assert.True(TurnOut.IsChild(child));
            Assert.Null(Fight(child));

            // Cornered is cornered.
            child.DeSpawn();
            GenSpawn.Spawn(child, raider.Position + new IntVec3(-1, 0, 0), map);
            Assert.NotNull(Fight(child));
            // A teenager is grown for this.
            Pawn teen = Spawn(map, new IntVec3(9, 0, 5), ours, "Teen", "Bow_Short", age: 15f);
            Assert.False(TurnOut.IsChild(teen));
            Assert.Same(raider, Fight(teen)?.targetA.Thing);
        }

        [Fact]
        public void The_whole_tree_sends_a_far_off_bowman_to_the_raid()
        {
            (CoreMap map, Pawn bowman, Pawn raider, Faction _, Faction theirs) = FarApart();
            RaidOf(map, theirs, raider);
            raider.health.ForceDowned = false;
            float start = (raider.Position - bowman.Position).LengthHorizontal;

            Job? job = ThinkTreeDefOf.Humanlike.thinkRoot.TryIssueJobPackage(bowman).Job;
            Assert.Same(CombatAIDefOf.AttackStatic, job?.def);
            bowman.jobs.StartJob(job!);
            RunTicks(600, bowman);
            Assert.True((raider.Position - bowman.Position).LengthHorizontal < start, "the bowman did not move toward the raid");
        }

        private sealed class SaveRoot : IExposable
        {
            public CoreMap? map;
            public List<Faction> factions = new List<Faction>();

            public void ExposeData()
            {
                CoreMap? m = map;
                Scribe_Deep.Look(ref m, "map");
                map = m;
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
            }
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_town_turned_out()
        {
            (CoreMap map, Pawn bowman, Pawn raider, Faction ours, Faction theirs) = FarApart();
            RaidOf(map, theirs, raider);

            string xml = Scribe.SaveToString(new SaveRoot { map = map, factions = new List<Faction> { ours, theirs } }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot back = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            Pawn loaded = back.map!.mapPawns.AllPawnsSpawned.Single(p => p.name == "Bowman");
            Assert.True(TurnOut.UnderRaid(loaded));
            Assert.Equal("Raider", (Fight(loaded)?.targetA.Thing as Pawn)?.name);
        }
    }
}
