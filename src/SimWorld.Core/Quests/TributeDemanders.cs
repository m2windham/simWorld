using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Factions;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// Who may demand tribute of the player's civilization, and how much their demand is worth. Read by
    /// <see cref="QuestNode_GetTributeDemander"/> when a tribute quest is generated, and by nothing else.
    ///
    /// <para/><b>What was wrong.</b> <c>Quest_Tribute</c> named one kind of faction
    /// (<c>OutlanderCivilization</c>) and, since PR 116, was offered only once a faction of that kind existed. An
    /// outlander civilization is industrial, so on the shipped solo start none can emerge until the player's
    /// own world reaches the industrial era: a solo game went years without a single demand, while hostile
    /// tribes and reaver bands sat next door. A populated world had the opposite flaw in the same rule: the
    /// demand always came from the first outlander civilization on the list, whether it was hostile or friendly,
    /// a giant or a hamlet, and always for the same figure.
    ///
    /// <para/><b>The rule now, from history.</b> Tribute was demanded by whoever was strong enough and close
    /// enough to enforce it: Assyria from its neighbours, the steppe confederations from China, the Danes from
    /// England. Two kinds of demander, then:
    /// <list type="bullet">
    /// <item><b>A power clearly stronger than you</b>, whatever its present mood: at least
    /// <see cref="DiplomacyAI.MinAttackStrengthRatio"/> times your strength, the same bar at which a civilization
    /// in this world judges another weak enough to attack. Tributary relations were mostly peaceful; the threat
    /// behind them was simply the gap.</item>
    /// <item><b>An enemy</b> (hostile to you) that is not hopelessly weaker: at least
    /// <see cref="MinHostileStrengthRatio"/> of your strength. A raiding people extorts payment to stay away
    /// (Danegeld) without being the stronger state, because it only has to be strong enough to hurt; a band a
    /// tenth your size has no such threat to sell.</item>
    /// </list>
    /// Either way the demander must really exist (PR 116's rule, kept): a faction in the roster, not defeated,
    /// holding at least one settlement with people in it. Not an ally, and not bound by a non-aggression pact: a
    /// power that has sworn not to attack you has no threat to make.
    ///
    /// <para/><b>Reach.</b> An unmet demand is answered by a raid, so a power can demand tribute only of a
    /// civilization it could raid: <see cref="Director.RaidReach.ReachesAny"/>, the same test the raid director
    /// puts to its raiders (water by the demander's tech, and how far its war parties march). The Danes took
    /// Danegeld from the coasts their ships could reach, not from Bohemia. The gate and the mechanism behind it
    /// now agree by construction (backlog 15). Distance still counts in who is likeliest to make the demand
    /// (below).
    /// <see cref="FactionRaidRules.CanRaidYet"/> is deliberately not a gate: it is the game-start grace before a
    /// faction's first raid, not distance, and the offer already says when "it is too early for them to raid".
    ///
    /// <para/><b>How much.</b> The storyteller's threat points (which already grow with the civilization's
    /// wealth) times <see cref="DemandFactor"/>, which reads the strength gap on the same log scale
    /// <see cref="Director.StandingReader"/> uses: parity asks the points as they are, each doubling of the gap
    /// asks a quarter more, each halving a quarter less, held between half and one and a half times. The reprisal
    /// raid is sized to the demand, so the same factor sizes the punishment: an empire's punitive expedition is
    /// larger than a raiding band's, but a demand never runs away from what the storyteller judged this
    /// civilization can face. That is the "appropriate" Doug asked of the reprisal. The demand itself is then held
    /// to what the town can bear and paid in silver or goods (<see cref="TributeBurden"/>, backlog 16); the
    /// reprisal keeps the unheld figure.
    ///
    /// <para/><b>Which of them.</b> A seeded draw (<see cref="Rand.Current"/>, as the quest's own delays draw),
    /// weighted by leverage and nearness: the stronger the demander is against you the likelier, an enemy twice
    /// as likely as a power on neutral terms, and a neighbour likelier than one across the world (weight divided
    /// by the distance between the nearest settlements, in tiles).
    ///
    /// <para/>All three figures (<see cref="MinHostileStrengthRatio"/>, the factor's slope and its bounds) are this
    /// port's own: RimWorld has no tribute quest to source them from (see <see cref="QuestPart_Tribute"/>'s
    /// translation note). The tests pin the orderings they produce, not the literals.
    /// </summary>
    public static class TributeDemanders
    {
        /// <summary>The weakest an enemy may be, against the player's strength, and still demand tribute: a
        /// quarter. Below that the threat behind the demand is not credible. This port's own number.</summary>
        public const float MinHostileStrengthRatio = 0.25f;

        /// <summary>How much more (or less) is asked for each doubling (or halving) of the strength gap.</summary>
        public const float DemandFactorPerDoubling = 0.25f;

        /// <summary>The least a demand is scaled to, against the threat points: half.</summary>
        public const float MinDemandFactor = 0.5f;

        /// <summary>The most a demand is scaled to, against the threat points: one and a half times.</summary>
        public const float MaxDemandFactor = 1.5f;

        /// <summary>How much likelier an enemy is to be the one demanding than a power on neutral terms.</summary>
        public const float HostileWeight = 2f;

        /// <summary>One possible demander as the world stands now. Values and the one faction handle the quest
        /// itself has to hold.</summary>
        public readonly struct Candidate
        {
            internal Candidate(Faction faction, int strength, int playerStrength, bool hostile, float distance)
            {
                Faction = faction;
                Strength = strength;
                PlayerStrength = playerStrength;
                Hostile = hostile;
                Distance = distance;
            }

            public Faction Faction { get; }

            /// <summary>The demander's strength, by <see cref="DiplomacyAI.StrengthOf"/>.</summary>
            public int Strength { get; }

            /// <summary>The player civilization's strength, by the same reading.</summary>
            public int PlayerStrength { get; }

            /// <summary>Whether the demander is hostile to the player now.</summary>
            public bool Hostile { get; }

            /// <summary>Tiles between the nearest of its settlements and the nearest of the player's; -1 when
            /// the world has no grid to measure on.</summary>
            public float Distance { get; }

            /// <summary>Their strength over ours.</summary>
            public float Ratio => PlayerStrength > 0 ? Strength / (float)PlayerStrength : 0f;

            /// <summary>What the threat points are multiplied by for this demander's demand.</summary>
            public float Factor => DemandFactor(Ratio);

            /// <summary>How likely this one is to be the demander, against the others.</summary>
            public float Weight => Math.Max(Ratio, MinHostileStrengthRatio) * (Hostile ? HostileWeight : 1f)
                                   / Math.Max(1f, Distance);
        }

        /// <summary>
        /// The multiplier on the threat points for a demander <paramref name="ratio"/> times the player's
        /// strength: <c>1 + 0.25 · log2(ratio)</c>, held to [0.5, 1.5]. Parity asks the points as they are; four
        /// times the player's strength or more asks half again; a quarter or less asks half.
        /// </summary>
        public static float DemandFactor(float ratio)
        {
            if (ratio <= 0f) return MinDemandFactor;
            float factor = 1f + DemandFactorPerDoubling * (float)Math.Log(ratio, 2.0);
            return Math.Max(MinDemandFactor, Math.Min(MaxDemandFactor, factor));
        }

        /// <summary>Every faction that could demand tribute of the player's civilization now, in roster order.
        /// Empty with no world, no player faction, or a player civilization with nobody in it.</summary>
        public static List<Candidate> Candidates()
        {
            var result = new List<Candidate>();
            CoreWorld? world = Find.World;
            FactionManager factions = Find.FactionManager;
            Faction? player = factions.OfPlayer;
            if (world == null || player == null) return result;

            int playerStrength = DiplomacyAI.StrengthOf(player, world);
            if (playerStrength <= 0) return result;
            List<CoreSettlement> ours = world.Settlements.Where(s => ReferenceEquals(s.faction, player)).ToList();

            foreach (Faction faction in factions.AllFactionsListForReading)
            {
                if (ReferenceEquals(faction, player) || faction.def.isPlayer) continue;
                if (faction.defeated || faction.def.hidden || !faction.def.humanlikeFaction) continue;
                if (player.RelationKindWith(faction) == FactionRelationKind.Ally) continue;
                if (player.HasNonAggressionPactWith(faction) || faction.HasNonAggressionPactWith(player)) continue;
                if (faction.InTruceWith(player)) continue; // paid already: the next demand comes when the truce runs out.

                int strength = DiplomacyAI.StrengthOf(faction, world);
                if (strength <= 0) continue; // no settlement with people: nobody there to make the demand.

                if (!Director.RaidReach.ReachesAny(faction, ours)) continue; // no raid could back the threat.

                bool hostile = player.HostileTo(faction) || faction.HostileTo(player);
                float ratio = strength / (float)playerStrength;
                bool stronger = ratio >= DiplomacyAI.MinAttackStrengthRatio;
                bool credibleEnemy = hostile && ratio >= MinHostileStrengthRatio;
                if (!stronger && !credibleEnemy) continue;

                result.Add(new Candidate(faction, strength, playerStrength, hostile, NearestDistance(world, ours, faction)));
            }
            return result;
        }

        /// <summary>The candidates whose demand at <paramref name="points"/> threat points comes to at least one
        /// coin. A demand for nothing is not a demand: nobody sends envoys to ask for no silver.</summary>
        public static List<Candidate> CandidatesFor(float points) =>
            Candidates().Where(c => Rounded(points * c.Factor) >= 1).ToList();

        /// <summary>The candidates whose demand, held to what a treasury that could hand over
        /// <paramref name="payable"/> can bear (<see cref="TributeBurden.Demand"/>), comes to at least one coin.
        /// Nobody sends envoys to a town with nothing to give (backlog 16).</summary>
        public static List<Candidate> CandidatesFor(float points, float payable) =>
            Candidates().Where(c => Rounded(TributeBurden.Demand(points, c.Factor, payable)) >= 1).ToList();

        /// <summary>One demander for a demand at <paramref name="points"/>, drawn from <see cref="CandidatesFor"/>
        /// by <see cref="Candidate.Weight"/> on <paramref name="rand"/>; false when there is none.</summary>
        public static bool TryPick(float points, RandomStream rand, out Candidate picked) =>
            TryPick(CandidatesFor(points), rand, out picked);

        /// <summary>As <see cref="TryPick(float, RandomStream, out Candidate)"/>, among the candidates whose demand
        /// a treasury that could hand over <paramref name="payable"/> can bear.</summary>
        public static bool TryPick(float points, float payable, RandomStream rand, out Candidate picked) =>
            TryPick(CandidatesFor(points, payable), rand, out picked);

        private static bool TryPick(List<Candidate> candidates, RandomStream rand, out Candidate picked)
        {
            if (candidates.Count == 0)
            {
                picked = default;
                return false;
            }
            return GenCollection.TryRandomElementByWeight(candidates, c => c.Weight, rand, out picked);
        }

        /// <summary>
        /// Why this demander can make the demand, in the player's words, for the letter: "They are hostile to you"
        /// or "They are about three times your strength", or both.
        /// </summary>
        public static string ReasonText(Candidate c)
        {
            string strength = StrengthText(c.Ratio);
            if (c.Hostile) return "They are hostile to you" + (strength.Length > 0 ? " and " + strength : "") + ".";
            return "They are " + (strength.Length > 0 ? strength : "stronger than you") + ".";
        }

        private static string StrengthText(float ratio)
        {
            if (ratio >= 1.75f)
            {
                int times = (int)Math.Round(ratio, MidpointRounding.AwayFromZero);
                string word = times switch
                {
                    2 => "twice",
                    3 => "three times",
                    4 => "four times",
                    5 => "five times",
                    _ => times.ToString(CultureInfo.InvariantCulture) + " times",
                };
                return "about " + word + " your strength";
            }
            if (ratio >= 1.25f) return "half again your strength";
            if (ratio > 0.8f) return "about as strong as you";
            if (ratio >= 0.4f) return "about half your strength";
            return "much weaker than you, but strong enough to hurt";
        }

        private static float NearestDistance(CoreWorld world, List<CoreSettlement> ours, Faction faction)
        {
            if (world.grid == null || ours.Count == 0) return -1f;
            float best = float.MaxValue;
            foreach (CoreSettlement theirs in world.Settlements)
            {
                if (!ReferenceEquals(theirs.faction, faction)) continue;
                foreach (CoreSettlement mine in ours)
                {
                    float d = world.grid.ApproxDistanceInTiles(theirs.tile, mine.tile);
                    if (d < best) best = d;
                }
            }
            return best == float.MaxValue ? -1f : best;
        }

        internal static int Rounded(float value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }
}
