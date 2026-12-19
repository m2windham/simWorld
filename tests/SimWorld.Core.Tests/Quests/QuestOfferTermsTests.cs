using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// A quest offer that pauses the game says who sends it, what it asks, what it pays and what refusing does
    /// (<see cref="QuestOfferTerms"/>, <see cref="QuestOfferText"/>, <see cref="QuestOfferView"/>).
    ///
    /// <para/>Before: the tribute letter read "A rival civilization demands tribute." with "Reward: nothing." and
    /// no figure anywhere — the demand was decided on silver nobody was shown, by a rival nobody was named. Every
    /// test here reads its expectation off the quest's own parts or the world, never a tuned literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class QuestOfferTermsTests : ContentTestBase
    {
        private const string Rival = "OutlanderCivilization";
        private const string RivalName = "Varn Reach";

        private readonly ITestOutputHelper output;

        public QuestOfferTermsTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        // ---- fixtures ----

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static (Faction player, Faction rival) TwoFactions()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed(Rival), RivalName, "F_Varn");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(rival);
            TributeStrength.Pose(player, rival);
            return (player, rival);
        }

        private static (CivilizationTarget target, Settlement seat) CivilizationHolding(int silver)
        {
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Seat", 0);
            if (silver > 0) seat.AddStore(Silver, silver);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return (target, seat);
        }

        private static Quest Generate(string script, float points = 140f)
        {
            var slate = new Slate();
            slate.Set("points", points);
            Quest quest = QuestGen.Generate(DefDatabase<QuestScriptDef>.GetNamed(script), slate);
            Find.QuestManager.Add(quest);
            return quest;
        }

        /// <summary>Offers <paramref name="script"/> through the real incident, so the letter is the one a game
        /// sends, and hands back the quest and its letter.</summary>
        private static (Quest quest, ChoiceLetter letter) Offer(string script, CivilizationTarget target, float points = 140f)
        {
            QuestScriptDef wanted = DefDatabase<QuestScriptDef>.GetNamed(script);
            if (wanted.rootSelectionWeight <= 0f) return OfferRetired(wanted, points);
            foreach (QuestScriptDef other in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                if (other != wanted) Find.QuestManager.Notify_QuestScriptFired(other, Find.TickManager.TicksGame);
            }
            IncidentDef give = DefDatabase<IncidentDef>.GetNamed("GiveQuest_Random");
            Assert.True(give.Worker.TryExecute(new IncidentParms { target = target, points = points, forced = true }));
            Quest quest = Find.QuestManager.QuestsListForReading.Last();
            Assert.Same(wanted, quest.root);
            ChoiceLetter letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Last();
            return (quest, letter);
        }

        /// <summary>A script the storyteller no longer draws (the free lost caravan, retired for the search party),
        /// offered the way <c>IncidentWorker_GiveQuest</c> offers a drawn one, so its letter can still be read.</summary>
        private static (Quest quest, ChoiceLetter letter) OfferRetired(QuestScriptDef script, float points)
        {
            var slate = new Slate();
            slate.Set("points", points);
            Quest quest = QuestGen.Generate(script, slate);
            Find.QuestManager.Add(quest);
            Find.QuestManager.Notify_QuestScriptFired(script, Find.TickManager.TicksGame);
            IncidentWorker_GiveQuest.Offer(quest);
            return (quest, Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Last());
        }

        private static PendingLetterView PendingFor(ChoiceLetter letter) =>
            GodViewSnapshot.Capture().PendingLetters.Single(p => p.LetterID == letter.letterID);

        private static int DelayBefore(Quest quest, QuestPart part) =>
            quest.PartsListForReading.OfType<QuestPart_Delay>().Single(d => d.outSignalCompleted == part.inSignal).delayTicks;

        // ---- the tribute demand ----

        [Fact]
        public void A_tribute_letter_names_the_rival_the_silver_and_when_it_falls_due()
        {
            TwoFactions();
            (CivilizationTarget target, _) = CivilizationHolding(500);
            (Quest quest, ChoiceLetter letter) = Offer("Quest_Tribute", target);
            output.WriteLine(letter.text);

            QuestPart_Tribute demand = quest.PartsListForReading.OfType<QuestPart_Tribute>().Single();
            int silver = (int)System.Math.Round(demand.silverDemanded, System.MidpointRounding.AwayFromZero);
            Assert.True(silver > 0, "the demand scales with the points it was bought at");

            Assert.StartsWith("From: " + RivalName + ".", letter.text);
            Assert.Contains("Asks: " + silver + " silver's worth in silver or goods from your stores, handed over "
                + GenDate.ToStringTicksToPeriod(DelayBefore(quest, demand)) + " after you accept; as your stores stand now, that would be "
                + silver + " silver.", letter.text);
            int drop = -(int)demand.goodwillOnRefusal;
            Assert.Contains("Risk: if your stores are short when it falls due, none is paid and the same happens as if you had refused.", letter.text);
            Assert.Contains("If you refuse: goodwill with " + RivalName + " falls by " + drop, letter.text);
            Assert.DoesNotContain("A quest is available", letter.text);
        }

        [Fact]
        public void The_tribute_falls_due_when_the_letter_says_it_does()
        {
            TwoFactions();
            (_, Settlement seat) = CivilizationHolding(500);
            Quest quest = Generate("Quest_Tribute");
            QuestPart_Tribute demand = quest.PartsListForReading.OfType<QuestPart_Tribute>().Single();
            int due = QuestOfferTerms.TicksAfterAcceptance(quest, demand);
            Assert.True(due > 0);

            quest.Accept();
            for (int i = 0; i < due - 1; i++)
            {
                Find.TickManager.DoSingleTick();
                quest.QuestTick();
            }
            Assert.Null(demand.Outcome);
            Find.TickManager.DoSingleTick();
            quest.QuestTick();
            Assert.NotNull(demand.Outcome);
            Assert.Equal(500 - QuestOfferTerms.SilverDemanded(quest), seat.StoreCountOf(Silver));
        }

        // ---- the lost caravan ----

        [Fact]
        public void A_caravan_offer_asks_nothing_and_says_whose_goodwill_and_when_it_pays()
        {
            TwoFactions();
            (CivilizationTarget target, _) = CivilizationHolding(0);
            (Quest quest, ChoiceLetter letter) = Offer("Quest_LostCaravan", target);
            output.WriteLine(letter.text);

            QuestPart_Reward reward = quest.PartsListForReading.OfType<QuestPart_Reward>().Single();
            Assert.StartsWith("From: " + RivalName + ".", letter.text);
            Assert.Contains("Asks: nothing.", letter.text);
            Assert.Contains("goodwill with " + RivalName + ", " + GenDate.ToStringTicksToPeriod(DelayBefore(quest, reward))
                + " after you accept.", letter.text);
            Assert.Contains("Risk: none to your people.", letter.text);
        }

        [Fact]
        public void With_no_rival_in_the_world_the_sender_is_its_kind_and_has_no_handle()
        {
            Find.FactionManager.Add(new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us"));
            (CivilizationTarget target, _) = CivilizationHolding(0);
            (_, ChoiceLetter letter) = Offer("Quest_LostCaravan", target);

            string kind = DefDatabase<FactionDef>.GetNamed(Rival).label!;
            string article = "aeiou".IndexOf(kind[0]) >= 0 ? "an " : "a ";
            Assert.Contains("From: " + article + kind + ".", letter.text);
            QuestOfferView offer = PendingFor(letter).Quest!;
            Assert.Null(offer.SenderCivilizationId);
            Assert.Null(offer.SenderStanding);
            Assert.Null(offer.SenderGoodwill);
        }

        // ---- refusing ----

        [Fact]
        public void If_you_refuse_says_what_rejecting_does_and_rejecting_does_exactly_that()
        {
            (Faction player, Faction rival) = TwoFactions();
            (CivilizationTarget target, Settlement seat) = CivilizationHolding(500);
            (Quest quest, ChoiceLetter letter) = Offer("Quest_Tribute", target);
            QuestPart_Tribute demand = quest.PartsListForReading.OfType<QuestPart_Tribute>().Single();
            int goodwill = player.GoodwillWith(rival);
            int drop = -(int)demand.goodwillOnRefusal;

            // A rival on middling terms: refusing costs the relation, and the words say no raid follows.
            string refusal = PendingFor(letter).Quest!.IfRefused;
            output.WriteLine(refusal);
            Assert.StartsWith("goodwill with " + RivalName + " falls by " + drop + "; they are not hostile, so no raid", refusal);
            Assert.Contains("ignoring the offer counts as refusing", refusal);
            Assert.Contains(GenDate.ToStringTicksToPeriod((int)(quest.root.declinedRefireDays * GenDate.TicksPerDay)), refusal);

            Assert.Equal(GodCommandOutcome.Done, GodCommands.ResolveLetterChoice(letter.letterID, 1).Outcome);
            Assert.Equal(QuestState.EndedOfferExpired, quest.State);
            Assert.Equal(goodwill - drop, player.GoodwillWith(rival));
            Assert.Empty(Find.Storyteller.incidentQueue.Queued);
            Assert.Equal(500, seat.StoreCountOf(Silver));
        }

        [Fact]
        public void An_offer_that_asks_nothing_still_costs_nothing_to_refuse()
        {
            (Faction player, Faction rival) = TwoFactions();
            (CivilizationTarget target, _) = CivilizationHolding(0);
            (_, ChoiceLetter letter) = Offer("Quest_LostCaravan", target);
            int goodwill = player.GoodwillWith(rival);

            Assert.StartsWith("nothing happens", PendingFor(letter).Quest!.IfRefused);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.ResolveLetterChoice(letter.letterID, 1).Outcome);
            Assert.Equal(goodwill, player.GoodwillWith(rival));
            Assert.Empty(Find.Storyteller.incidentQueue.Queued);
        }

        // ---- the god view's card ----

        [Fact]
        public void The_pending_letter_carries_the_terms_and_they_match_the_letter()
        {
            (Faction player, Faction rival) = TwoFactions();
            (CivilizationTarget target, _) = CivilizationHolding(500);
            (Quest quest, ChoiceLetter letter) = Offer("Quest_Tribute", target);

            QuestOfferView offer = PendingFor(letter).Quest!;
            Assert.Equal(quest.name, offer.QuestName);
            Assert.Equal(RivalName, offer.Sender);
            Assert.Equal(rival.loadID, offer.SenderCivilizationId);
            Assert.Equal(player.GoodwillWith(rival), offer.SenderGoodwill);
            Assert.NotNull(offer.SenderStanding);
            Assert.Equal(QuestOfferTerms.SilverDemanded(quest), offer.SilverAsked);
            Assert.Equal(500, offer.TreasurySilver);

            // The card and the letter are one set of words, read at the moment the offer arrived.
            Assert.Equal(QuestOfferText.Description(quest), offer.Description);
            Assert.StartsWith(RivalName + " demands tribute.", offer.Description);
            Assert.Contains("\n" + offer.Description + "\n", letter.text);
            Assert.Contains("Asks: " + offer.Asks + ".", letter.text);
            Assert.Contains("Reward: " + offer.Reward + ".", letter.text);
            Assert.Contains("Risk: " + offer.Risk + ".", letter.text);
            Assert.Contains("If you refuse: " + offer.IfRefused + ".", letter.text);
            Assert.Contains("The offer stands for " + offer.TimeLeftText + ".", letter.text);
        }

        [Fact]
        public void The_card_reads_the_treasury_and_the_time_left_now_not_when_the_letter_came()
        {
            TwoFactions();
            (CivilizationTarget target, Settlement seat) = CivilizationHolding(500);
            (Quest quest, ChoiceLetter letter) = Offer("Quest_Tribute", target);
            seat.SetStoreCount(Silver, 0); // spent after the letter came

            QuestOfferView before = PendingFor(letter).Quest!;
            Assert.Equal(0, before.TreasurySilver);
            Assert.False(before.CanPayNow);

            seat.AddStore(Silver, before.SilverAsked);
            for (int i = 0; i < GenDate.TicksPerHour; i++) Find.TickManager.DoSingleTick();

            QuestOfferView after = PendingFor(letter).Quest!;
            Assert.Equal(before.SilverAsked, after.TreasurySilver);
            Assert.True(after.CanPayNow);
            Assert.Equal(before.TicksLeftToAnswer - GenDate.TicksPerHour, after.TicksLeftToAnswer);
            Assert.Equal(quest.ticksUntilAcceptanceExpiry - GenDate.TicksPerHour, after.TicksLeftToAnswer);
            // The letter's own clock is the offer's, so a host reading either never shows two times.
            Assert.Equal(after.TicksLeftToAnswer, PendingFor(letter).TicksLeftToAnswer);
        }

        [Fact]
        public void A_demand_that_asks_no_silver_has_no_treasury_line()
        {
            TwoFactions();
            (CivilizationTarget target, _) = CivilizationHolding(300);
            (_, ChoiceLetter letter) = Offer("Quest_LostCaravan", target);

            QuestOfferView offer = PendingFor(letter).Quest!;
            Assert.Equal(0, offer.SilverAsked);
            Assert.Null(offer.TreasurySilver);
            Assert.Null(offer.CanPayNow);
            Assert.Equal("nothing", offer.Asks);
        }

        [Fact]
        public void A_letter_that_is_not_a_quest_offer_has_no_terms()
        {
            Find.LetterStack.ReceiveLetter(new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Question", text = "Yes?" });
            PendingLetterView pending = Assert.Single(GodViewSnapshot.Capture().PendingLetters);
            Assert.Null(pending.Quest);
            Assert.Null(pending.TicksLeftToAnswer);
            Assert.Null(pending.TimeLeftText);
        }

        // ---- persistence ----

        [Fact]
        public void The_terms_read_the_same_after_a_save_and_a_load()
        {
            TwoFactions();
            CivilizationHolding(500);
            Quest tribute = Generate("Quest_Tribute");
            Quest caravan = Generate("Quest_LostCaravan");
            var before = new List<string> { QuestOfferText.For(tribute), QuestOfferText.For(caravan) };

            string xml = Scribe.SaveToString(Find.QuestManager, "questManager");
            QuestManager loaded = Scribe.Load<QuestManager>(xml, "questManager", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            var after = loaded.QuestsListForReading.Select(QuestOfferText.For).ToList();
            Assert.Equal(before, after);
            Assert.Equal(QuestOfferTerms.SilverDemanded(tribute), QuestOfferTerms.SilverDemanded(loaded.QuestsListForReading[0]));
        }
    }
}
