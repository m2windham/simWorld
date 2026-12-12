using SimWorld.Factions;

namespace SimWorld.Quests
{
    /// <summary>
    /// A quest part that names its own offer terms (choice letters, backlog 85). The offer's From, Asks, Reward,
    /// Risk and If-you-refuse lines are read from such a part when the quest has one, by both the letter
    /// (<see cref="QuestOfferText.For"/>) and the god view (<see cref="QuestOfferTerms"/>, which
    /// <c>God.View.QuestOfferView</c> reads), so the two cannot say different things. A part that moves people or
    /// stores knows what it will cost; the generic readers only know reward parts and demands.
    ///
    /// <para/>Not in RimWorld: its offer window lists generated rewards. The terms here come from the part that
    /// will actually run, which is the rule <see cref="QuestOfferTerms"/> already keeps for demands.
    /// </summary>
    public interface IQuestOfferTermsPart
    {
        /// <summary>The faction the offer comes from, as it stands in this world now; null with none.</summary>
        Faction? OfferSender { get; }

        /// <summary>The sender's name for "From:"; "" when the offer comes from nobody.</summary>
        string OfferSenderText { get; }

        /// <summary>Silver's worth asked of the stores, for the view's "can you pay" reading; 0 when it asks none.</summary>
        int OfferSilverAsked { get; }

        /// <summary>"Asks:" — what accepting costs.</summary>
        string OfferAsksText { get; }

        /// <summary>"Reward:" — what accepting brings, and when.</summary>
        string OfferRewardText { get; }

        /// <summary>"Risk:" — what can go wrong in accepting.</summary>
        string OfferRiskText { get; }

        /// <summary>"If you refuse:" — what refusing (or ignoring) does.</summary>
        string OfferIfRefusedText { get; }
    }
}
