using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// Who an offer comes from, what it asks of the civilization and what turning it down does, read from the
    /// quest's own parts (RimWorld's offer window names the asker beside the rewards; SimWorld's own reading of
    /// it). A quest that paused the game used to say what it paid and risked but not who was asking nor, for a
    /// tribute, how much: "A rival civilization demands tribute" and "Reward: nothing." is not a decision.
    ///
    /// <para/>Everything here comes from the parts the quest will actually run — <see cref="QuestPart_Tribute"/>
    /// for a demand, <see cref="QuestPart_Reward"/> for whom a reward's goodwill goes to,
    /// <see cref="QuestPart_Delay"/> for when — so the words cannot promise one thing while the quest does
    /// another. The same reason <see cref="QuestOfferText"/> reads the reward off the reward parts.
    /// </summary>
    public static class QuestOfferTerms
    {
        /// <summary>The faction the offer comes from, by <c>defName</c>: the one making a demand, else the one
        /// a reward's goodwill goes to, else none (an omen asks nothing and is sent by nobody).</summary>
        public static string? SenderFactionDefName(Quest quest)
        {
            foreach (QuestPart part in quest.PartsListForReading)
            {
                if (part is QuestPart_Tribute tribute && !string.IsNullOrEmpty(tribute.factionDefName)) return tribute.factionDefName;
            }
            foreach (RewardRecord r in quest.PromisedRewards)
            {
                if (!string.IsNullOrEmpty(r.factionDefName)) return r.factionDefName;
            }
            return null;
        }

        /// <summary>The sender as it stands in this world (<see cref="FactionManager.FirstFactionOfDef"/>, the same
        /// lookup a tribute's reprisal and a reward's goodwill use), or null when this world has none of that
        /// kind — a solo start has no rivals — or the quest names no sender.</summary>
        public static Faction? Sender(Quest quest)
        {
            string? defName = SenderFactionDefName(quest);
            if (defName == null) return null;
            FactionDef? def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
            if (def == null) return null;
            Faction? faction = Find.FactionManager.FirstFactionOfDef(def);
            Faction? player = Find.FactionManager.OfPlayer;
            return faction != null && !ReferenceEquals(faction, player) ? faction : null;
        }

        /// <summary>"Varn Reach" — the sender's own name; with none of its kind in this world, its kind
        /// ("an outlander civilization"); "" when the quest names no sender.</summary>
        public static string SenderText(Quest quest)
        {
            Faction? sender = Sender(quest);
            if (sender != null && sender.name.Length > 0) return sender.name;
            string? defName = SenderFactionDefName(quest);
            FactionDef? def = defName != null ? DefDatabase<FactionDef>.GetNamedSilentFail(defName) : null;
            if (def == null || string.IsNullOrEmpty(def.label)) return "";
            return Article(def.label) + " " + def.label;
        }

        /// <summary>The first demand the quest makes, or null when it asks nothing.</summary>
        public static QuestPart_Tribute? Demand(Quest quest)
        {
            foreach (QuestPart part in quest.PartsListForReading)
            {
                if (part is QuestPart_Tribute tribute) return tribute;
            }
            return null;
        }

        /// <summary>Silver the demand asks for, rounded as <see cref="QuestPart_Tribute"/> rounds it; 0 with no demand.</summary>
        public static int SilverDemanded(Quest quest)
        {
            QuestPart_Tribute? demand = Demand(quest);
            return demand == null ? 0 : (int)System.Math.Round(demand.silverDemanded, System.MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// Ticks from acceptance until <paramref name="part"/> wakes: the delays standing between the quest's
        /// start and it, summed back along the signal chain. -1 when the chain does not lead back to
        /// acceptance (a part nothing ever wakes).
        /// </summary>
        public static int TicksAfterAcceptance(Quest quest, QuestPart part)
        {
            int total = 0;
            string signal = part.inSignal;
            // A chain longer than the quest has parts is a loop; stop rather than spin.
            for (int guard = 0; guard <= quest.PartsListForReading.Count; guard++)
            {
                if (signal == quest.initiateSignal) return total;
                QuestPart_Delay? feeding = null;
                foreach (QuestPart p in quest.PartsListForReading)
                {
                    if (p is QuestPart_Delay d && d.outSignalCompleted == signal)
                    {
                        feeding = d;
                        break;
                    }
                }
                if (feeding == null) return -1;
                total += feeding.delayTicks;
                signal = feeding.inSignal;
            }
            return -1;
        }

        /// <summary>
        /// What accepting commits the civilization to, in the player's words: "140 silver from your treasury,
        /// handed over 5 days after you accept", or "nothing" when the quest asks nothing of them.
        /// </summary>
        public static string AsksText(Quest quest)
        {
            QuestPart_Tribute? demand = Demand(quest);
            if (demand == null) return "nothing";
            int silver = SilverDemanded(quest);
            string text = Num(silver) + " silver from your treasury";
            int after = TicksAfterAcceptance(quest, demand);
            if (after > 0) text += ", handed over " + GenDate.ToStringTicksToPeriod(after) + " after you accept";
            else if (after == 0) text += ", handed over when you accept";
            return text;
        }

        /// <summary>
        /// What can go wrong in accepting, in the player's words, for "Risk: ...". For a demand it is read off the
        /// demand itself: "if your treasury is short when it falls due, none is paid and goodwill with Varn Reach
        /// falls by 15". Otherwise the script's own <see cref="QuestScriptDef.riskText"/>, or "none to your
        /// people".
        /// </summary>
        public static string RiskText(Quest quest)
        {
            QuestPart_Tribute? demand = Demand(quest);
            if (demand != null)
            {
                int drop = (int)System.Math.Round(demand.goodwillOnRefusal, System.MidpointRounding.AwayFromZero);
                string sender = SenderText(quest);
                return drop < 0
                    ? "if your treasury is short when it falls due, none is paid and goodwill with "
                      + (sender.Length > 0 ? sender : "them") + " falls by " + Num(-drop)
                    : "if your treasury is short when it falls due, none is paid";
            }
            string? authored = quest.root?.riskText;
            return string.IsNullOrEmpty(authored) ? "none to your people" : authored!;
        }

        /// <summary>Ticks from acceptance until the first reward is paid; -1 with no reward, or one nothing wakes.</summary>
        public static int RewardTicksAfterAcceptance(Quest quest)
        {
            foreach (QuestPart part in quest.PartsListForReading)
            {
                if (part is QuestPart_Reward reward && reward.rewards.Count > 0) return TicksAfterAcceptance(quest, part);
            }
            return -1;
        }

        /// <summary>
        /// What turning the offer down does, now: the quest ends and its kind is not offered again for
        /// <see cref="QuestScriptDef.declinedRefireDays"/> (<see cref="Quest.Reject"/>,
        /// <see cref="QuestManager.Notify_QuestDeclined"/>). Read off what rejecting actually runs, which today
        /// costs nothing else — a demand turned down brings no reprisal of its own.
        /// </summary>
        public static string IfRefusedText(Quest quest)
        {
            float days = quest.root != null ? quest.root.declinedRefireDays : 0f;
            string text = "nothing happens";
            if (days > 0f)
            {
                text += "; no offer like it comes for " + GenDate.ToStringTicksToPeriod((int)(days * GenDate.TicksPerDay));
            }
            return text;
        }

        /// <summary>Silver the civilization's treasury (<see cref="QuestCivilization.TreasuryOf"/>, where a
        /// demand is paid from) holds now; null with no treasury or no silver def loaded.</summary>
        public static int? TreasurySilver()
        {
            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (treasury == null || EconomyThingDefOf.Silver == null) return null;
            return treasury.StoreCountOf(EconomyThingDefOf.Silver);
        }

        /// <summary>Ticks left to answer an offer still open, or null when it never lapses or is no longer open.</summary>
        public static int? TicksLeftToAnswer(Quest quest)
        {
            if (quest.State != QuestState.NotYetAccepted || quest.ticksUntilAcceptanceExpiry < 0) return null;
            int left = quest.appearanceTick + quest.ticksUntilAcceptanceExpiry - Find.TickManager.TicksGame;
            return left < 0 ? 0 : left;
        }

        private static string Article(string word) =>
            word.Length > 0 && "aeiouAEIOU".IndexOf(word[0]) >= 0 ? "an" : "a";

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
