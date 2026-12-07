using System;
using System.Collections.Generic;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// <b>How big the war party behind a demand is</b>, said in heads, so a tribute offer carries its threat level
    /// (backlog 14).
    ///
    /// <para/><b>What was missing.</b> A demand's reprisal read "they raid you 2 days later with a force sized to the
    /// demand". That is true and decides nothing: the player choosing between handing over the town's silver and
    /// fighting could not tell a dozen raiders from fifty, nor set either against the people they have to meet them.
    ///
    /// <para/><b>What a real town knew.</b> A demand came with its threat in plain terms: the herald named the host
    /// behind him, and the town weighed it against its own walls and fighting men. The Danes before Maldon in 991
    /// stood their ships in plain sight while their messenger asked for gold; the town council of a medieval city
    /// counted the companies outside the walls before it answered a summons. So the offer names the war party the
    /// reprisal would be, in raiders, beside the people the town can muster.
    ///
    /// <para/><b>Read from what the raid would do.</b> The points are the reprisal's own
    /// (<see cref="ReprisalSize.Points"/>, what <see cref="QuestPart_Tribute"/> queues on a refusal). The heads are
    /// what the demander's war band spends those points on: its fighters of the era it has reached
    /// (<see cref="FactionAdvancement.CurrentRoster"/>), bought one at a time from what is still affordable as
    /// <see cref="PawnGroupMakerUtility.ChoosePawnGenOptionsByPoints"/> buys them, each pick counted at the weighted
    /// mean price of what it could have been rather than drawn, and held to what the people can field
    /// (<see cref="WarBand.MaxFielded"/>). The real raid draws its own squad when it fires and may differ by a few
    /// heads, so the offer says "about". The town's side is <see cref="SettlementRaidResolver.MusterOf"/>, the same
    /// count the town meets an unwatched raid with.
    ///
    /// <para/>Nothing here draws from <c>Rand</c>: an offer is read by the view on any frame, and a read must
    /// never move the seeded stream.
    /// </summary>
    public static class ReprisalForce
    {
        /// <summary>
        /// About how many raiders the reprisal for <paramref name="demand"/> would bring, against this civilization as
        /// it stands now; null when no raid would follow, or the demander fields no war band.
        /// </summary>
        public static int? Raiders(QuestPart_Tribute demand)
        {
            if (demand == null) throw new ArgumentNullException(nameof(demand));
            Faction? demander = demand.DemandingFaction();
            CivilizationTarget? civilization = QuestCivilization.Current;
            if (demander == null || civilization == null) return null;
            int points = ReprisalSize.Points(demand.ReprisalPoints, civilization);
            if (points <= 0) return null;
            int raiders = RaidersFor(demander, points);
            return raiders > 0 ? raiders : (int?)null;
        }

        /// <summary>How many of the civilization's people would stand against the raid: the seat's muster. Null when
        /// there is no civilization.</summary>
        public static int? Defenders()
        {
            Settlement? seat = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            return seat == null ? (int?)null : SettlementRaidResolver.MusterOf(seat);
        }

        /// <summary>
        /// The expected size of the war band <paramref name="faction"/> buys with <paramref name="points"/>; 0 when its
        /// kind has no combat roster. See the class doc for how it is counted.
        /// </summary>
        public static int RaidersFor(Faction faction, float points)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            if (points <= 0f) return 0;
            List<PawnGenOption> roster = Roster(faction);
            if (roster.Count == 0) return 0;

            float left = points;
            int bought = 0;
            for (int i = 0; i < PawnGroupMakerUtility.MaxIterations; i++)
            {
                float weight = 0f, cost = 0f;
                for (int j = 0; j < roster.Count; j++)
                {
                    PawnGenOption o = roster[j];
                    if (o.Cost > left || o.selectionWeight <= 0f) continue;
                    weight += o.selectionWeight;
                    cost += o.selectionWeight * o.Cost;
                }
                if (weight <= 0f) break;
                float mean = cost / weight;
                if (mean <= 0f) break;
                bought++;
                left -= mean;
            }
            // A budget below the cheapest fighter still buys one, as the real spend does.
            if (bought == 0) bought = 1;
            return Math.Min(bought, WarBand.MaxFielded(faction));
        }

        /// <summary>The fighters every Combat group maker of the faction's kind offers, narrowed to the era it fields
        /// now. Several makers are pooled, weighted by their commonality, where the raid would pick one by a roll.</summary>
        private static List<PawnGenOption> Roster(Faction faction)
        {
            var pooled = new List<PawnGenOption>();
            List<PawnGroupMaker>? makers = faction.def.pawnGroupMakers;
            PawnGroupKindDef? combat = PawnGroupKindDefOf.Combat;
            if (makers == null || combat == null) return pooled;
            for (int m = 0; m < makers.Count; m++)
            {
                PawnGroupMaker maker = makers[m];
                if (!ReferenceEquals(maker.kindDef, combat) || maker.options == null) continue;
                var fighters = new List<PawnGenOption>();
                for (int i = 0; i < maker.options.Count; i++)
                {
                    if (maker.options[i].kind != null && maker.options[i].kind.isFighter) fighters.Add(maker.options[i]);
                }
                foreach (PawnGenOption o in FactionAdvancement.CurrentRoster(fighters, faction))
                {
                    pooled.Add(new PawnGenOption { kind = o.kind, selectionWeight = o.selectionWeight * maker.commonality });
                }
            }
            return pooled;
        }
    }
}
