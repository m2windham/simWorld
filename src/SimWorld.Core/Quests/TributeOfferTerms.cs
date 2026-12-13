using System.Globalization;

using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Quests
{
    /// <summary>
    /// What paying a tribute buys, in the player's words (lane L6, decisions C1 and feedback E).
    ///
    /// <para/><b>What was wrong.</b> A paid tribute bought a year's truce and, twice paid, settled a raiding band for
    /// good, but the offer said "Reward: nothing" (<see cref="QuestOfferText.RewardLine"/> read only the quest's
    /// reward parts) and the paid letter said "The threat passes." The strongest lever in the game was invisible, so
    /// paying looked like loss and refusing looked free.
    ///
    /// <para/><b>Now, as Danegeld was.</b> The offer names the truce, how many payments settle a band and how many it
    /// has had, and that each payment raises the next demand (<see cref="TributeBurden.EscalationPerPayment"/>). The
    /// paid letter is a receipt: what left whose stores, when the truce ends, and where the band stands on the road to
    /// settling. Every figure is read off the same constants and counters the tribute itself runs on.
    /// </summary>
    public static class TributeOfferTerms
    {
        /// <summary>
        /// The reward line of a tribute offer: "Grey Wolves' raiders stay away for 1 year from the day it is handed
        /// over; this would be payment 2 of the 4 after which a raiding band settles on its land; each payment makes
        /// their next demand about two fifths larger". "" for a quest with no demand, or a demander gone.
        /// </summary>
        public static string RewardText(Quest quest)
        {
            QuestPart_Tribute? demand = QuestOfferTerms.Demand(quest);
            if (demand == null) return "";
            Faction? who = demand.DemandingFaction();
            if (who == null) return "";
            string text = (who.name.Length > 0 ? Possessive(who.name) : "Their") + " raiders stay away for " + GenDate.ToStringTicksToPeriod(QuestPart_Tribute.TruceTicks)
                + " from the day it is handed over";
            string road = SettleProgress(who, who.tributesTaken + 1, conditional: true);
            if (road.Length > 0) text += "; " + road;
            text += "; each payment makes their next demand about " + RisePhrase + " larger";
            return text;
        }

        /// <summary>
        /// The receipt for a paid tribute, the letter's text: what left whose stores, when the truce ends, and how far
        /// the band is on the road to settling (or that this payment settled it).
        /// </summary>
        public static string PaidText(Faction demander, TributeOutcome outcome, int truceUntilTick, bool settledNow)
        {
            string name = demander.name.Length > 0 ? demander.name : "The demander";
            string what = outcome.HandedOverText.Length > 0
                ? (TributeBurden.Overshoots(outcome.Demanded, outcome.HandedOver)
                    ? TributeBurden.ReceiptText(outcome.HandedOverText, outcome.Demanded, outcome.HandedOver)
                    : outcome.HandedOverText + " (" + Num(outcome.HandedOver) + " silver's worth)")
                : Num(outcome.HandedOver) + " silver's worth";
            string from = outcome.Recipient.Length > 0 ? Possessive(outcome.Recipient) + " stores" : "the stores";
            string text = "Tribute paid to " + name + ": " + what + " left " + from + ".";
            if (settledNow)
            {
                return text + " That was payment " + Num(demander.tributesTaken) + ", and it was enough: " + name
                    + " have settled on their land as wary neighbours, no longer at war with you, and open to gifts and treaties.";
            }
            if (truceUntilTick >= 0)
            {
                text += " Their raiders stay away until day " + Num(GameDay.Number(truceUntilTick)) + ".";
            }
            string road = SettleProgress(demander, demander.tributesTaken, conditional: false);
            if (road.Length > 0) text += " " + Capitalised(road) + ".";
            return text + " Their next demand will be about " + RisePhrase + " larger.";
        }

        /// <summary>
        /// Where a raiding band stands on the road to settling after <paramref name="payment"/> payments: "this would
        /// be payment 2 of the 4 after which a raiding band settles on its land", or, said of a payment made, "that
        /// was payment 2 of the 4 ...". "" for a demander that is not a raiding band (a great power is paid off, it
        /// does not settle).
        /// </summary>
        public static string SettleProgress(Faction demander, int payment, bool conditional)
        {
            if (!demander.IsPermanentEnemy) return "";
            int of = Faction.TributesToSettle;
            if (payment >= of)
            {
                return conditional
                    ? "this would be payment " + Num(payment) + ", enough to settle them on their land as neighbours"
                    : "that was payment " + Num(payment) + ", enough to settle them";
            }
            return (conditional ? "this would be payment " : "that was payment ") + Num(payment) + " of the " + Num(of)
                + " after which a raiding band settles on its land";
        }

        /// <summary>How much larger the next demand is, in words, read off <see cref="TributeBurden.EscalationPerPayment"/>.</summary>
        public static string RisePhrase
        {
            get
            {
                int percent = (int)System.Math.Round((TributeBurden.EscalationPerPayment - 1f) * 100f);
                return percent == 40 ? "two fifths" : Num(percent) + " in a hundred";
            }
        }

        private static string Possessive(string name) => name.EndsWith("s", System.StringComparison.Ordinal) ? name + "'" : name + "'s";

        private static string Capitalised(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
