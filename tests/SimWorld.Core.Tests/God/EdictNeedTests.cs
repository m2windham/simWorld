using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// Backlog 91: an emergency edict (<see cref="EdictDef.reason"/>) whose crisis has gone is asked to be lifted and is
    /// resented more the longer it runs without cause; it is never lifted for the player. Real wartime measures were
    /// stood down when the danger passed, or grew more resented the longer they ran without it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EdictNeedTests : ContentTestBase
    {
        public EdictNeedTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.ResearchManager = new ResearchManager();
            Find.God = new GodManager();
            Find.LetterStack = new LetterStack();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
        }

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static EdictDef Edict(string name) => DefDatabase<EdictDef>.GetNamed(name);

        private static EdictDef Arms => CombatAIDefOf.TakeUpArms;

        private static void Advance(int days) => Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + days * GenDate.TicksPerDay);

        private static int Now => Find.TickManager.TicksGame;

        private static void Raid() => Find.Storyteller.RecordChronicle(IncidentDefOf.RaidEnemy.defName);

        private static void PlayerIn(string era)
        {
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (p.era != null && p.era.order < Era(era).order) Find.ResearchManager.SetProjectFinishedForSetup(p);
            }
            Assert.Same(Era(era), Find.ResearchManager.CurrentEra);
        }

        private static void GodTick() => EdictReview.GodTick(Now);

        [Fact]
        public void The_emergency_edicts_name_their_crisis_and_the_institutions_none()
        {
            Assert.Equal(EdictReason.Threat, Arms.reason);
            Assert.Equal(EdictReason.Threat, Edict("IndustrialMobilization").reason);
            Assert.Equal(EdictReason.Hunger, Edict("LeanRations").reason);
            Assert.Equal(EdictReason.None, Edict("IronDiscipline").reason);
            Assert.Equal(EdictReason.None, Edict("UniversityCharter").reason);
        }

        [Fact]
        public void A_call_to_arms_with_no_raid_is_resented_more_each_month_up_to_a_bound_and_a_raid_restores_its_cause()
        {
            Assert.True(Find.God.Activate(Arms));
            Advance(EdictReview.QuietDaysToAsk - 1);
            GodTick();
            Assert.Equal(1f, EdictWear.Factor(Arms));

            Advance(2);
            GodTick();
            float month = EdictWear.Factor(Arms);
            Assert.True(month > 1f, "Without its cause, the order wears within the month, not the year.");

            Advance(EdictWear.SecondIdleDays);
            GodTick();
            float season = EdictWear.Factor(Arms);
            Assert.True(season > month);

            Advance(2 * GenDate.DaysPerYear);
            GodTick();
            float bound = EdictWear.Factor(Arms);
            Assert.True(bound >= season);
            Advance(GenDate.DaysPerYear);
            GodTick();
            Assert.Equal(bound, EdictWear.Factor(Arms), 3);
            Assert.True(bound <= 3f, "The resentment is bounded.");

            // Raiders come again: the order has its reason, and only the wear of time is left.
            Raid();
            GodTick();
            Assert.Equal(EdictWear.FactorForDays(EdictWear.DaysInForce(Arms)), EdictWear.Factor(Arms), 3);
            Assert.True(Find.God.IsActive(Arms), "Nothing lifts the order for the player.");
        }

        [Fact]
        public void The_raid_date_is_kept_when_the_chronicle_drops_it()
        {
            Assert.True(Find.God.Activate(Arms));
            Advance(10);
            Raid();
            GodTick();
            int raidTick = EdictReview.LastRaidTick();
            Assert.Equal(raidTick, EdictNeed.Current.LastNeededTick(Arms));

            // A long chronicle pushes the raid out of its window.
            for (int i = 0; i < global::SimWorld.Director.Storyteller.ChronicleCapacity + 5; i++) Find.Storyteller.RecordChronicle("Filler " + i);
            Assert.Equal(-1, EdictReview.LastRaidTick());
            Assert.Equal(raidTick, EdictNeed.Current.LastNeededTick(Arms));
        }

        [Fact]
        public void A_war_measure_with_no_raid_brings_one_letter_asking_to_end_it()
        {
            PlayerIn("Industrial");
            EdictDef mobilization = Edict("IndustrialMobilization");
            Assert.True(Find.God.Activate(mobilization));
            Advance(EdictReview.QuietDaysToAsk - 1);
            GodTick();
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == EdictReview.ReasonGoneLabel(mobilization));

            Advance(2);
            GodTick();
            var asked = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == EdictReview.ReasonGoneLabel(mobilization));
            Assert.StartsWith("No raider has come in " + (EdictReview.QuietDaysToAsk + 1) + " days", asked.text, StringComparison.Ordinal);
            Assert.Contains("Rescinding it", asked.text, StringComparison.Ordinal);
            Assert.Contains("keeping it", asked.text, StringComparison.Ordinal);

            Advance(5);
            GodTick();
            Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == EdictReview.ReasonGoneLabel(mobilization));
            Assert.True(Find.God.IsActive(mobilization), "The letter asks; it does not lift.");
        }

        [Fact]
        public void Rationing_once_the_stores_hold_is_asked_off_sooner_and_resented_until_hunger_returns()
        {
            PlayerIn("Agrarian");
            EdictDef lean = Edict("LeanRations");
            Assert.True(Find.God.Activate(lean));
            Assert.False(EdictNeed.CrisisNow(EdictReason.Hunger, Now), "No town is short of food.");

            Advance(EdictNeed.HungerGraceDays - 1);
            GodTick();
            Assert.Equal(1f, EdictWear.Factor(lean));
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "The stores are full again");

            Advance(2);
            GodTick();
            var asked = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "The stores are full again");
            Assert.StartsWith("The stores have held for " + (EdictNeed.HungerGraceDays + 1) + " days", asked.text, StringComparison.Ordinal);
            Assert.Contains("eat their fill", asked.text, StringComparison.Ordinal);
            Assert.True(EdictWear.Factor(lean) > 1f);

            // Hunger is back: the rationing has its cause again.
            EdictNeed.Current.Note(lean, Now);
            Assert.Equal(1f, EdictWear.Factor(lean));
            Assert.False(EdictNeed.ReasonGone(lean, Now));
        }

        [Fact]
        public void An_institution_never_wears_for_want_of_a_crisis()
        {
            Assert.Equal(1f, EdictWear.IdleFactorForDays(500, false));
            Assert.True(EdictWear.IdleFactorForDays(0, true) > 1f);
            Assert.True(EdictWear.IdleFactorForDays(EdictWear.ThirdIdleDays, true) >= EdictWear.IdleFactorForDays(EdictWear.SecondIdleDays, true));
            Assert.Equal(EdictWear.IdleFactorForDays(EdictWear.ThirdIdleDays, true), EdictWear.IdleFactorForDays(10 * EdictWear.ThirdIdleDays, true));

            PlayerIn("Medieval");
            EdictDef iron = Edict("IronDiscipline");
            Assert.True(Find.God.Activate(iron));
            Advance(200);
            GodTick();
            Assert.Equal(1f, EdictWear.IdleFactor(iron));
            Assert.Equal(-1, EdictNeed.DaysWithoutCause(iron, Now));
        }

        [Fact]
        public void The_edict_view_says_an_emergency_measure_is_resented_once_its_reason_is_gone()
        {
            EdictOption option = GodViewSnapshot.Capture().Edicts.Single(e => e.DefName == Arms.defName);
            Assert.Contains(option.Effects, l => l.StartsWith("An emergency measure against raids", StringComparison.Ordinal));
        }

        [Fact]
        public void When_each_crisis_was_last_seen_round_trips_with_the_game()
        {
            Assert.True(Find.God.Activate(Arms));
            Advance(5);
            EdictNeed.Current.Note(Arms, Now);
            int at = Now;

            string xml = Scribe.SaveToString(Find.God, "god");
            GodManager loaded = Scribe.Load<GodManager>(xml, "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Find.God = loaded;
            Assert.Equal(at, EdictNeed.Current.LastNeededTick(Arms));
        }

        [Fact]
        public void In_the_cremating_ages_the_town_burns_strangers()
        {
            PlayerIn("Bronze");
            Assert.Equal(StrangersRite.Pyre, GraveyardInitiative.CurrentRite());
        }
    }
}
