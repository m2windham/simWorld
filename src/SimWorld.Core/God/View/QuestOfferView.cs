using SimWorld.Factions;
using SimWorld.Quests;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>
    /// The terms of a quest offer that is waiting for an answer, laid out for a decision: who is asking, what
    /// they ask, what it pays, what can go wrong, what refusing does and how long is left to answer. Hangs off
    /// <see cref="PendingLetterView.Quest"/>.
    ///
    /// <para/>Why a second form of what the letter's text already says: the text was written when the offer
    /// arrived, and two things in it move while the game sits paused on it — how long is left, and what the
    /// treasury holds against a demand. This is read at <see cref="GodViewSnapshot.Capture(int)"/> time. Every
    /// field is the same wording <see cref="QuestOfferText"/> builds the letter from
    /// (<see cref="QuestOfferTerms"/>), so the card and the letter cannot disagree about the terms.
    ///
    /// <para/>Values only. The sender is a name, a standing and the <see cref="FactionRelationView.CivilizationId"/>
    /// handle Diplomacy already uses, never the <see cref="Faction"/>.
    /// </summary>
    public sealed class QuestOfferView
    {
        internal QuestOfferView(
            string questName, string description, string sender, string? senderCivilizationId, DiplomaticStanding? senderStanding,
            int? senderGoodwill, string asks, int silverAsked, int? treasurySilver, string reward, string risk,
            string ifRefused, int? ticksLeftToAnswer, bool? canPayNow = null, int? daysOfFoodNow = null, int? daysOfFoodWithThem = null)
        {
            this.canPayNow = canPayNow;
            DaysOfFoodNow = daysOfFoodNow;
            DaysOfFoodWithThem = daysOfFoodWithThem;
            QuestName = questName;
            Description = description;
            Sender = sender;
            SenderCivilizationId = senderCivilizationId;
            SenderStanding = senderStanding;
            SenderGoodwill = senderGoodwill;
            Asks = asks;
            SilverAsked = silverAsked;
            TreasurySilver = treasurySilver;
            Reward = reward;
            Risk = risk;
            IfRefused = ifRefused;
            TicksLeftToAnswer = ticksLeftToAnswer;
        }

        public string QuestName { get; }

        /// <summary>The offer in a sentence, as the letter opens with it: "A rival civilization demands tribute or
        /// threatens reprisal."</summary>
        public string Description { get; }

        /// <summary>Who the offer comes from: the civilization's own name ("Varn Reach"); its kind when this world
        /// holds none of that kind ("an outlander civilization"); "" when nobody sends it.</summary>
        public string Sender { get; }

        /// <summary>The sender's <see cref="FactionRelationView.CivilizationId"/>, to find it on the Diplomacy
        /// screen; null when the sender is not a civilization in this world.</summary>
        public string? SenderCivilizationId { get; }

        /// <summary>The player civilization's standing with the sender now; null with no sender in this world.</summary>
        public DiplomaticStanding? SenderStanding { get; }

        /// <summary>The player civilization's goodwill with the sender now; null with no sender in this world.</summary>
        public int? SenderGoodwill { get; }

        /// <summary>What accepting commits the civilization to: "140 silver's worth in silver or goods from your stores, handed over 5 days
        /// after you accept", or "nothing".</summary>
        public string Asks { get; }

        /// <summary>Silver demanded; 0 when the offer asks for none.</summary>
        public int SilverAsked { get; }

        /// <summary>What the treasury a demand is paid from could hand over now, in silver and goods at market value
        /// (a demand is met in either since backlog 16; the name is kept so the host's binding holds) — null when
        /// the offer asks for no silver, or there is no treasury. Beside <see cref="SilverAsked"/> it answers "can we
        /// pay?".</summary>
        public int? TreasurySilver { get; }

        /// <summary>What it pays and when: "200 silver and 5 goodwill with Varn Reach, 3 days after you accept",
        /// or "nothing".</summary>
        public string Reward { get; }

        /// <summary>What can go wrong in accepting.</summary>
        public string Risk { get; }

        /// <summary>What answering "Reject" does.</summary>
        public string IfRefused { get; }

        /// <summary>Game ticks left before the offer lapses on its own; null when it never lapses.</summary>
        public int? TicksLeftToAnswer { get; }

        /// <summary>"3 days", "5 hours" — <see cref="TicksLeftToAnswer"/> in words; null when it never lapses.</summary>
        public string? TimeLeftText => TicksLeftToAnswer.HasValue ? GenDate.ToStringTicksToPeriod(TicksLeftToAnswer.Value) : null;

        /// <summary>Whether the treasury could hand over what is asked for now; null when nothing is asked or there is
        /// no treasury to read. Read by the plan the hand-over itself runs (<see cref="TributeBurden.Plan"/>), so a yes
        /// here is a payment that goes through (backlog 130).</summary>
        public bool? CanPayNow => SilverAsked > 0 && TreasurySilver.HasValue
            ? canPayNow ?? TreasurySilver.Value >= SilverAsked
            : (bool?)null;

        private readonly bool? canPayNow;

        /// <summary>For an offer of people to take in (refugees): whole days the town's food put by feeds its people
        /// now. Null for any other offer, or with no town or nobody to feed. Beside <see cref="DaysOfFoodWithThem"/> it
        /// answers "can we feed them?" the way <see cref="CanPayNow"/> answers "can we pay?" (backlog 123).</summary>
        public int? DaysOfFoodNow { get; }

        /// <summary>For an offer of people to take in: whole days the same food would feed everyone once they are
        /// taken in. Null as <see cref="DaysOfFoodNow"/> is.</summary>
        public int? DaysOfFoodWithThem { get; }

        internal static QuestOfferView Of(Quest quest)
        {
            Faction? sender = QuestOfferTerms.Sender(quest);
            Faction? player = Find.FactionManager.OfPlayer;
            DiplomaticStanding? standing = null;
            int? goodwill = null;
            if (sender != null && player != null)
            {
                goodwill = player.GoodwillWith(sender);
                standing = player.RelationKindWith(sender) switch
                {
                    FactionRelationKind.Hostile => DiplomaticStanding.Hostile,
                    FactionRelationKind.Ally => DiplomaticStanding.Ally,
                    _ => DiplomaticStanding.Neutral,
                };
            }

            int silver = QuestOfferTerms.SilverDemanded(quest);
            World.Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            bool? canPay = silver > 0 && treasury != null ? TributeBurden.Plan(treasury, silver).Covered : (bool?)null;
            int? foodNow = null, foodWith = null;
            QuestPart_Refugees? refugees = RefugeeTerms.Of(quest);
            if (refugees != null)
            {
                (int now, int with) = RefugeeTerms.FoodDays(refugees);
                if (now >= 0 && with >= 0)
                {
                    foodNow = now;
                    foodWith = with;
                }
            }
            return new QuestOfferView(
                quest.name,
                QuestOfferText.Description(quest),
                QuestOfferTerms.SenderText(quest),
                sender?.loadID,
                standing,
                goodwill,
                QuestOfferTerms.AsksText(quest),
                silver,
                silver > 0 ? QuestOfferTerms.TreasurySilver() : null,
                QuestOfferText.RewardLine(quest),
                QuestOfferTerms.RiskText(quest),
                QuestOfferTerms.IfRefusedText(quest),
                QuestOfferTerms.TicksLeftToAnswer(quest),
                canPay,
                foodNow,
                foodWith);
        }
    }
}
