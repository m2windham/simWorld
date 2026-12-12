using System;

using SimWorld.Sim;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Factions
{
    /// <summary>
    /// The other side's answer when the player proposes a treaty or a peace. A treaty is an agreement between two
    /// peoples, and a peace ends a war only when both sides stop: before this, <see cref="God.View.GodCommands"/>
    /// signed an alliance with any civilization that was not a permanent enemy, whatever it thought of us, and a
    /// player could end any war the moment it was declared. A playtest across play styles allied with eleven
    /// civilizations on day ten and pumped goodwill by re-signing the same alliance every ten days.
    ///
    /// <para/>So the counterparty judges, by rules taken from how agreements are actually made:
    /// <list type="bullet">
    /// <item><b>Trust for the treaty.</b> Each treaty names the least goodwill its signatory must already feel
    /// (<see cref="TreatyDef.minGoodwill"/>): indifference for a trade pact, real trust for an alliance.</item>
    /// <item><b>No one ties their own hands before a war they mean to win.</b> A civilization already hostile to us
    /// and strong enough to attack (the very test <see cref="DiplomacyAI"/> uses before it declares war) will not
    /// sign a pact that forbids it.</item>
    /// <item><b>The side with the upper hand does not talk peace early.</b> A war ends by agreement when the other
    /// side is not much stronger than us (<see cref="DiplomacyAI.MinAttackStrengthRatio"/>), or once it has run
    /// <see cref="DiplomacyAI.MinWarDurationForPeaceTicks"/> and worn even the stronger side down — the same
    /// "long war" the world's own peace pass waits for.</item>
    /// </list>
    ///
    /// <para/>None of this refuses the player an unwise act. Declaring war is still never refused; what changes is
    /// that a treaty or a peace needs a second party, and that party now answers for itself. Strength is
    /// population (<see cref="DiplomacyAI.StrengthOf"/>), with that reading's limits.
    ///
    /// <para/>This is the counterparty's judgement, not a rule of the relation, so <see cref="Faction.SignTreaty"/>
    /// and <see cref="Faction.MakePeace"/> do not check it: they are the act itself, once both have agreed.
    /// </summary>
    public static class DiplomaticConsent
    {
        /// <summary>Why <paramref name="target"/> would refuse peace with <paramref name="proposer"/> right now, or
        /// null when it would agree (or when the two are not at war, where there is nothing to refuse).</summary>
        public static string? PeaceRefusal(Faction proposer, Faction target)
        {
            if (proposer == null) throw new ArgumentNullException(nameof(proposer));
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (!proposer.WarWith(target)) return null;

            int now = Find.TickManager.TicksGame;
            int? start = DiplomacyActions.WarStartTick(proposer, target);
            if (start != null && now - start.Value >= DiplomacyAI.MinWarDurationForPeaceTicks) return null; // worn down.

            CoreWorld? world = Find.World;
            if (world == null) return null;
            int theirs = DiplomacyAI.StrengthOf(target, world);
            int ours = DiplomacyAI.StrengthOf(proposer, world);
            if (theirs <= 0 || theirs < ours * DiplomacyAI.MinAttackStrengthRatio) return null;

            string why = target.name + " has the upper hand (" + theirs + " people to our " + ours
                + ") and will not talk peace yet.";
            if (start == null) return why;
            int daysLeft = (int)Math.Ceiling((start.Value + DiplomacyAI.MinWarDurationForPeaceTicks - now) / (double)GenDate.TicksPerDay);
            return why + " A war that has run a year wears even the stronger side down: about "
                + daysLeft + (daysLeft == 1 ? " day" : " days") + " more.";
        }

        /// <summary>Why <paramref name="target"/> would refuse to sign <paramref name="def"/> with
        /// <paramref name="proposer"/> right now, or null when it would sign. Only the counterparty's judgement:
        /// what the relation itself forbids (a permanent enemy, a trade pact at war) is
        /// <c>GodCommands.TreatyRefusal</c>'s, checked first.</summary>
        public static string? TreatyRefusal(Faction proposer, Faction target, TreatyDef def)
        {
            if (proposer == null) throw new ArgumentNullException(nameof(proposer));
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (def == null) throw new ArgumentNullException(nameof(def));

            string? faithless = AllianceObligation.FaithlessRefusal(proposer, target, def);
            if (faithless != null) return faithless;

            bool atWar = proposer.WarWith(target);
            if (def.nonAggression && atWar)
            {
                string? peace = PeaceRefusal(proposer, target);
                if (peace != null) return peace;
            }

            int goodwill = target.GoodwillWith(proposer);
            if (goodwill < def.minGoodwill)
            {
                return target.name + " will not sign " + Article(def.label) + " " + def.label + " yet: they hold us at "
                    + goodwill + " goodwill and want at least " + def.minGoodwill + ". Trade, gifts and kept pacts raise it.";
            }

            if (def.nonAggression && !atWar && WouldAttack(target, proposer))
            {
                return target.name + " is hostile and strong enough to attack us, and will not sign away the chance.";
            }
            return null;
        }

        /// <summary>Whether <paramref name="actor"/> already meets <see cref="DiplomacyAI"/>'s own conditions to
        /// declare war on <paramref name="target"/> — hostile, and enough stronger.</summary>
        private static bool WouldAttack(Faction actor, Faction target)
        {
            if (actor.RelationKindWith(target) != FactionRelationKind.Hostile) return false;
            CoreWorld? world = Find.World;
            if (world == null) return false;
            int theirs = DiplomacyAI.StrengthOf(actor, world);
            int ours = DiplomacyAI.StrengthOf(target, world);
            return ours > 0 && theirs >= ours * DiplomacyAI.MinAttackStrengthRatio;
        }

        private static string Article(string? label) =>
            !string.IsNullOrEmpty(label) && "aeiou".IndexOf(char.ToLowerInvariant(label![0])) >= 0 ? "an" : "a";
    }
}
