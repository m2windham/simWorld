using SimWorld.Defs;
using SimWorld.Pawns;

namespace SimWorld.Social
{
    /// <summary>The two traits that change how often a person wounds a relationship. Its own class so no shared
    /// DefOf file is edited (CLAUDE.md).</summary>
    [DefOf]
    public static class NegativeInteractionTraitDefOf
    {
        /// <summary>"gentle" in this content: never insults or slights anyone.</summary>
        public static TraitDef Kind = null!;

        /// <summary>"sharp-tongued" in this content: insults and slights 2.3 times as often.</summary>
        public static TraitDef Abrasive = null!;
    }

    /// <summary>
    /// How likely one person is to insult or slight another, against the plain base weight (RimWorld:
    /// <c>RimWorld.NegativeInteractionUtility.NegativeInteractionChanceFactor</c>, ported in main's #105; backlog
    /// item 63). Three terms: the opinion curve this port already had
    /// (<see cref="SocialTuning.NegativeInteractionOpinionFactorCurve"/>), RimWorld's Abrasive factor
    /// (<see cref="AbrasiveSelectionChanceFactor"/>), and RimWorld's rule that a Kind person never does it.
    ///
    /// <para/><b>Why.</b> Every citizen insulted at the same rate whatever their nature, so a gentle grandmother
    /// and a sharp-tongued smith started the same share of the town's quarrels. In any real village the quarrels
    /// cluster round a few sharp tongues, and some people are simply never heard to say a cruel word.
    ///
    /// <para/><b>Not ported:</b> RimWorld's second, compatibility curve (this port has no per-pair compatibility).
    /// The low-mood term in <see cref="InteractionWorker_Insult"/> is this port's own and stays.
    /// </summary>
    public static class NegativeInteractionUtility
    {
        /// <summary>RimWorld's <c>NegativeInteractionUtility.AbrasiveSelectionChanceFactor</c>.</summary>
        public const float AbrasiveSelectionChanceFactor = 2.3f;

        /// <summary>The factor on an insult's or a slight's base weight from <paramref name="initiator"/> to
        /// <paramref name="recipient"/>. 0 for a Kind initiator.</summary>
        public static float NegativeInteractionChanceFactor(Pawn initiator, Pawn recipient)
        {
            TraitSet? traits = initiator.story?.traits;
            if (traits != null && traits.HasTrait(NegativeInteractionTraitDefOf.Kind)) return 0f;
            float factor = SocialTuning.NegativeInteractionOpinionFactor(initiator.relations.OpinionOf(recipient));
            if (traits != null && traits.HasTrait(NegativeInteractionTraitDefOf.Abrasive)) factor *= AbrasiveSelectionChanceFactor;
            return factor;
        }
    }
}
