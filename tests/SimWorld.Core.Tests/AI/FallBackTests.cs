using System.Collections.Generic;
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
    /// A grown defender hurt below half while a raid presses falls back: it stops seeking the raid across the map
    /// and gets indoors, fighting only when cornered (<see cref="TurnOut.FallsBack"/>). Measured: with the whole
    /// town turned out, 7 of a run's 18 raid deaths were defenders already at half health or less, still fighting.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FallBackTests : ContentTestBase
    {
        public FallBackTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static readonly CellRect House = new CellRect(4, 4, 7, 7);

        private static Pawn Spawn(CoreMap map, IntVec3 cell, Faction faction, string name, string? weapon)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            p.ageTracker.DebugSetAge(30f);
            if (weapon != null) p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(weapon)));
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        /// <summary>An 80-cell map with a roofed house in one corner, two bowmen of ours outside it, and a raid in
        /// the far corner.</summary>
        private static (CoreMap Map, Pawn Hurt, Pawn Sound, Pawn Raider) Raided()
        {
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);

            var map = new CoreMap(80, 80, SimWorld.Map.TerrainDefOf.Soil);
            foreach (IntVec3 c in House.EdgeCells)
            {
                string def = c == new IntVec3(7, 0, 4) ? "Door" : "Wall";
                GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(def)), c, map);
            }
            foreach (IntVec3 c in House.Cells) map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            map.roomTracker.Notify_Dirty();
            map.roomTracker.RoomTrackerTick();

            Pawn hurt = Spawn(map, new IntVec3(15, 0, 15), ours, "Hurt", "Bow_Short");
            Pawn sound = Spawn(map, new IntVec3(17, 0, 15), ours, "Sound", "Bow_Short");
            Pawn raider = Spawn(map, new IntVec3(72, 0, 72), theirs, "Raider", "MeleeWeapon_Club");
            LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, new List<Pawn> { raider });
            return (map, hurt, sound, raider);
        }

        /// <summary>Bruises <paramref name="pawn"/>'s torso until it is below <paramref name="health"/> of its health
        /// and still on its feet. The torso, because it weighs most on health for the pain: blows landing anywhere
        /// put a pawn in pain shock before it falls below half.</summary>
        private static void Wound(Pawn pawn, float health)
        {
            BodyPartRecord torso = pawn.RaceProps.body!.corePart!;
            for (int i = 0; i < 200 && pawn.health.summaryHealth.SummaryHealthPercent >= health; i++)
            {
                DamageDefOf.Blunt.Worker.Apply(new DamageInfo(DamageDefOf.Blunt, 1.5f, 0f, null, hitPart: torso), pawn);
            }
            Assert.True(pawn.health.summaryHealth.SummaryHealthPercent < health, "never got below " + health);
            Assert.False(pawn.Dead, "the bruising killed the pawn");
            Assert.False(pawn.Downed, "the bruising downed the pawn");
        }

        private static Job? Think(Pawn pawn) => ThinkTreeDefOf.Humanlike.thinkRoot.TryIssueJobPackage(pawn).Job;

        private static bool InHouse(IntVec3 c) => c.x > House.minX && c.x < House.maxX && c.z > House.minZ && c.z < House.maxZ;

        [Fact]
        public void A_defender_hurt_below_half_heads_indoors_and_a_sound_one_still_goes_to_the_raid()
        {
            (CoreMap _, Pawn hurt, Pawn sound, Pawn raider) = Raided();
            Wound(hurt, TurnOut.FallBackHealth);

            Assert.True(TurnOut.FallsBack(hurt));
            Assert.False(TurnOut.FallsBack(sound));
            Assert.Same(CombatAIDefOf.AttackStatic, Think(sound)?.def);

            Job? job = Think(hurt);
            Assert.Same(TakeCoverJobDefOf.GotoTakeCover, job?.def);
            Assert.True(InHouse(job!.targetA.Cell), "cover is the house, at " + job.targetA.Cell);
        }

        [Fact]
        public void A_defender_a_little_hurt_stays_in_the_fight_and_nobody_falls_back_from_a_stray_or_a_raid_leaving()
        {
            (CoreMap map, Pawn hurt, Pawn _, Pawn raider) = Raided();
            Wound(hurt, 0.9f);
            if (hurt.health.summaryHealth.SummaryHealthPercent >= TurnOut.FallBackHealth)
            {
                Assert.False(TurnOut.FallsBack(hurt));
                Assert.Same(CombatAIDefOf.AttackStatic, Think(hurt)?.def);
            }

            Wound(hurt, TurnOut.FallBackHealth);
            Assert.True(TurnOut.FallsBack(hurt));
            raider.mindState.duty = LordDutyDefOf.ExitMapBest;
            Assert.False(TurnOut.FallsBack(hurt));
            Assert.NotSame(TakeCoverJobDefOf.GotoTakeCover, Think(hurt)?.def);
        }

        [Fact]
        public void A_defender_falling_back_still_fights_when_cornered()
        {
            (CoreMap map, Pawn hurt, Pawn _, Pawn raider) = Raided();
            Wound(hurt, TurnOut.FallBackHealth);
            raider.DeSpawn();
            GenSpawn.Spawn(raider, hurt.Position + new IntVec3(1, 0, 0), map);

            Job? job = Think(hurt);
            Assert.True(job?.def == CombatAIDefOf.AttackMelee || job?.def == CombatAIDefOf.AttackStatic, "got " + job?.def.defName);
        }

        [Fact]
        public void The_wounded_get_inside_and_stay_there_while_the_raid_lasts()
        {
            (CoreMap _, Pawn hurt, Pawn _, Pawn raider) = Raided();
            Wound(hurt, TurnOut.FallBackHealth);
            hurt.jobs.StartJob(Think(hurt)!);
            RunTicks(1500, hurt);
            Assert.True(InHouse(hurt.Position), "still outside, at " + hurt.Position);
            Assert.Same(TakeCoverJobDefOf.Wait_TakeCover, Think(hurt)?.def);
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
        public void Scribe_round_trip_keeps_the_wounded_falling_back()
        {
            (CoreMap map, Pawn hurt, Pawn _, Pawn _) = Raided();
            Wound(hurt, TurnOut.FallBackHealth);

            string xml = Scribe.SaveToString(new SaveRoot { map = map, factions = Find.FactionManager.AllFactionsListForReading.ToList() }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot back = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            Pawn loaded = back.map!.mapPawns.AllPawnsSpawned.Single(p => p.name == "Hurt");
            Assert.True(TurnOut.FallsBack(loaded));
            Assert.False(TurnOut.FallsBack(back.map.mapPawns.AllPawnsSpawned.Single(p => p.name == "Sound")));
        }
    }
}
