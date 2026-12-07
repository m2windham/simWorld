namespace SimWorld.Social
{
    /// <summary>
    /// Social layer tuning. As with <see cref="Pawns.DemographyTuning"/>, every value here is documented at
    /// its declaration: some are RimWorld's own shape (the interaction-selection-by-weight mechanic, the
    /// compatibility-factor mechanic) with SimWorld's own magnitudes, since this pass could not check numbers
    /// against RimWorld's decompiled source from this environment. Where that is true it says so; assertions
    /// in <c>tests/SimWorld.Core.Tests/Social</c> pin the resulting *behaviour* (an ordering, a band, a sign)
    /// rather than the literal constant, per the repository's own rule for untraceable numbers.
    /// </summary>
    public static class SocialTuning
    {
        /// <summary>Opinion is clamped to this band either side of zero, matching RimWorld's own [-100, 100].</summary>
        public const float MinOpinion = -100f;
        public const float MaxOpinion = 100f;

        /// <summary>
        /// Half-width of the compatibility factor's range (see
        /// <see cref="SocialUtility.CompatibilityFactor"/>): every ordered pair of pawns lands somewhere in
        /// [-CompatibilityRange, +CompatibilityRange], stable for that pair forever. Not RimWorld's real
        /// magnitude (not sourced) — sized so it can tip a near-neutral relationship without swamping a
        /// family bond or a strong memory stack.
        /// </summary>
        public const float CompatibilityRange = 15f;

        /// <summary>
        /// How often <see cref="SocialInteractionManager.SocialInteractionTick"/> sweeps the population for
        /// interactions — a rare-tick manager sweep in the same shape as
        /// <see cref="Pawns.FamilyManager.DemographyTick"/> and <c>Storyteller.StorytellerTick</c>, gated once
        /// per interval rather than run per-pawn-per-tick (see <c>docs/perf/baseline.md</c> §2: health alone is
        /// 75% of attributed per-tick cost, and every other tracker already gates behind a hash interval).
        /// 2,500 ticks is RimWorld's own social-interaction check cadence (<c>Pawn_InteractionsTracker</c>'s
        /// <c>InteractionIntervalTicks</c>).
        /// </summary>
        public const int InteractionIntervalTicks = 2500;

        /// <summary>
        /// Chance an eligible pawn attempts an interaction on any given interval it is checked. Not sourced —
        /// tuned so a small population (a handful of pawns) sees interactions every few intervals rather than
        /// every single one, without making the mechanic rare enough to never show up in a short test run.
        /// </summary>
        public const float InteractionChancePerPawnPerInterval = 0.6f;

        /// <summary>Base selection weight for chitchat: always available, the mundane default (RimWorld: the same role its own Chitchat interaction plays — highest commonality, no gate).</summary>
        public const float ChitchatBaseWeight = 10f;

        /// <summary>Opinion at/above which a deep talk becomes selectable at all — a stranger or a disliked pawn does not get one.</summary>
        public const float DeepTalkMinOpinion = 10f;

        /// <summary>
        /// Base selection weight for a deep talk, against <see cref="ChitchatBaseWeight"/>'s 10: two in every five
        /// conversations between people who already like each other. RimWorld's DeepTalk weighs 0.075 against
        /// Chitchat's 1 (recalled, not read), so this runs about five times its rate (backlog 23), and that is kept
        /// on purpose. RimWorld's colonists are strangers thrown together; here they are a village of kin and
        /// neighbours, and the gate (<see cref="DeepTalkMinOpinion"/>) already keeps it to people who get on.
        /// Recordings of ordinary days find a real share of what people say to each other is substantive rather
        /// than small talk (Mehl and colleagues, 2010), so a heart-to-heart among friends is common, not rare.
        /// What made the rate matter was the mood the talk used to carry; a conversation now moves only opinion
        /// (<c>Thoughts_Social.xml</c>), so the rate sets how fast people warm to each other and nothing else.
        /// </summary>
        public const float DeepTalkBaseWeight = 4f;

        /// <summary>
        /// Base selection weight for an insult. RimWorld's ratio, not its literal: its Insult weighs 0.007
        /// against Chitchat's 1 (recalled, not read), and this port's chitchat weighs
        /// <see cref="ChitchatBaseWeight"/>, so the insult is 0.07 here. It used to be 1, a tenth of chitchat
        /// with no source behind it, and with the old flat ×6 for any negative opinion it left 59-76% of every
        /// town carrying <c>Insulted</c> at every sample of three 600-day games (2026-12-01 arcs, seeds 99, 102,
        /// 2025): the largest negative thought in the game. People in a real village mostly go a day without
        /// being insulted; a few standing grudges are normal, a whole town stung every day is not.
        /// </summary>
        public const float InsultBaseWeight = 0.07f;

        /// <summary>
        /// How much the initiator's opinion of the recipient scales an insult's or a slight's weight (RimWorld:
        /// <c>NegativeInteractionUtility.OpinionFactorCurve</c>, recalled, not read). Continuous, so a stranger
        /// who mildly grates is barely likelier to be insulted than anyone else (×1.2 at −5), a real enemy is
        /// (×4 at −50), and a good friend almost never is (×0.1 at +50).
        /// <para/>
        /// It replaces a flat ×6 for <i>any</i> opinion below zero (×2.5 for a slight). That step was the larger
        /// half of the problem: the compatibility factor alone puts about 45% of all pairs below zero, so nearly
        /// half the town faced six times the insult weight from people they had never exchanged a word with,
        /// and every insult's own −8 opinion pushed one more pair over the step. Friends got the base weight,
        /// the same as strangers.
        /// </summary>
        public static readonly SimpleCurve NegativeInteractionOpinionFactorCurve = new SimpleCurve(new[]
        {
            new CurvePoint(-100f, 6f),
            new CurvePoint(-50f, 4f),
            new CurvePoint(-25f, 2f),
            new CurvePoint(0f, 1f),
            new CurvePoint(50f, 0.1f),
            new CurvePoint(100f, 0f),
        });

        /// <summary>Reads <see cref="NegativeInteractionOpinionFactorCurve"/> for an initiator's opinion of the recipient.</summary>
        public static float NegativeInteractionOpinionFactor(float opinion) => NegativeInteractionOpinionFactorCurve.Evaluate(opinion);

        /// <summary>Mood (0-1) below which a pawn is frustrated enough to raise insult's weight further. This
        /// port's own addition (RimWorld's insult weight has no mood term): miserable people are snappier.</summary>
        public const float InsultLowMoodThreshold = 0.4f;

        public const float InsultLowMoodWeightFactor = 3f;

        /// <summary>Base selection weight for a slight (a snub): RimWorld's 0.02 against Chitchat's 1 (recalled),
        /// at this port's chitchat scale. It used to be 2, ten times that ratio, and left about a fifth to two
        /// thirds of a town given the cold shoulder at any moment.</summary>
        public const float SlightBaseWeight = 0.2f;

        // The insult's social-fight base chance used to live here as InsultSocialFightBaseChance. It is now
        // InteractionDef.socialFightBaseChance in content, where RimWorld keeps it, so Slight carries its own
        // 0.5% beside Insult's 4% (both from the RimWorld wiki's Social fight page, a secondary source).

        /// <summary>
        /// Power of a bare fist — RimWorld's own natural "fists" tool exists on the Human race ThingDef, not
        /// coded in; this port has no natural-weapons content yet (Combat module scope), so
        /// <see cref="AI.AttackVerbUtility.NaturalWeaponFor"/> builds one directly instead and reads this.
        /// Not sourced from RimWorld's real fists power; picked below the weakest content weapon
        /// (<c>MeleeWeapon_Club</c>'s head, power 12) so a social fight reads as a scuffle rather than a
        /// weapon fight — pinned by a test on relative wound severity, not the literal number.
        ///
        /// <para/><b>There used to be a second, faster fist.</b>
        /// <see cref="MindState.MentalState_SocialFighting"/> built its own <see cref="Combat.Tool"/> with a
        /// one-second cooldown, half of <see cref="Combat.Tool"/>'s own two-second default and so half of the
        /// cooldown every other unarmed pawn in the game swung at — the same punch at two different speeds
        /// depending on who threw it. The fight now goes through
        /// <see cref="AI.AttackVerbUtility.NaturalWeaponFor"/> like everything else, so there is one fist and
        /// the second constant is gone.
        /// </summary>
        public const float SocialFightFistPower = 6f;

        // ---- Romance (social.romance) ----
        // None of these are RimWorld's: RimWorld's romance model reads an orientation and a cheating risk
        // this port has no data for, so every number below is this port's own and is pinned by a trend test
        // (a better-liked suitor is likelier to be accepted, a marriage is harder to leave than an affair)
        // rather than by the literal.

        /// <summary>Youngest a citizen can court or be courted. Adulthood as this port already models it —
        /// the same line demography draws for marriage.</summary>
        public const float RomanceMinAgeYears = 16f;

        /// <summary>
        /// Opinion below which a romance attempt is never made and never accepted. Set against what this
        /// port's opinion system actually produces rather than picked in the abstract: a Friend relation is
        /// +12 and a deep talk +6, so the bar sits just above "we are friends" and below "we are friends who
        /// have talked properly" — which is where courtship should start.
        /// </summary>
        public const float RomanceMinOpinion = 15f;

        /// <summary>Selection weight of a romance attempt for a pair who clear every gate. Small: the sweep
        /// runs over the whole population and courtship should be rare per pair per interval.</summary>
        public const float RomanceBaseWeight = 0.4f;

        /// <summary>Floor of the acceptance chance for a pair who just clear the opinion bar.</summary>
        public const float RomanceBaseAcceptChance = 0.15f;

        /// <summary>How much of the acceptance chance opinion accounts for.</summary>
        public const float RomanceOpinionAcceptWeight = 0.5f;

        /// <summary>How much of it the pair's stable compatibility factor accounts for.</summary>
        public const float RomanceCompatibilityAcceptWeight = 0.25f;

        /// <summary>
        /// Memory balance at or above which a couple never breaks up. Measured on their social memories alone —
        /// what they have actually done to each other — rather than on total opinion, which also carries the
        /// <c>Lover</c> relation's own +20 and the pair's stable compatibility factor. Both of those would
        /// make the gate say something else: the first that a couple is happy because they are a couple, the
        /// second that two people who happen to click can never fall out. Zero, so a couple parts once the
        /// ledger between them has gone negative, and never while it is empty: two people with nothing
        /// between them have not fallen out.
        /// </summary>
        public const float BreakupMaxMemoryOpinion = 0f;

        /// <summary>Selection weight of a breakup for an unhappy couple.</summary>
        public const float BreakupBaseWeight = 0.6f;

        /// <summary>A marriage is harder to leave than an affair: the same unhappiness ends one sooner.</summary>
        public const float DivorceWeightFactor = 0.35f;
    }
}
