using System.Linq;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Backlog 101/103: a raider held on our roster who dies of their wounds is not one of our dead. The playtest
    /// read "Worst day: 3 people died in a single day" beside a raid account that said "We lost nobody".
    /// </summary>
    [Collection("GlobalDefs")]
    public class EnemyCaptiveDeathTests : ContentTestBase
    {
        public EnemyCaptiveDeathTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.LetterStack = new LetterStack();
            Find.FactionManager = new FactionManager();
        }

        private static HediffDef PlagueHediff => DefDatabase<HediffDef>.GetNamed("Plague");

        private (Faction us, Faction them) Peoples(FactionRelationKind kind)
        {
            var us = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            var them = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Red Kin", "F_RedKin");
            Find.FactionManager.Add(us);
            Find.FactionManager.Add(them);
            us.SetRelationDirect(them, kind, kind == FactionRelationKind.Hostile ? -100 : 0);
            return (us, them);
        }

        private static void Kill(Pawn p)
        {
            Hediff h = p.health.AddHediff(PlagueHediff);
            h.Severity = PlagueHediff.lethalSeverity;
            Assert.True(p.Dead);
        }

        [Fact]
        public void An_enemy_held_on_our_roster_is_not_counted_among_our_dead()
        {
            (Faction us, Faction them) = Peoples(FactionRelationKind.Hostile);
            Pawn ours = NewHuman("Iris");
            ours.SetFaction(us);
            Pawn raider = NewHuman("Neville");
            raider.SetFaction(them);
            var target = new CivilizationTarget(Find.Storyteller);
            target.pawns.Add(ours);
            target.pawns.Add(raider);

            Kill(raider);
            Assert.Equal(0, Find.Storyteller.deaths.Total);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Captive died: Neville", System.StringComparison.Ordinal));
            Assert.DoesNotContain(Find.Storyteller.Chronicle, e => e.incidentDefName == "Death");

            Kill(ours);
            Assert.Equal(1, Find.Storyteller.deaths.Total);
        }

        [Fact]
        public void Two_dead_raiders_and_one_of_ours_make_no_worst_day()
        {
            (Faction us, Faction them) = Peoples(FactionRelationKind.Hostile);
            var target = new CivilizationTarget(Find.Storyteller);
            Pawn ours = NewHuman("Iris");
            ours.SetFaction(us);
            target.pawns.Add(ours);
            for (int i = 0; i < 2; i++)
            {
                Pawn r = NewHuman("Raider" + i);
                r.SetFaction(them);
                target.pawns.Add(r);
                Kill(r);
            }
            Kill(ours);
            Assert.DoesNotContain(Find.Storyteller.Chronicle,
                e => MomentCurator.CategoryForFreeform(e.incidentDefName) == MomentCurator.WorstDayCategory);
        }

        [Fact]
        public void A_member_of_a_people_at_peace_on_our_roster_still_counts()
        {
            (Faction _, Faction them) = Peoples(FactionRelationKind.Neutral);
            Pawn guest = NewHuman("Guest");
            guest.SetFaction(them);
            var target = new CivilizationTarget(Find.Storyteller);
            target.pawns.Add(guest);

            Kill(guest);
            Assert.Equal(1, Find.Storyteller.deaths.Total);
        }
        [Fact]
        public void A_rival_camps_dead_from_our_own_strike_are_not_our_worst_day()
        {
            // The playtest: our strike burned Red Kin's camp, "0 of ours dead, 6 of theirs", and the chronicle wrote
            // "Worst day: 6 people died in a single day" because the strike kills through FamilyManager.HandleDeath,
            // which recorded every death it dealt. Their camp is not on our roster.
            (Faction us, Faction them) = Peoples(FactionRelationKind.Hostile);
            var target = new CivilizationTarget(Find.Storyteller);
            Pawn ours = NewHuman("Iris");
            ours.SetFaction(us);
            target.pawns.Add(ours);

            var byId = new System.Collections.Generic.Dictionary<int, Pawn>();
            for (int i = 0; i < 3; i++)
            {
                Pawn theirs = NewHuman("Camp" + i);
                theirs.SetFaction(them);
                Find.FamilyManager.HandleDeath(theirs, DeathCause.Injury, byId);
                Assert.True(theirs.Dead);
            }

            Assert.Equal(0, Find.Storyteller.deaths.Total);
            Assert.DoesNotContain(Find.Storyteller.Chronicle, e => e.incidentDefName == "Death");
            Assert.DoesNotContain(Find.Storyteller.Chronicle,
                e => MomentCurator.CategoryForFreeform(e.incidentDefName) == MomentCurator.WorstDayCategory);

            // And one of ours killed the same way is still mourned and recorded.
            Find.FamilyManager.HandleDeath(ours, DeathCause.Injury, byId);
            Assert.Equal(1, Find.Storyteller.deaths.Total);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName == "Death" && e.targetLabel.StartsWith("Iris", System.StringComparison.Ordinal));
        }

        [Fact]
        public void A_death_with_no_faction_is_still_recorded_through_the_family_path()
        {
            // The guard asks only when it can: a pawn with no faction (hand-built rosters, old saves) keeps the old rule.
            Pawn nobody = NewHuman("Nobody");
            Find.FamilyManager.HandleDeath(nobody, DeathCause.Age, new System.Collections.Generic.Dictionary<int, Pawn>());
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName == "Death");
        }
    }
}
