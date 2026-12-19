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

        /// <summary>The sender as it stands in this world: a demand's own demander
        /// (<see cref="QuestPart_Tribute.DemandingFaction"/>, the faction its reprisal comes from), else the first
        /// faction of the sender's kind (<see cref="FactionManager.FirstFactionOfDef"/>, the lookup a reward's
        /// goodwill uses); null when this world has none of that
        /// kind — a solo start has no rivals — or the quest names no sender.</summary>
        public static Faction? Sender(Quest quest)
        {
            IQuestOfferTermsPart? terms = Terms(quest);
            if (terms != null) return terms.OfferSender;

            // A demand names its own demander, one faction among perhaps several of its kind: the offer is from
            // that one, the same faction the reprisal would come from.
            QuestPart_Tribute? demand = Demand(quest);
            if (demand != null && !string.IsNullOrEmpty(demand.factionLoadId)) return demand.DemandingFaction();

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
            IQuestOfferTermsPart? terms = Terms(quest);
            if (terms != null) return terms.OfferSenderText;
            Faction? sender = Sender(quest);
            if (sender != null && sender.name.Length > 0) return sender.name;
            string? defName = SenderFactionDefName(quest);
            FactionDef? def = defName != null ? DefDatabase<FactionDef>.GetNamedSilentFail(defName) : null;
            if (def == null || string.IsNullOrEmpty(def.label)) return "";
            return Article(def.label) + " " + def.label;
        }

        /// <summary>The part that names the offer's own terms (refugees, a search party, a ransom), or null when the
        /// terms are read off the quest's demand and reward parts (<see cref="IQuestOfferTermsPart"/>).</summary>
        public static IQuestOfferTermsPart? Terms(Quest quest)
        {
            if (quest == null) return null;
            foreach (QuestPart part in quest.PartsListForReading)
            {
                if (part is IQuestOfferTermsPart terms) return terms;
            }
            return null;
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
            IQuestOfferTermsPart? terms = Terms(quest);
            if (terms != null) return terms.OfferSilverAsked;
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
        /// What accepting commits the civilization to, in the player's words: "140 silver's worth in silver or goods
        /// from your stores, handed over 5 days after you accept", or "nothing" when the quest asks nothing of them.
        /// </summary>
        public static string AsksText(Quest quest)
        {
            IQuestOfferTermsPart? terms = Terms(quest);
            if (terms != null) return terms.OfferAsksText;
            QuestPart_Tribute? demand = Demand(quest);
            if (demand == null) return "nothing";
            int silver = SilverDemanded(quest);
            string text = Num(silver) + " silver's worth in silver or goods from your stores";
            int after = TicksAfterAcceptance(quest, demand);
            if (after > 0) text += ", handed over " + GenDate.ToStringTicksToPeriod(after) + " after you accept";
            else if (after == 0) text += ", handed over when you accept";
            return RansomTerms.WithPreview(text, silver);
        }

        /// <summary>
        /// What can go wrong in accepting, in the player's words, for "Risk: ...". For a demand it is read off the
        /// demand itself: "if your stores are short when it falls due, none is paid and the same happens as if
        /// you had refused" — an accepted demand left uncovered brings the same reprisal as one turned down
        /// (<see cref="QuestPart_Tribute"/>). Otherwise the script's own <see cref="QuestScriptDef.riskText"/>,
        /// or "none to your people".
        /// </summary>
        public static string RiskText(Quest quest)
        {
            IQuestOfferTermsPart? terms = Terms(quest);
            if (terms != null) return terms.OfferRiskText;
            QuestPart_Tribute? demand = Demand(quest);
            if (demand != null)
            {
                return Reprisal(quest, demand).Length > 0
                    ? "if your stores are short when it falls due, none is paid and the same happens as if you had refused"
                    : "if your stores are short when it falls due, none is paid";
            }
            string? authored = quest.root?.riskText;
            return string.IsNullOrEmpty(authored) ? "none to your people" : authored!;
        }

        /// <summary>
        /// The reprisal an unmet demand brings, as it stands now: "goodwill with Varn Reach falls by 15, which
        /// leaves them hostile, so they raid you 2 days later with about 14 raiders, against the 22 of your people who
        /// would stand to meet them" (<see cref="ForceText"/>), or the goodwill
        /// loss with the reason no raid follows. "" when the demand brings nothing (no such rival in this world,
        /// or no goodwill at stake). Read off <see cref="QuestPart_Tribute.RefusalWouldBringRaid"/>, the same
        /// test the reprisal itself runs.
        /// </summary>
        public static string Reprisal(Quest quest, QuestPart_Tribute demand)
        {
            Faction? sender = demand.DemandingFaction();
            Faction? player = Find.FactionManager.OfPlayer;
            int drop = (int)System.Math.Round(demand.goodwillOnRefusal, System.MidpointRounding.AwayFromZero);
            if (sender == null || player == null) return "";

            string name = SenderText(quest);
            if (name.Length == 0) name = "them";
            string text = drop < 0 && !sender.IsPermanentEnemy ? "goodwill with " + name + " falls by " + Num(-drop) : "";
            if (demand.RefusalWouldBringRaid())
            {
                string raid = "they raid you " + GenDate.ToStringTicksToPeriod(QuestPart_Tribute.ReprisalRaidDelayTicks)
                              + " later with " + ForceText(demand);
                if (text.Length == 0) return raid;
                return player.HostileTo(sender) ? text + ", and being hostile " + raid : text + ", which leaves them hostile, so " + raid;
            }
            if (text.Length == 0) return "";
            return player.HostileTo(sender) || Faction.KindFromGoodwill(player.GoodwillWith(sender) + drop) == FactionRelationKind.Hostile
                ? text + "; it is too early for them to raid"
                : text + "; they are not hostile, so no raid";
        }

        /// <summary>
        /// The reprisal's war party in heads, for the offer (backlog 14, <see cref="ReprisalForce"/>): "about 14
        /// raiders, against the 22 of your people who would stand to meet them"; without a muster, the raiders alone;
        /// with no war band to count, "a war party sized to the demand", as before.
        /// </summary>
        public static string ForceText(QuestPart_Tribute demand)
        {
            int? raiders = ReprisalForce.Raiders(demand);
            if (raiders == null) return "a war party sized to the demand";
            string text = "about " + Num(raiders.Value) + (raiders.Value == 1 ? " raider" : " raiders");
            int? defenders = ReprisalForce.Defenders();
            if (defenders == null || defenders.Value <= 0) return text;
            return text + ", against the " + Num(defenders.Value) + " of your people who would stand to meet them";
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
        /// What turning the offer down does, now: for a demand, its reprisal (<see cref="Reprisal"/>), which
        /// letting the offer lapse brings just the same (<see cref="Quest.Expire"/>,
        /// <see cref="QuestPart.Notify_OfferDeclined"/>); then, for any offer, that its kind is not offered again
        /// for <see cref="QuestScriptDef.declinedRefireDays"/> (<see cref="QuestManager.Notify_QuestDeclined"/>).
        /// Read off what rejecting actually runs.
        /// </summary>
        public static string IfRefusedText(Quest quest)
        {
            IQuestOfferTermsPart? terms = Terms(quest);
            if (terms != null) return terms.OfferIfRefusedText;
            QuestPart_Tribute? demand = Demand(quest);
            string reprisal = demand != null ? Reprisal(quest, demand) : "";
            string text = reprisal.Length > 0 ? reprisal + "; ignoring the offer counts as refusing" : "nothing happens";
            // A demand whose people was broken since it was sent (its last camp burned the same day, round 4
            // militarist 101 day 151) still reads "or threatens reprisal": say why the threat is empty.
            if (reprisal.Length == 0 && demand != null && demand.DemanderGone())
            {
                string who = SenderText(quest);
                text = "nothing happens: " + (who.Length > 0 ? who : "the people that sent it") + " has been broken since,"
                    + " and has nobody left to send";
            }
            float days = quest.root != null ? quest.root.declinedRefireDays : 0f;
            if (days > 0f)
            {
                text += "; no offer like it comes for " + GenDate.ToStringTicksToPeriod((int)(days * GenDate.TicksPerDay));
            }
            return text;
        }

        /// <summary>What the civilization's treasury (<see cref="QuestCivilization.TreasuryOf"/>, where a demand is
        /// paid from) could hand over now, silver and goods at market value (<see cref="TributeBurden.PayableValue"/>,
        /// backlog 16: a demand is met in either); null with no treasury or no silver def loaded.</summary>
        public static int? TreasurySilver()
        {
            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (treasury == null || EconomyThingDefOf.Silver == null) return null;
            return (int)TributeBurden.PayableValue(treasury);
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
