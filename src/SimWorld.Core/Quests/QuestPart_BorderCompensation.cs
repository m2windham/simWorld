using System;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// Paying a close neighbour for the harm the land quarrels have done, before they turn to a feud
    /// (<see cref="BorderFriction"/>'s last warning, backlog 102 and 112). Paying hands silver or goods over out of the
    /// seat's stores, as a tribute or a ransom is paid (<see cref="TributeBurden.TryHandOver"/>), and gives them to the
    /// neighbour as a gift (<see cref="TradeTrust.RecordGift"/>): their goodwill rises by what such a gift earns, and the
    /// gift counts as contact, so the quarrels go quiet for a while (<see cref="BorderFriction.ContactGraceDays"/>).
    /// Refusing, or letting the offer lapse, hands nothing over and the slide goes on.
    /// <para/>
    /// Real-life analogue: the wergild of Germanic law and the éraic of Irish Brehon law, the price paid to the kin of
    /// someone wronged so that a quarrel did not become a blood feud; and on the Anglo-Scottish border the "bills" the
    /// wardens heard at the Days of Truce, where stolen cattle were paid for.
    /// </summary>
    public sealed class QuestPart_BorderCompensation : QuestPart, IQuestOfferTermsPart
    {
        public const string ChroniclePrefix = "Feud: ";

        public string neighbourLoadId = "";
        public string neighbourName = "";

        /// <summary>What paying for the harm asks, in silver's worth.</summary>
        public int price;

        /// <summary>Days to open enmity at the rate the offer was made at; -1 when it was not falling.</summary>
        public int daysToHostile = -1;

        /// <summary>Whether it was paid (for the view and tests).</summary>
        public bool paid;

        /// <summary>What was handed over, in words; "" when nothing was.</summary>
        public string handedOver = "";

        /// <summary>The neighbour as it stands now, or null when it is gone.</summary>
        public Faction? Neighbours()
        {
            if (string.IsNullOrEmpty(neighbourLoadId)) return null;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (f.loadID == neighbourLoadId) return f.defeated ? null : f;
            }
            return null;
        }

        /// <summary>
        /// Puts the offer before the player: builds the quest from <paramref name="situation"/> (the letter's opening,
        /// <see cref="BorderFriction.Situation"/>) and sends a choice letter whose two answers say what they do.
        /// </summary>
        public static Quest Offer(Faction player, Faction them, int price, string situation, int daysToHostile)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (them == null) throw new ArgumentNullException(nameof(them));
            var slate = new Slate();
            slate.Set(BorderCompensationTerms.NeighbourIdKey, them.loadID);
            slate.Set(BorderCompensationTerms.NeighbourNameKey, them.name);
            slate.Set(BorderCompensationTerms.PriceKey, price);
            slate.Set(BorderCompensationTerms.SituationKey, situation);
            slate.Set(BorderCompensationTerms.DaysKey, daysToHostile);
            Quest quest = QuestGen.Generate(BorderQuestDefOf.Quest_BorderCompensation, slate);
            Find.QuestManager.Add(quest);
            Find.QuestManager.Notify_QuestScriptFired(quest.root, Find.TickManager.TicksGame);
            Find.Storyteller?.RecordChronicle(ChroniclePrefix + "the quarrels with " + them.name + " near a feud; they would take "
                + Num(price) + " silver's worth for the harm done.");

            LetterDef def = LetterDefOf.AcceptQuest;
            var letter = (ChoiceLetter)Activator.CreateInstance(def.letterClass)!;
            letter.def = def;
            letter.label = quest.name;
            letter.text = QuestOfferText.For(quest);
            letter.quest = quest;
            // The kind survives a save and rebuilds the delegate on load (IncidentWorker_GiveQuest does the same).
            letter.choices.Add(new LetterChoice(BorderCompensationTerms.PayLabel, () => quest.Accept(), LetterChoiceKind.AcceptQuest));
            letter.choices.Add(new LetterChoice(BorderCompensationTerms.RefuseLabel, () => quest.Reject(), LetterChoiceKind.RejectQuest));
            if (quest.ticksUntilAcceptanceExpiry >= 0) letter.SetTimeout(quest.ticksUntilAcceptanceExpiry, null);
            Find.LetterStack.ReceiveLetter(letter);
            return quest;
        }

        // ---- accepted: pay ----

        public override void Enable(Signal signal)
        {
            base.Enable(signal);
            Faction? player = Find.FactionManager.OfPlayer;
            Faction? them = Neighbours();
            if (player == null || them == null || them.IsPermanentEnemy)
            {
                Find.LetterStack.ReceiveLetter("No one to pay", neighbourName + " are gone, so nothing was handed over.",
                    LetterDefOf.NeutralEvent);
                quest.End(QuestEndOutcome.Invalid);
                return;
            }

            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            TributeHandOver handOver = TributeBurden.TryHandOver(treasury, price);
            if (handOver.Total <= 0)
            {
                Find.Storyteller.RecordChronicle(ChroniclePrefix + RefugeeTerms.PlaceLabel(treasury) + " could not raise the price of"
                    + " the harm done to " + neighbourName + ".");
                Find.LetterStack.ReceiveLetter("Nothing to pay " + neighbourName + " with",
                    RefugeeTerms.PlaceLabel(treasury) + "'s stores could not cover " + Num(price) + " silver's worth, so nothing was"
                    + " handed over, and the quarrels with " + neighbourName + " go on.", LetterDefOf.NegativeEvent);
                quest.End(QuestEndOutcome.Fail);
                return;
            }

            int before = player.GoodwillWith(them);
            TradeTrust.RecordGift(player, them, handOver.Total);
            int after = player.GoodwillWith(them);
            BorderFrictionRecord? rec = player.RelationWith(them, allowNull: true)?.border;
            if (rec != null)
            {
                // The harm is paid for: what had worn away is settled, and the next slide is warned again from the top.
                rec.carry = 0f;
                if (rec.warned > 1) rec.warned = 1;
            }
            paid = true;
            handedOver = TributeBurden.ReceiptText(handOver.Description, price, handOver.Total);
            Find.Storyteller.RecordChronicle(ChroniclePrefix + "paid " + neighbourName + " " + handedOver + " for the harm done.");
            Find.LetterStack.ReceiveLetter("Harm paid for: " + neighbourName,
                "Handed over " + handedOver + " to " + neighbourName + " for the harm done between our peoples. They hold us at "
                + Num(after) + " goodwill now (it was " + Num(before) + "), and the quarrels should go quiet for a while. They"
                + " will start again if the two peoples lose touch.", LetterDefOf.NeutralEvent);
            quest.End(QuestEndOutcome.Success);
        }

        // ---- refused, or left to lapse ----

        public override void Notify_OfferDeclined()
        {
            if (paid) return;
            Find.Storyteller.RecordChronicle(ChroniclePrefix + "nothing was paid to " + neighbourName + ", and the quarrels go on.");
        }

        // ---- the offer's words (IQuestOfferTermsPart) ----

        Faction? IQuestOfferTermsPart.OfferSender => Neighbours();

        string IQuestOfferTermsPart.OfferSenderText => neighbourName;

        int IQuestOfferTermsPart.OfferSilverAsked => price;

        string IQuestOfferTermsPart.OfferAsksText =>
            RansomTerms.WithPreview(Num(price) + " silver's worth in silver or goods from your stores, handed to " + neighbourName
                + " when you accept", price);

        string IQuestOfferTermsPart.OfferRewardText
        {
            get
            {
                Faction? player = Find.FactionManager.OfPlayer;
                Faction? them = Neighbours();
                int gain = player == null || them == null ? 0 : TradeTrust.GiftGoodwillChange(player, them, price);
                int now = player == null || them == null ? 0 : player.GoodwillWith(them);
                return "their goodwill rises by about " + Num(gain) + " (to about " + Num(now + gain) + "), and with the harm"
                    + " paid for the quarrels stop for about " + Num((int)BorderFriction.ContactGraceDays) + " days and come back"
                    + " only slowly; trade and gifts keep them quiet longer";
            }
        }

        string IQuestOfferTermsPart.OfferRiskText =>
            "if your stores cannot cover it when you answer, nothing is handed over and it is the same as refusing";

        string IQuestOfferTermsPart.OfferIfRefusedText =>
            "nothing is paid and the quarrels go on"
            + (daysToHostile > 0 ? ": about " + Num(daysToHostile) + " days to open enmity at the present rate" : "")
            + ". Trade, gifts or a non-aggression pact can still keep the peace. Ignoring the offer counts as refusing";

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref neighbourLoadId, "neighbourLoadId", "");
            Scribe_Values.Look(ref neighbourName, "neighbourName", "");
            Scribe_Values.Look(ref price, "price");
            Scribe_Values.Look(ref daysToHostile, "daysToHostile", -1);
            Scribe_Values.Look(ref paid, "paid");
            Scribe_Values.Look(ref handedOver, "handedOver", "");
        }
    }

    /// <summary>Builds <see cref="QuestPart_BorderCompensation"/> from the slate <see cref="QuestPart_BorderCompensation.Offer"/>
    /// writes. Never runs without one, so the storyteller's random quest draw never offers it on its own.</summary>
    public sealed class QuestNode_BorderCompensation : QuestNode
    {
        protected override bool TestRunInt(Slate slate) => slate.Exists(BorderCompensationTerms.NeighbourIdKey);

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            var part = new QuestPart_BorderCompensation
            {
                inSignal = CurrentInSignal,
                neighbourLoadId = slate.Get<string>(BorderCompensationTerms.NeighbourIdKey) ?? "",
                neighbourName = slate.Get<string>(BorderCompensationTerms.NeighbourNameKey) ?? "",
                price = slate.Get(BorderCompensationTerms.PriceKey, 0),
                daysToHostile = slate.Get(BorderCompensationTerms.DaysKey, -1),
            };
            QuestGen.AddPart(part);
            QuestGen.quest.name = "Feud brewing with " + part.neighbourName;
            QuestGen.quest.description = slate.Get<string>(BorderCompensationTerms.SituationKey) ?? "";
        }
    }

    /// <summary>Keys and words of an offer to pay for the harm.</summary>
    public static class BorderCompensationTerms
    {
        /// <summary>The answer that pays.</summary>
        public const string PayLabel = "Pay for the harm";

        /// <summary>The answer that does not.</summary>
        public const string RefuseLabel = "Let it be";

        internal const string NeighbourIdKey = "borderNeighbourId";
        internal const string NeighbourNameKey = "borderNeighbourName";
        internal const string PriceKey = "borderPrice";
        internal const string SituationKey = "borderSituation";
        internal const string DaysKey = "borderDaysToHostile";

        /// <summary>The open offer to pay <paramref name="them"/>, or null.</summary>
        public static QuestPart_BorderCompensation? OpenOffer(Faction them)
        {
            if (them == null) throw new ArgumentNullException(nameof(them));
            foreach (Quest q in Find.QuestManager.QuestsListForReading)
            {
                if (q.State != QuestState.NotYetAccepted) continue;
                foreach (QuestPart part in q.PartsListForReading)
                {
                    if (part is QuestPart_BorderCompensation b && b.neighbourLoadId == them.loadID) return b;
                }
            }
            return null;
        }

        /// <summary>Whether an offer to pay <paramref name="them"/> still waits on its answer.</summary>
        public static bool AnyOpenOffer(Faction them) => OpenOffer(them) != null;
    }
}
