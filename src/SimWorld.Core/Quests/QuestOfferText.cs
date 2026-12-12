using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Quests
{
    /// <summary>
    /// The words of a quest offer: who sends it, what it asks, what it pays, what it risks, what refusing does
    /// and how long it stands, the terms read off the quest's parts by <see cref="QuestOfferTerms"/>. RimWorld's
    /// offer window lists the rewards beside the description and says how long it is open; the fourth playtest's
    /// letter said only "A quest is available: Lost caravan.", which is not a decision anyone can make.
    /// The reward is read from what the quest's own reward parts promise, so the letter cannot say one thing
    /// and pay another.
    /// </summary>
    public static class QuestOfferText
    {
        public static string For(Quest quest)
        {
            string asked = Description(quest);
            var lines = new List<string>();
            string sender = QuestOfferTerms.SenderText(quest);
            if (sender.Length > 0) lines.Add("From: " + sender + ".");
            lines.Add(asked);
            // Refugees at the gate name their own terms off the town's stores (lane L6, RefugeeTerms).
            QuestPart_Refugees? refugees = RefugeeTerms.Of(quest);
            lines.Add("Asks: " + (refugees != null ? RefugeeTerms.AsksText(refugees) : QuestOfferTerms.AsksText(quest)) + ".");
            lines.Add("Reward: " + RewardLine(quest) + ".");
            lines.Add("Risk: " + (refugees != null ? RefugeeTerms.RiskText(refugees) : QuestOfferTerms.RiskText(quest)) + ".");
            lines.Add("If you refuse: " + (refugees != null ? RefugeeTerms.IfRefusedText(refugees) : QuestOfferTerms.IfRefusedText(quest)) + ".");
            if (quest.ticksUntilAcceptanceExpiry > 0)
            {
                lines.Add("The offer stands for " + GenDate.ToStringTicksToPeriod(quest.ticksUntilAcceptanceExpiry) + ".");
            }
            return string.Join("\n", lines);
        }

        /// <summary>The offer in a sentence: the quest's own description, else its script's, else its name.</summary>
        public static string Description(Quest quest) =>
            quest.description.Length > 0 ? quest.description : quest.root?.description ?? quest.name;

        /// <summary>The reward and when it comes: "200 silver and 5 goodwill with Varn Reach, 3 days after you
        /// accept", or "nothing".</summary>
        public static string RewardLine(Quest quest)
        {
            // A tribute pays in a truce, not in reward parts; say what it buys (lane L6, TributeOfferTerms).
            string truce = TributeOfferTerms.RewardText(quest);
            if (truce.Length > 0) return truce;
            QuestPart_Refugees? refugees = RefugeeTerms.Of(quest);
            if (refugees != null) return RefugeeTerms.RewardText(refugees);
            string reward = RewardText(quest.PromisedRewards);
            if (reward == "nothing") return reward;
            int after = QuestOfferTerms.RewardTicksAfterAcceptance(quest);
            return after > 0 ? reward + ", " + GenDate.ToStringTicksToPeriod(after) + " after you accept" : reward;
        }

        /// <summary>"200 silver and 5 goodwill with Varn Reach", or "nothing" when the quest pays nothing. A
        /// faction this world holds goes by its own name; one it does not, by its kind ("with the outlander
        /// civilization").</summary>
        public static string RewardText(IEnumerable<RewardRecord> rewards)
        {
            var pieces = new List<string>();
            foreach (RewardRecord r in rewards)
            {
                string amount = r.amount.ToString("0", CultureInfo.InvariantCulture);
                if (r.kind == "goodwill")
                {
                    pieces.Add(amount + " goodwill" + GoodwillWith(r.factionDefName));
                }
                else
                {
                    pieces.Add(amount + " " + r.kind);
                }
            }
            if (pieces.Count == 0) return "nothing";
            if (pieces.Count == 1) return pieces[0];
            return string.Join(", ", pieces.GetRange(0, pieces.Count - 1)) + " and " + pieces[pieces.Count - 1];
        }

        private static string GoodwillWith(string? factionDefName)
        {
            if (factionDefName == null) return "";
            FactionDef? def = DefDatabase<FactionDef>.GetNamedSilentFail(factionDefName);
            if (def == null) return "";
            Faction? faction = Find.FactionManager.FirstFactionOfDef(def);
            if (faction != null && faction.name.Length > 0 && !ReferenceEquals(faction, Find.FactionManager.OfPlayer)) return " with " + faction.name;
            return " with the " + def.label;
        }
    }
}
