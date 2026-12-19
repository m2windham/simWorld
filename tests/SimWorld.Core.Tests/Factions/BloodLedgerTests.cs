using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// The blood between us and a people (<see cref="BloodLedger"/>, stories D). Feuds were kept in the dead, by name:
    /// the day the most of ours fell is the day remembered, and a winning blow pays it back. The ledger is words only:
    /// it is told in why they come and in what we did about it, and it never changes how many come.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BloodLedgerTests : ContentTestBase
    {
        public BloodLedgerTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
        }

        private static (Faction player, Faction band) Pair()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var band = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(band);
            player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            return (player, band);
        }

        private static int Day(int day) => (day - 1) * GenDate.TicksPerDay + GenDate.TicksPerHour;

        [Fact]
        public void The_worst_day_is_the_one_remembered_by_its_first_name()
        {
            (_, Faction band) = Pair();
            var ledger = new BloodLedger();

            ledger.CreditOurDead(band, 1, new[] { "Orrin" }, Day(3));
            ledger.CreditOurDead(band, 2, new[] { "Grimshaw", "Tamsin" }, Day(9));
            ledger.CreditOurDead(band, 1, null, Day(9) + GenDate.TicksPerHour);
            ledger.CreditTheirDead(band, 5);

            BloodDebt debt = ledger.Of(band)!;
            Assert.Equal(4, debt.ourDeadEver);
            Assert.Equal(4, debt.owed);
            Assert.Equal(5, debt.theirDeadEver);
            Assert.Equal(3, debt.worstDayDead);
            Assert.Equal("Grimshaw", debt.worstDayName);
            Assert.Equal(" They owe us blood: they killed Grimshaw and 2 others on day 9, and 4 of ours in all.", ledger.DebtClause(band));
        }

        [Fact]
        public void A_single_loss_is_owed_by_name()
        {
            (_, Faction band) = Pair();
            var ledger = new BloodLedger();
            ledger.CreditOurDead(band, 1, new[] { "Orrin" }, Day(3));

            Assert.Equal(" They owe us blood for Orrin.", ledger.DebtClause(band));
        }

        [Fact]
        public void Avenging_settles_the_debt_and_says_so_in_the_chronicle()
        {
            (_, Faction band) = Pair();
            var ledger = new BloodLedger();
            ledger.CreditOurDead(band, 2, new[] { "Grimshaw", "Tamsin" }, Day(9));

            string? line = ledger.Avenge(band, "the burning of their camp at Fenfell", Day(20));

            Assert.Equal("Avenged: the burning of their camp at Fenfell pays back Rough for Grimshaw and Tamsin.", line);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName == line);
            Assert.Equal(0, ledger.Owed(band));
            Assert.Equal("", ledger.DebtClause(band));
            Assert.Equal(1, ledger.Of(band)!.avengedTimes);
            Assert.Null(ledger.Avenge(band, "anything", Day(21)));   // nothing left to pay back

            // A new loss after the reckoning is owed afresh; the old worst day is not raised again.
            ledger.CreditOurDead(band, 1, new[] { "Bede" }, Day(30));
            Assert.Equal(" They owe us blood for Bede.", ledger.DebtClause(band));
            Assert.Equal(3, ledger.Of(band)!.ourDeadEver);
        }

        [Fact]
        public void Why_they_come_names_the_blood_they_owe()
        {
            (_, Faction band) = Pair();
            Assert.DoesNotContain("owe us blood", RaidCause.WhyHostile(band), StringComparison.Ordinal);

            Find.Storyteller.raidAftermath.Blood.CreditOurDead(band, 2, new[] { "Grimshaw", "Tamsin" }, Day(4));

            Assert.Contains("They owe us blood: they killed Grimshaw and 1 other on day 4.", RaidCause.WhyHostile(band), StringComparison.Ordinal);
        }

        [Fact]
        public void A_debt_is_words_only_and_never_changes_how_many_come()
        {
            (_, Faction band) = Pair();
            var worker = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

            int Fire()
            {
                Rand.Current = new RandomStream(77);
                Assert.True(worker.TryExecute(new IncidentParms { target = new CivilizationTarget(), points = 600f, faction = band }));
                return worker.LastRaidPawns!.Count;
            }

            int before = Fire();
            Assert.Equal(before, Fire());   // the control: firing twice alone moves nothing
            Find.Storyteller.raidAftermath.Blood.CreditOurDead(band, 30, new[] { "Grimshaw" }, Day(2));
            Assert.Equal(before, Fire());
        }

        [Fact]
        public void The_ledger_survives_a_save()
        {
            (Faction player, Faction band) = Pair();
            var ledger = new BloodLedger();
            ledger.CreditOurDead(band, 3, new[] { "Grimshaw", "Tamsin" }, Day(9));
            ledger.CreditTheirDead(band, 7);
            ledger.Avenge(band, "the burning of their camp", Day(12));
            ledger.CreditOurDead(band, 1, new[] { "Bede" }, Day(15));

            string xml = Scribe.SaveToString(new SaveRoot { factions = { player, band }, ledger = ledger }, "root");
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            BloodDebt before = ledger.Of(band)!;
            BloodDebt after = Assert.Single(loaded.ledger!.Debts);
            Assert.Equal("Rough", after.faction!.name);
            Assert.Equal(before.ourDeadEver, after.ourDeadEver);
            Assert.Equal(before.theirDeadEver, after.theirDeadEver);
            Assert.Equal(before.owed, after.owed);
            Assert.Equal(before.owedNames, after.owedNames);
            Assert.Equal(before.worstDayDead, after.worstDayDead);
            Assert.Equal(before.worstDayTick, after.worstDayTick);
            Assert.Equal(before.worstDayName, after.worstDayName);
            Assert.Equal(before.avengedTimes, after.avengedTimes);
            Assert.Equal(before.lastAvengedTick, after.lastAvengedTick);
            Assert.Equal(ledger.DebtClause(band), loaded.ledger.DebtClause(after.faction));
        }

        private sealed class SaveRoot : IExposable
        {
            public List<Faction> factions = new List<Faction>();
            public BloodLedger? ledger;

            public void ExposeData()
            {
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
                Scribe_Deep.Look(ref ledger, "ledger");
            }
        }
    }
}
