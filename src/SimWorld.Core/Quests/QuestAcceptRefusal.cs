using System.Globalization;

using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// Why accepting an offer cannot be carried out right now, or null when it can (backlog 130).
    ///
    /// <para/><b>What was wrong.</b> A ransom is handed over the moment it is accepted. The letter answered "Pay
    /// the ransom" with "done" even when the stores could not cover it, and a day later a second letter said the
    /// ransom had not been raised (chaotic seed 99, day 254): the player was told yes and then no. Paying what the
    /// stores do not hold is not an unwise choice the game should let the player make; it is one that cannot
    /// happen, which is the one kind of answer the letter command refuses (<c>docs/design/player-first.md</c> §5).
    ///
    /// <para/><b>The rule.</b> An offer whose price is handed over on acceptance (a ransom, the price of harm done to
    /// a neighbour) cannot be accepted while the treasury could not hand the whole of it over, read by the very
    /// test the hand-over itself runs (<see cref="TributeBurden.Plan"/>), so the refusal and the payment can never
    /// disagree. A tribute is not refused here: it falls due days later, and an accepted demand the stores cannot
    /// meet by then brings its reprisal, as its offer says.
    /// </summary>
    public static class QuestAcceptRefusal
    {
        /// <summary>The reason <paramref name="quest"/> cannot be accepted now ("Bramblemarsh's stores hold only 140
        /// silver's worth, short of the 220 that must be handed over when you accept"), or null when it can.</summary>
        public static string? For(Quest? quest)
        {
            if (quest == null || quest.State != QuestState.NotYetAccepted) return null;
            string? posse = OutlawPosseRefusal.For(quest);
            if (posse != null) return posse;
            int asked = PaidOnAcceptance(quest);
            if (asked <= 0) return null;
            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (TributeBurden.Plan(treasury, asked).Covered) return null;
            string place = treasury != null && treasury.name.Length > 0 ? treasury.name + "'s stores" : "Your stores";
            return place + " hold only " + Num((int)TributeBurden.PayableValue(treasury)) + " silver's worth, short of the "
                + Num(asked) + " that must be handed over when you accept";
        }

        /// <summary>Silver's worth the quest hands over the moment it is accepted: a ransom's or a border price's;
        /// 0 for any other offer.</summary>
        public static int PaidOnAcceptance(Quest quest)
        {
            foreach (QuestPart part in quest.PartsListForReading)
            {
                if (part is QuestPart_Ransom ransom) return ransom.ransom;
                if (part is QuestPart_BorderCompensation price) return price.price;
            }
            return 0;
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
