using System;
using System.Collections.Generic;

using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Quests
{
    /// <summary>
    /// A raiding band camped within reach of a town asks for payment before it raids (backlog 74).
    ///
    /// <para/><b>What was wrong.</b> A tribute demand reached the player only as one of the storyteller's random
    /// quest offers (<c>GiveQuest</c>, about one in sixteen of its random picks), and tribute was one script of
    /// several there. A town met a demand perhaps once in two game years, from whoever the weighted draw named. Since
    /// PR 148 a town can buy a raiding band off, but only if the band happens to ask: on solo seed 2025 the reaver
    /// band camped next door raided eleven times from day 236 and broke camp without once asking for anything, so
    /// a town willing to pay never had the chance.
    ///
    /// <para/><b>The rule now, from history.</b> A band that lives by raiding and could not take and hold the town
    /// sells its absence: the Danes asked England for gafol before they burned, the Vikings took protection money
    /// from Frisian and Frankish towns, steppe riders came to a frontier town for tribute first and raided when it
    /// was refused. So when the raid director's draw names such a band and it has not asked within a year, it sends
    /// its demand instead of its war party. The demand is the ordinary tribute quest, priced as every demand is
    /// (<see cref="TributeDemanders.DemandFactor"/>, <see cref="TributeBurden"/>, PR 145) and answered the same
    /// way: paid, it buys a year's truce and, paid often enough, the band settles; refused or ignored, the reprisal
    /// raid comes (<see cref="QuestPart_Tribute"/>). Once a year matches the truce a payment buys: Danegeld and
    /// steppe tribute came round again when the last payment ran out.
    ///
    /// <para/><b>Which raiders ask.</b> Three things, all read from the world as it stands:
    /// <list type="bullet">
    /// <item>It raids for a living (<see cref="Faction.IsPermanentEnemy"/>): a reaver band, not a people at war with
    /// you. A state at war raids to hurt you, and its terms come through diplomacy.</item>
    /// <item>It could make the demand now (<see cref="TributeDemanders.CandidatesFor(float, float)"/>): really there,
    /// hostile, within raiding reach, not hopelessly weaker, and the town has something to give.</item>
    /// <item>It is a band, not a power: below <see cref="DiplomacyAI.MinAttackStrengthRatio"/> times the town's
    /// strength, the bar at which a people in this world judges another weak enough to attack outright. A horde
    /// that could take the town is already a stronger power, whose demands come through the storyteller's offers
    /// as before; this rule is for the band that can hurt a town but not hold it.</item>
    /// </list>
    ///
    /// <para/>A raid someone else already aimed (a reprisal, a forced firing) is never turned into a demand: the
    /// reprisal is what a refused demand brings. The yearly spacing is read from the quests the player was offered,
    /// which are kept for the whole game, so this needs no saved state of its own.
    /// </summary>
    public static class BandTribute
    {
        /// <summary>How long after a band's demand (of any kind, offered by the storyteller or by this rule) before it
        /// asks first again: a year, the truce a payment buys (<see cref="QuestPart_Tribute.TruceTicks"/>).</summary>
        public const int DemandIntervalTicks = QuestPart_Tribute.TruceTicks;

        /// <summary>The slate key naming the demander's <see cref="Faction.loadID"/>, read by
        /// <see cref="QuestNode_GetTributeDemander"/>: the demand comes from this band, not from a draw.</summary>
        public const string ForcedDemanderKey = "demanderForced";

        /// <summary>
        /// Whether <paramref name="raider"/>, drawn to raid the player at <paramref name="points"/>, asks for tribute
        /// first: a raiding band (not a power), able to make a demand worth something now, that has not demanded
        /// within <see cref="DemandIntervalTicks"/>.
        /// </summary>
        public static bool AsksFirst(Faction raider, float points)
        {
            if (raider == null) throw new ArgumentNullException(nameof(raider));
            if (!raider.IsPermanentEnemy || points <= 0f) return false;
            int last = LastDemandTick(raider);
            if (last >= 0 && Find.TickManager.TicksGame < last + DemandIntervalTicks) return false;

            float payable = TributeBurden.PayableValue(QuestCivilization.TreasuryOf(QuestCivilization.Current));
            List<TributeDemanders.Candidate> candidates = TributeDemanders.CandidatesFor(points, payable);
            for (int i = 0; i < candidates.Count; i++)
            {
                TributeDemanders.Candidate c = candidates[i];
                if (!ReferenceEquals(c.Faction, raider)) continue;
                return c.Hostile && c.Ratio < DiplomacyAI.MinAttackStrengthRatio;
            }
            return false;
        }

        /// <summary>
        /// Sends <paramref name="raider"/>'s demand at <paramref name="points"/> in place of its raid, when it
        /// <see cref="AsksFirst"/>: generates the tribute quest with this band as the demander and offers it to the
        /// player as any quest offer is made. False, and nothing done, when it does not ask first.
        /// </summary>
        public static bool TryDemand(Faction raider, float points, out Quest? quest)
        {
            quest = null;
            if (!AsksFirst(raider, points)) return false;

            var slate = new Slate();
            slate.Set("points", points);
            slate.Set(ForcedDemanderKey, raider.loadID);
            Quest generated = QuestGen.Generate(TributeQuestDefOf.Quest_Tribute, slate);
            if (!Demands(generated, raider)) return false; // the node found no demand to make after all.

            Find.QuestManager.Add(generated);
            Find.Storyteller.RecordChronicle("Quest offered: " + generated.name);
            Director.IncidentWorker_GiveQuest.Offer(generated);
            quest = generated;
            return true;
        }

        /// <summary>
        /// Whether <paramref name="faction"/> has a demand of the player still waiting on its answer: offered and not
        /// yet turned down or lapsed, or accepted and not yet fallen due. A band that has sent envoys waits for their
        /// answer before it raids; the raid it holds back is the reprisal, if the answer is no. Before, a raid drawn
        /// in the days a demand stood open went ahead, so a town that was about to pay was raided anyway.
        /// </summary>
        public static bool AwaitingAnswer(Faction faction)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            IReadOnlyList<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < quests.Count; i++)
            {
                QuestState state = quests[i].State;
                if (state != QuestState.NotYetAccepted && state != QuestState.Ongoing) continue;
                IReadOnlyList<QuestPart> parts = quests[i].PartsListForReading;
                for (int j = 0; j < parts.Count; j++)
                {
                    if (parts[j] is QuestPart_Tribute t && t.factionLoadId == faction.loadID && !t.Outcome.HasValue) return true;
                }
            }
            return false;
        }

        /// <summary>The tick of <paramref name="faction"/>'s latest tribute demand of the player, or -1 with none.</summary>
        public static int LastDemandTick(Faction faction)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            int last = -1;
            IReadOnlyList<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].appearanceTick > last && Demands(quests[i], faction)) last = quests[i].appearanceTick;
            }
            return last;
        }

        private static bool Demands(Quest quest, Faction faction)
        {
            IReadOnlyList<QuestPart> parts = quest.PartsListForReading;
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i] is QuestPart_Tribute tribute && tribute.factionLoadId == faction.loadID) return true;
            }
            return false;
        }
    }
}
