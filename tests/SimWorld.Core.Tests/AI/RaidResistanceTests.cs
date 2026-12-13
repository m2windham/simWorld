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
    /// Backlog 135: a raid that has broken the town's resistance takes what it came for and goes, instead of holding
    /// the field for RimWorld's 10 to 15 hours while the downed bleed (<see cref="RaidResistance"/>). Seed 2025's arc
    /// lost 14 of a town of 23 to blood loss within four hours of one reprisal. Pinned as relations: the band leaves
    /// within the hour of the last defender falling, far inside the give-up time; not while one still stands; not
    /// before it has hurt anybody; and once it turns, the hurt who sheltered come out to tend the bleeding.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidResistanceTests : ContentTestBase
    {
        public RaidResistanceTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static readonly CellRect House = new CellRect(4, 4, 7, 7);

        private sealed class Pose
        {
            public CoreMap Map = null!;
            public Faction Ours = null!;
            public Faction Theirs = null!;
            public Pawn Bowman1 = null!;
            public Pawn Bowman2 = null!;
            public Pawn Hurt = null!;
            public Pawn Child = null!;
            public Lord Lord = null!;
            public List<Pawn> Band = null!;
        }

        private static Pawn Spawn(CoreMap map, IntVec3 cell, Faction faction, string name, string? weapon, float age = 30f)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            p.ageTracker.DebugSetAge(age);
            if (weapon != null) p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(weapon)));
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        /// <summary>
        /// An 80-cell map with a roofed house in one corner: two bowmen of ours outside it, a child and a bowman hurt
        /// below half in it, and a band of three in the far corner.
        /// </summary>
        private static Pose Raided(bool withChild = true, bool withHurt = true)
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

            var pose = new Pose { Map = map, Ours = ours, Theirs = theirs };
            pose.Bowman1 = Spawn(map, new IntVec3(15, 0, 15), ours, "Bowman1", "Bow_Short");
            pose.Bowman2 = Spawn(map, new IntVec3(17, 0, 15), ours, "Bowman2", "Bow_Short");
            if (withHurt)
            {
                pose.Hurt = Spawn(map, new IntVec3(6, 0, 6), ours, "Hurt", "Bow_Short");
                Wound(pose.Hurt, TurnOut.FallBackHealth);
            }
            if (withChild) pose.Child = Spawn(map, new IntVec3(8, 0, 8), ours, "Child", null, age: 8f);

            pose.Band = new List<Pawn>();
            for (int i = 0; i < 3; i++) pose.Band.Add(Spawn(map, new IntVec3(72, 0, 70 + i), theirs, "Raider" + i, "MeleeWeapon_Club"));
            pose.Lord = LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, pose.Band);
            return pose;
        }

        /// <summary>Bruises <paramref name="pawn"/>'s torso until it is below <paramref name="health"/> and still on its feet.</summary>
        private static void Wound(Pawn pawn, float health)
        {
            BodyPartRecord torso = pawn.RaceProps.body!.corePart!;
            for (int i = 0; i < 200 && pawn.health.summaryHealth.SummaryHealthPercent >= health; i++)
            {
                DamageDefOf.Blunt.Worker.Apply(new DamageInfo(DamageDefOf.Blunt, 1.5f, 0f, null, hitPart: torso), pawn);
            }
            Assert.True(pawn.health.summaryHealth.SummaryHealthPercent < health, "never got below " + health);
            Assert.False(pawn.Downed, "the bruising downed the pawn");
        }

        /// <summary>Puts <paramref name="pawn"/> on the ground with a bleeding cut, as a raider's blow would.</summary>
        private static void CutDown(Pawn pawn)
        {
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");
            BodyPartRecord torso = pawn.RaceProps.body!.GetPartByLabel("torso")!;
            for (int i = 0; i < 20 && !TendUtility.NeedsEmergencyTend(pawn); i++) cut.Worker.Apply(new DamageInfo(cut, 4f, 0f, null, torso), pawn);
            Assert.False(pawn.Dead, "the cuts killed the pawn");
            pawn.health.ForceDowned = true;
        }

        /// <summary>
        /// Advances the clock and ticks only the lords: every pawn stays exactly as posed, so what is measured is the
        /// band's decision and nothing the fight would have changed meanwhile.
        /// </summary>
        private static void RunLords(CoreMap map, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
                map.lordManager.LordManagerTick();
            }
        }

        private static Job? Think(Pawn pawn) => ThinkTreeDefOf.Humanlike.thinkRoot.TryIssueJobPackage(pawn).Job;

        private static Trigger_HeldFor Withdraw(Lord lord) =>
            lord.Graph!.transitions.SelectMany(t => t.triggers).OfType<Trigger_HeldFor>().Single();

        private static int GiveUpTicks(Lord lord) =>
            lord.Graph!.transitions.SelectMany(t => t.triggers).OfType<Trigger_TicksPassed>().Single().Duration;

        // ---- who is resistance ----

        [Fact]
        public void Only_a_grown_defender_on_its_feet_and_turned_out_stands_to_fight()
        {
            Pose pose = Raided();
            Pawn unarmed = Spawn(pose.Map, new IntVec3(20, 0, 20), pose.Ours, "Unarmed", null);

            Assert.True(RaidResistance.StandsToFight(pose.Bowman1));
            Assert.False(RaidResistance.StandsToFight(pose.Hurt), "a defender falling back hurt is sheltered, not resisting");
            Assert.False(RaidResistance.StandsToFight(pose.Child), "a child is who the town shelters");
            Assert.False(RaidResistance.StandsToFight(unarmed), "the unarmed fight only when cornered");
            pose.Bowman1.health.ForceDowned = true;
            Assert.False(RaidResistance.StandsToFight(pose.Bowman1));
        }

        // ---- the band leaves once resistance breaks ----

        [Fact]
        public void A_band_that_has_cut_down_every_defender_leaves_within_the_hour_not_the_half_day()
        {
            Pose pose = Raided();
            Assert.IsType<LordToil_AssaultColony>(pose.Lord.CurLordToil);

            CutDown(pose.Bowman1);
            CutDown(pose.Bowman2);
            int fell = Find.TickManager.TicksGame;

            // Not at once: the band gathers up and makes sure the fight is done.
            RunLords(pose.Map, Trigger_Check.Interval * 2);
            Assert.IsType<LordToil_AssaultColony>(pose.Lord.CurLordToil);
            Assert.True(Withdraw(pose.Lord).HeldSinceTick >= fell, "the hold never started");

            // And then gone: well inside an hour, where the give-up alone would have kept it 10 to 15.
            RunLords(pose.Map, GenDate.TicksPerHour);
            Assert.IsType<LordToil_ExitMap>(pose.Lord.CurLordToil);
            Assert.All(pose.Band, r => Assert.Same(LordDutyDefOf.ExitMapBest, r.mindState.duty));
            var job = Assert.IsType<LordJob_AssaultColony>(pose.Lord.LordJob);
            Assert.True(job.TookTheField);
            Assert.True(GiveUpTicks(pose.Lord) > 10 * GenDate.TicksPerHour, "the give-up was never the thing that ended it");
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Raiders leaving:", System.StringComparison.Ordinal)
                && e.incidentDefName.Contains("nobody left standing", System.StringComparison.Ordinal));

            // The child and the hurt still on their feet are no longer under raid: the town can come out.
            Assert.False(TurnOut.UnderRaid(pose.Hurt));
            Assert.False(TurnOut.FallsBack(pose.Hurt));
        }

        [Fact]
        public void While_one_defender_stands_the_band_presses_on_and_a_defender_back_on_its_feet_resets_the_hold()
        {
            Pose pose = Raided();
            CutDown(pose.Bowman1);
            RunLords(pose.Map, 2 * GenDate.TicksPerHour);
            Assert.IsType<LordToil_AssaultColony>(pose.Lord.CurLordToil);
            Assert.Equal(-1, Withdraw(pose.Lord).HeldSinceTick);

            pose.Bowman2.health.ForceDowned = true;
            RunLords(pose.Map, Trigger_Check.Interval * 2);
            Assert.True(Withdraw(pose.Lord).HeldSinceTick >= 0);

            // Up again before the band was sure: the count starts over.
            pose.Bowman2.health.ForceDowned = false;
            RunLords(pose.Map, Trigger_Check.Interval * 2);
            Assert.Equal(-1, Withdraw(pose.Lord).HeldSinceTick);
            Assert.IsType<LordToil_AssaultColony>(pose.Lord.CurLordToil);
        }

        [Fact]
        public void A_band_that_has_hurt_nobody_has_broken_nothing()
        {
            // A town with no fighter at all, nobody down: the band has not broken anything yet, and stays.
            Pose pose = Raided(withChild: true, withHurt: false);
            pose.Bowman1.DeSpawn();
            pose.Bowman2.DeSpawn();
            RunLords(pose.Map, 2 * GenDate.TicksPerHour);
            Assert.IsType<LordToil_AssaultColony>(pose.Lord.CurLordToil);
            Assert.False(Assert.IsType<LordJob_AssaultColony>(pose.Lord.LordJob).TookTheField);
        }

        // ---- the wounded get tended ----

        [Fact]
        public void The_hurt_shelter_while_the_band_presses_and_come_out_to_tend_the_bleeding_once_it_turns()
        {
            Pose pose = Raided(withChild: false);
            CutDown(pose.Bowman1);
            CutDown(pose.Bowman2);
            Assert.True(TendUtility.NeedsEmergencyTend(pose.Bowman1), "the cut is not bleeding");

            // The band still on the field: the hurt keep to cover, and nobody tends.
            Job? during = Think(pose.Hurt);
            Assert.True(during?.def == TakeCoverJobDefOf.Wait_TakeCover || during?.def == TakeCoverJobDefOf.GotoTakeCover,
                "got " + during?.def.defName);

            RunLords(pose.Map, GenDate.TicksPerHour);
            Assert.IsType<LordToil_ExitMap>(pose.Lord.CurLordToil);

            Job? after = Think(pose.Hurt);
            Assert.True(after?.def == JobDefOf.TendPatient || after?.def == JobDefOf.Rescue, "got " + after?.def.defName);
            Assert.True(ReferenceEquals(after!.targetA.Thing, pose.Bowman1) || ReferenceEquals(after.targetA.Thing, pose.Bowman2));
        }

        // ---- saved state ----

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

        private static SaveRoot RoundTrip(Pose pose)
        {
            string xml = Scribe.SaveToString(new SaveRoot { map = pose.Map, factions = new List<Faction> { pose.Ours, pose.Theirs } }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            return loaded;
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_hold_and_how_the_band_left()
        {
            Pose pose = Raided();
            pose.Bowman1.health.ForceDowned = true;
            pose.Bowman2.health.ForceDowned = true;
            RunLords(pose.Map, Trigger_Check.Interval * 2);
            int heldSince = Withdraw(pose.Lord).HeldSinceTick;
            Assert.True(heldSince >= 0);

            SaveRoot mid = RoundTrip(pose);
            Lord back = Assert.Single(mid.map!.lordManager.lords);
            Assert.IsType<LordToil_AssaultColony>(back.CurLordToil);
            Assert.Equal(heldSince, Withdraw(back).HeldSinceTick);
            Assert.False(Assert.IsType<LordJob_AssaultColony>(back.LordJob).TookTheField);

            RunLords(pose.Map, GenDate.TicksPerHour);
            Assert.IsType<LordToil_ExitMap>(pose.Lord.CurLordToil);
            SaveRoot after = RoundTrip(pose);
            Lord gone = Assert.Single(after.map!.lordManager.lords);
            Assert.IsType<LordToil_ExitMap>(gone.CurLordToil);
            Assert.True(Assert.IsType<LordJob_AssaultColony>(gone.LordJob).TookTheField);
        }
    }
}
