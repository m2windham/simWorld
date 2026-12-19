using System;
using System.Globalization;

using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// A ransom for one of ours, held by a hostile people (backlog 85). The capture has already happened
    /// (<see cref="IncidentWorker_CaptiveTaken"/>) and the captive is in a <see cref="CaptiveHold"/>; this part is the
    /// answer. Paying hands the ransom over out of the seat's stores, in silver or goods, as a tribute is paid
    /// (<see cref="TributeBurden.TryHandOver"/>), and the captive comes home after the road from the camp. Refusing,
    /// ignoring the offer until the envoys leave, or accepting with stores that cannot cover it, leaves them in the
    /// captors' hands, where the hold decides what becomes of them (<see cref="CaptiveHold.Refused"/>).
    /// <para/>
    /// Real-life analogue: medieval ransoms (Richard I's, set at about two years of England's revenue), the
    /// redemption of Barbary captives by the Trinitarian and Mercedarian orders and the parish collections for them,
    /// and Viking thrall-taking. Families pressed their towns to pay; towns weighed the coin against the person and
    /// against teaching the takers that it paid.
    /// </summary>
    public sealed class QuestPart_Ransom : QuestPart, IQuestOfferTermsPart
    {
        public int captiveId = -1;
        public string captiveName = "";
        public int captiveAge;
        public string captorLoadId = "";
        public string captorName = "";
        public string homeName = "";

        /// <summary>What the captors ask, in silver's worth.</summary>
        public int ransom;

        /// <summary>The road from the camp to the town, in ticks.</summary>
        public int travelTicks;

        /// <summary>How many ransoms these captors had been paid by us before this one (<see cref="RansomTerms.PaidTo"/>),
        /// as it stood when they asked.</summary>
        public int paidBefore;

        /// <summary>Whether the ransom was handed over (for the view and tests).</summary>
        public bool paid;

        /// <summary>What was handed over, in words ("120 silver, 40 rice"); "" when nothing was.</summary>
        public string handedOver = "";

        /// <summary>The hold the captive is in, while they are still held.</summary>
        public CaptiveHold? Hold() => CaptiveHold.Of(captiveId);

        /// <summary>The captors as they stand now, or null when they are gone.</summary>
        public Faction? Captors()
        {
            if (string.IsNullOrEmpty(captorLoadId)) return null;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (f.loadID == captorLoadId) return f.defeated ? null : f;
            }
            return null;
        }

        // ---- accepted: pay ----

        public override void Enable(Signal signal)
        {
            base.Enable(signal);
            CaptiveHold? hold = Hold();
            if (hold == null || hold.Fate != CaptiveFate.AwaitingAnswer)
            {
                Find.LetterStack.ReceiveLetter("No ransom to pay", captiveName + " is no longer in " + captorName
                    + "'s hands, so nothing was handed over.", LetterDefOf.NeutralEvent);
                quest.End(QuestEndOutcome.Invalid);
                return;
            }

            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            TributeHandOver handOver = TributeBurden.TryHandOver(treasury, ransom);
            if (handOver.Total <= 0)
            {
                hold.Refused();
                Find.Storyteller.RecordChronicle(RansomTerms.ChroniclePrefix + RefugeeTerms.PlaceLabel(treasury)
                    + " could not raise " + captiveName + "'s ransom, and " + captorName + " keep them.");
                Find.LetterStack.ReceiveLetter("Ransom not raised: " + captiveName,
                    RefugeeTerms.PlaceLabel(treasury) + "'s stores could not cover " + Num(ransom) + " silver's worth, so nothing"
                    + " was handed over and " + captiveName + " stays in " + captorName + "'s hands. Their family takes it hard.",
                    LetterDefOf.NegativeEvent);
                quest.End(QuestEndOutcome.Fail);
                return;
            }

            paid = true;
            handedOver = TributeBurden.ReceiptText(handOver.Description, ransom, handOver.Total);
            hold.Ransom();
            Find.Storyteller.RecordChronicle(RansomTerms.ChroniclePrefix + captiveName + " ransomed from " + captorName
                + " for " + handedOver + ".");
            Find.LetterStack.ReceiveLetter("Ransom paid: " + captiveName,
                "Handed over " + handedOver + " to " + captorName + ". " + captiveName + " should be home in about "
                + RansomTerms.Period(hold.TravelTicks) + ".", LetterDefOf.NeutralEvent);
            quest.End(QuestEndOutcome.Success);
        }

        // ---- refused, or left to lapse ----

        public override void Notify_OfferDeclined()
        {
            CaptiveHold? hold = Hold();
            if (hold == null || hold.Fate != CaptiveFate.AwaitingAnswer) return;
            hold.Refused();
            Find.Storyteller.RecordChronicle(RansomTerms.ChroniclePrefix + "no ransom was paid for " + captiveName
                + ", and " + captorName + " keep them.");
        }

        // ---- the offer's words (IQuestOfferTermsPart) ----

        Faction? IQuestOfferTermsPart.OfferSender => Captors();

        string IQuestOfferTermsPart.OfferSenderText => captorName;

        int IQuestOfferTermsPart.OfferSilverAsked => ransom;

        string IQuestOfferTermsPart.OfferAsksText =>
            RansomTerms.WithPreview(Num(ransom) + " silver's worth in silver or goods from your stores, handed over when you accept", ransom);

        string IQuestOfferTermsPart.OfferRewardText =>
            captiveName + " (" + Num(captiveAge) + ") comes home to " + homeName + " about " + RansomTerms.Period(travelTicks)
            + " after you pay";

        string IQuestOfferTermsPart.OfferRiskText =>
            "if your stores cannot cover it when you answer, nothing is handed over and it is the same as refusing";

        string IQuestOfferTermsPart.OfferIfRefusedText =>
            captiveName + " stays in " + captorName + "'s hands: about " + RansomTerms.InTen(CaptiveHold.SoldChance)
            + " in 10 such captives are sold far away and never seen again, about " + RansomTerms.InTen(CaptiveHold.EscapeChance)
            + " in 10 escape within weeks, and the rest come home only after years; their family will take it hard."
            + " Ignoring the offer counts as refusing";

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref captiveId, "captiveId", -1);
            Scribe_Values.Look(ref captiveName, "captiveName", "");
            Scribe_Values.Look(ref captiveAge, "captiveAge");
            Scribe_Values.Look(ref captorLoadId, "captorLoadId", "");
            Scribe_Values.Look(ref captorName, "captorName", "");
            Scribe_Values.Look(ref homeName, "homeName", "");
            Scribe_Values.Look(ref ransom, "ransom");
            Scribe_Values.Look(ref travelTicks, "travelTicks");
            Scribe_Values.Look(ref paidBefore, "paidBefore");
            Scribe_Values.Look(ref paid, "paid");
            Scribe_Values.Look(ref handedOver, "handedOver", "");
        }
    }

    /// <summary>Builds <see cref="QuestPart_Ransom"/> from the capture the slate describes
    /// (<see cref="IncidentWorker_CaptiveTaken"/> writes it). Never runs without one, so the storyteller's random quest
    /// draw never offers a ransom for nobody.</summary>
    public sealed class QuestNode_Ransom : QuestNode
    {
        protected override bool TestRunInt(Slate slate) => slate.Exists(RansomTerms.CaptiveIdKey);

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_Ransom()
            {
                inSignal = CurrentInSignal,
                captiveId = slate.Get(RansomTerms.CaptiveIdKey, -1),
                captiveName = slate.Get<string>(RansomTerms.CaptiveNameKey) ?? "",
                captiveAge = slate.Get(RansomTerms.CaptiveAgeKey, 0),
                captorLoadId = slate.Get<string>(RansomTerms.CaptorIdKey) ?? "",
                captorName = slate.Get<string>(RansomTerms.CaptorNameKey) ?? "",
                homeName = slate.Get<string>(RansomTerms.HomeNameKey) ?? "",
                ransom = slate.Get(RansomTerms.RansomKey, 0),
                travelTicks = slate.Get(RansomTerms.TravelTicksKey, GenDate.TicksPerDay),
                paidBefore = slate.Get(RansomTerms.PaidBeforeKey, 0),
            };
            QuestGen.AddPart(part);
            QuestGen.quest.name = "Ransom for " + part.captiveName;
            QuestGen.quest.description = part.captiveName + " was seized outside " + part.homeName + " by " + part.captorName
                + ", who hold them and ask a ransom." + RansomTerms.PaidBeforeText(part.captorName, part.paidBefore);
        }
    }

    /// <summary>What a ransom asks and the words around it.</summary>
    public static class RansomTerms
    {
        public const string ChroniclePrefix = "Captive: ";

        internal const string CaptiveIdKey = "captiveId";
        internal const string CaptiveNameKey = "captiveName";
        internal const string CaptiveAgeKey = "captiveAge";
        internal const string CaptorIdKey = "captorLoadId";
        internal const string CaptorNameKey = "captorName";
        internal const string HomeNameKey = "captiveHome";
        internal const string RansomKey = "ransom";
        internal const string TravelTicksKey = "ransomTravelTicks";
        internal const string PaidBeforeKey = "ransomsPaidBefore";

        /// <summary>What a captive of no particular skill is held for, in silver's worth.</summary>
        public const int BaseRansom = 100;

        /// <summary>What each level of the captive's best skill adds: a smith or a healer was priced higher than a
        /// field hand, as a knight was priced above a man-at-arms.</summary>
        public const int RansomPerSkillLevel = 15;

        /// <summary>
        /// The ransom for <paramref name="captive"/>: <see cref="BaseRansom"/> and <see cref="RansomPerSkillLevel"/> for
        /// each level of their best skill, raised by <see cref="TributeBurden.Escalation"/> for each ransom these captors
        /// were paid by us before (<paramref name="paidBefore"/>), rounded to tens. Captors priced a captive by what the
        /// captive was worth to those who would pay, not by the size of the town's treasury, so a poor town may be asked
        /// more than it holds.
        /// <para/>
        /// <b>Paying teaches the takers.</b> The Barbary corsairs raised their prices as the redemptionist orders and the
        /// parish collections paid them, and the coasts that paid were the coasts they came back to; the Danes did the same
        /// with Danegeld, which is why the tribute's escalation is used here too. Round 4 review, chaotic seed 101: one band
        /// seized three people in 180 days and was paid at once each time, for 340, 190 and 370 silver's worth, so paying
        /// was never a decision.
        /// </summary>
        public static int Price(Pawn captive, int paidBefore = 0)
        {
            int best = 0;
            if (captive?.skills != null)
            {
                foreach (Work.SkillRecord s in captive.skills.skills)
                {
                    if (s.Level > best) best = s.Level;
                }
            }
            double raw = (BaseRansom + RansomPerSkillLevel * best) * (double)TributeBurden.Escalation(paidBefore);
            return (int)(Math.Round(raw / 10.0, MidpointRounding.AwayFromZero) * 10);
        }

        /// <summary>How many ransoms <paramref name="captors"/> have been paid by us: every ransom quest naming them that
        /// was handed over.</summary>
        public static int PaidTo(Faction captors)
        {
            if (captors == null) throw new ArgumentNullException(nameof(captors));
            int n = 0;
            foreach (Quest q in Find.QuestManager.QuestsListForReading)
            {
                foreach (QuestPart part in q.PartsListForReading)
                {
                    if (part is QuestPart_Ransom r && r.paid && r.captorLoadId == captors.loadID) n++;
                }
            }
            return n;
        }

        /// <summary>" They have been paid for 2 of ours before, and ask more each time." when they have; "" otherwise.</summary>
        internal static string PaidBeforeText(string captorName, int paidBefore)
        {
            if (paidBefore <= 0) return "";
            string who = string.IsNullOrEmpty(captorName) ? "They" : captorName;
            return " " + who + " have been paid for " + (paidBefore == 1 ? "one of ours" : paidBefore.ToString(CultureInfo.InvariantCulture) + " of ours")
                + " before, and ask more each time.";
        }

        /// <summary><paramref name="asks"/>, followed by what paying <paramref name="value"/> would hand over out of
        /// the treasury as it stands now (<see cref="TributeBurden.PreviewText"/>), so the player knows before they
        /// answer whether it is silver, cloth or the town's grain, and whether the stores can cover it at all
        /// (backlog 130).</summary>
        internal static string WithPreview(string asks, int value)
        {
            string preview = TributeBurden.PreviewText(QuestCivilization.TreasuryOf(QuestCivilization.Current), value);
            return preview.Length == 0 ? asks : asks + "; " + preview;
        }

        /// <summary>"3 days", "2 years", "5 hours".</summary>
        public static string Period(int ticks) => GenDate.ToStringTicksToPeriod(Math.Max(1, ticks));

        /// <summary>A chance as a whole number out of ten, at least 1.</summary>
        internal static string InTen(float chance) =>
            Math.Max(1, (int)Math.Round(chance * 10f, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);

        /// <summary>The open ransom offer for the captive with thing id <paramref name="captiveId"/>, or null.</summary>
        public static QuestPart_Ransom? OpenOffer(int captiveId)
        {
            foreach (Quest q in Find.QuestManager.QuestsListForReading)
            {
                if (q.State != QuestState.NotYetAccepted) continue;
                foreach (QuestPart part in q.PartsListForReading)
                {
                    if (part is QuestPart_Ransom r && r.captiveId == captiveId) return r;
                }
            }
            return null;
        }

        /// <summary>Whether any ransom offer still waits on its answer.</summary>
        public static bool AnyOpenOffer()
        {
            foreach (Quest q in Find.QuestManager.QuestsListForReading)
            {
                if (q.State != QuestState.NotYetAccepted) continue;
                foreach (QuestPart part in q.PartsListForReading)
                {
                    if (part is QuestPart_Ransom) return true;
                }
            }
            return false;
        }
    }
}
