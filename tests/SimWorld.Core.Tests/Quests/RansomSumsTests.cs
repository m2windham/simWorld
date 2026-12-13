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

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// Ransom and tribute arithmetic as the player meets it (backlog 130, chaotic seed 99): "Pay the ransom" was
    /// answered done and then found unaffordable the next day; a ransom went out in 848 rice without the letter
    /// saying it would be paid in food; a 6-silver tribute was paid with a 30-silver knife. The offer must say what
    /// will be handed over before the player answers, by the same plan the hand-over runs, and whether the stores can
    /// cover it at all.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RansomSumsTests : ContentTestBase
    {
        public RansomSumsTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Silver => EconomyThingDefOf.Silver!;
        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static (ChoicePose Pose, Quest Quest, QuestPart_Ransom Part) Taken()
        {
            ChoicePose pose = ChoicePose.New("1");
            pose.Raiders();
            pose.IntoRaidingSeason();
            var worker = (IncidentWorker_CaptiveTaken)DefDatabase<IncidentDef>.GetNamed("CaptiveTaken").Worker;
            Assert.True(worker.TryExecute(new IncidentParms { target = pose.Civ, points = 200f }));
            Quest quest = worker.LastQuest!;
            Clear(pose.Home);
            return (pose, quest, quest.PartsListForReading.OfType<QuestPart_Ransom>().Single());
        }

        private static void Clear(Settlement town)
        {
            foreach (ThingDef def in town.Stores.Keys.ToList()) town.SetStoreCount(def, 0);
        }

        private static string Asks(Quest quest) => QuestOfferTerms.AsksText(quest);

        [Fact]
        public void The_ransom_offer_says_what_would_be_handed_over_as_the_stores_stand()
        {
            (ChoicePose pose, Quest quest, QuestPart_Ransom part) = Taken();

            pose.Home.AddStore(Silver, part.ransom + 10);
            Assert.Contains("as your stores stand now, that would be " + part.ransom + " silver", Asks(quest));

            Clear(pose.Home);
            pose.Home.AddStore(Def("Cloth"), 1000);
            Assert.Contains("that would be ", Asks(quest));
            Assert.Contains("cloth", Asks(quest));
            Assert.DoesNotContain(" silver,", Asks(quest));

            Clear(pose.Home);
            pose.Home.AddStore(Def("RawRice"), 4000);
            Assert.Contains("rice", Asks(quest)); // paid in food, and the letter says so before the answer

            Clear(pose.Home);
            pose.Home.AddStore(Silver, part.ransom - 1);
            Assert.Contains("your stores hold only " + (part.ransom - 1) + " silver's worth now", Asks(quest));
        }

        [Fact]
        public void Accepting_is_refused_exactly_when_the_payment_would_fail()
        {
            foreach (int delta in new[] { -1, 0, 25 })
            {
                (ChoicePose pose, Quest quest, QuestPart_Ransom part) = Taken();
                pose.Home.AddStore(Silver, part.ransom + delta);

                string? refusal = QuestAcceptRefusal.For(quest);
                ChoiceLetter letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Single(l => ReferenceEquals(l.quest, quest));
                bool? canPay = GodViewSnapshot.Capture().PendingLetters.Single(p => p.LetterID == letter.letterID).Quest!.CanPayNow;

                quest.Accept();

                Assert.Equal(refusal == null, part.paid);
                Assert.Equal(part.paid, canPay);
                if (refusal != null)
                {
                    Assert.Contains("only " + (part.ransom + delta) + " silver's worth", refusal);
                    Assert.Contains("the " + part.ransom + " that must be handed over when you accept", refusal);
                }
            }
        }

        [Fact]
        public void The_letter_command_refuses_a_ransom_the_stores_cannot_cover_and_says_why()
        {
            foreach (int delta in new[] { -1, 0 })
            {
                (ChoicePose pose, Quest quest, QuestPart_Ransom part) = Taken();
                pose.Home.AddStore(Silver, part.ransom + delta);
                ChoiceLetter letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Single(l => ReferenceEquals(l.quest, quest));
                int accept = letter.choices.FindIndex(c => c.kind == LetterChoiceKind.AcceptQuest);
                Assert.True(accept >= 0);

                GodCommandResult result = GodCommands.ResolveLetterChoice(letter.letterID, accept);
                if (delta < 0)
                {
                    Assert.Equal(GodCommandOutcome.Refused, result.Outcome);
                    Assert.Contains("the " + part.ransom + " that must be handed over when you accept", result.Reason);
                    Assert.False(part.paid);
                    Assert.Equal(QuestState.NotYetAccepted, quest.State);
                }
                else
                {
                    Assert.Equal(GodCommandOutcome.Done, result.Outcome);
                    Assert.True(part.paid);
                }
            }
        }

        [Fact]
        public void A_tribute_or_an_offer_that_asks_nothing_on_acceptance_is_never_refused_here()
        {
            (ChoicePose pose, Quest quest, _) = Taken();
            Assert.NotNull(QuestAcceptRefusal.For(quest)); // a ransom with empty stores
            quest.Accept();
            Assert.Null(QuestAcceptRefusal.For(quest)); // answered: nothing left to refuse
            Assert.Null(QuestAcceptRefusal.For(null));
        }

        [Fact]
        public void A_ransom_paid_in_goods_names_them_and_a_far_overpayment_in_the_letter()
        {
            (ChoicePose pose, Quest quest, QuestPart_Ransom part) = Taken();
            int bow = (int)TradeUtility.BaseMarketValue(Def("Bow_Recurve"));
            int bows = part.ransom / bow + 1;
            pose.Home.AddStore(Def("Bow_Recurve"), bows);

            quest.Accept();

            Assert.True(part.paid);
            Assert.Contains("bow", part.handedOver);
            string text = Find.LetterStack.LettersListForReading.Last().text;
            Assert.Contains("Handed over " + part.handedOver, text);
            int handed = bows * bow - pose.Home.StoreCountOf(Def("Bow_Recurve")) * bow;
            Assert.Equal(TributeBurden.Overshoots(part.ransom, handed), part.handedOver.Contains("nothing smaller was in store"));
        }

        [Fact]
        public void A_tribute_receipt_says_when_it_ran_far_over_the_sum()
        {
            var demander = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Red Tribe", "F_Red");
            var knife = new TributeOutcome(true, 6, 30, 30, 0, "Bramblemarsh", handedOverText: "1 knife");
            var exact = new TributeOutcome(true, 60, 60, 60, 0, "Bramblemarsh", handedOverText: "60 silver");

            string far = TributeOfferTerms.PaidText(demander, knife, -1, settledNow: false);
            string even = TributeOfferTerms.PaidText(demander, exact, -1, settledNow: false);

            Assert.Contains("1 knife (30 silver's worth, against the 6 asked: nothing smaller was in store)", far);
            Assert.Contains("60 silver (60 silver's worth)", even);
            Assert.DoesNotContain("nothing smaller", even);
        }
    }
}
