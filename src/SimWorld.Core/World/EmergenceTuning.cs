using SimWorld.Sim;

namespace SimWorld.World
{
    /// <summary>
    /// Tuning for <see cref="EmergenceManager"/> (spec §5b.4/§5b.5, tracker items <c>settlements.emergence</c>
    /// and <c>worldgen.civscale</c>). RimWorld has nothing to source any of this from — a RimWorld game never
    /// starts alone and never watches a new faction come into being — so every number here is SimWorld's own
    /// judgement call. Per the project's own rule for unsourced numbers: the *behaviour* these numbers produce
    /// (a band of civilizations over a simulated span, never zero forever, never a crowded planet either) is
    /// what <c>EmergenceTests</c> pins; the literals below are free to retune without breaking that contract.
    /// </summary>
    public static class EmergenceTuning
    {
        /// <summary>
        /// How often <see cref="EmergenceManager.Tick"/> re-evaluates emergence and expansion: once a quadrum
        /// (fifteen days). It was once a year, which was fine while a newcomer was a once-in-decades event, but
        /// a lone town's first neighbours now come within a year or two (<see cref="LoneWorldMTBYears"/>), and a
        /// yearly roll would make their arrival land on a year boundary every time. The mean-time-between maths
        /// (<see cref="RandomStream.MTBEventOccurs"/>) takes the interval into account, so the yearly rate of
        /// every event here is the same as before; only its granularity is finer.
        /// </summary>
        public const int CheckIntervalTicks = GenDate.TicksPerQuadrum;

        /// <summary>
        /// Mean years between a brand new rival civilization emerging once the world is already well peopled,
        /// at <c>OverallPopulation.Normal</c> (<see cref="Gen.WorldGenStep_Factions.PopulationMultiplier"/>
        /// scales it for other settings — the "population scaling" half of <c>worldgen.civscale</c>). The
        /// ceiling of <see cref="NewCivilizationMTBYearsFor"/>: a world with room left fills much faster. It was
        /// once the only rate, chosen so a solo start stayed alone "for its first few decades", which in a game
        /// whose ten-year run spans six ages meant a solo town met nobody at all (backlog 13); pinned by
        /// <c>EmergenceTests</c>' simulated-span band, never by this literal.
        /// </summary>
        public const float NewCivilizationMTBYears = 60f;

        /// <summary>
        /// Mean years (RimWorld's half-life reading, see <see cref="RandomStream.MTBEventOccurs"/>) before a
        /// newcomer settles in a world where the player's civilization is still the only one, at
        /// <c>OverallPopulation.Normal</c>. Backlog 13: with only <see cref="NewCivilizationMTBYears"/>, a solo
        /// game of 600 days (ten game years) met nobody at all, so trade, tribute and diplomacy never started.
        /// <para/>
        /// <b>Real life is the blueprint.</b> No farming village stayed alone for lifetimes: empty good land drew
        /// settlers and nomad bands within a generation (the Neolithic spread across Europe moved about a
        /// kilometre a year, and every new village had neighbours within a few days' walk). This game compresses
        /// an age into a hundred-odd days, so "within a generation" is "within the town's first age or two":
        /// half of solo towns meet their first neighbour inside a game year (sixty days), nearly all inside
        /// three. Not sourced as a literal; pinned by <c>EmergenceTests</c> as a band.
        /// </summary>
        public const float LoneWorldMTBYears = 1f;

        /// <summary>
        /// The mean years before the next civilization emerges when <paramref name="otherCivilizations"/> rivals
        /// already exist besides the player's own: <see cref="LoneWorldMTBYears"/> times
        /// <c>(1 + rivals)²</c>, capped at <see cref="NewCivilizationMTBYears"/>. Empty land fills fast and full
        /// land slowly: the first newcomer comes in a year, the second in about four more, the third in nine, and
        /// a world already holding seven or more rivals (every populated start) is back at the old once-in-sixty
        /// years. Population scaling (<see cref="Gen.WorldGenStep_Factions.PopulationMultiplier"/>) applies on top.
        /// </summary>
        public static float NewCivilizationMTBYearsFor(int otherCivilizations)
        {
            int rivals = otherCivilizations < 0 ? 0 : otherCivilizations;
            float mtb = LoneWorldMTBYears * (1 + rivals) * (1 + rivals);
            return mtb < NewCivilizationMTBYears ? mtb : NewCivilizationMTBYears;
        }

        /// <summary>
        /// How far from people already living in the world a newcomer settles, in days of travel by the
        /// caravan's reckoning (the same one <c>Director.RaidReach</c> measures raids by). Newcomers come
        /// across land and along coasts to where people already live, not to an empty continent nobody can
        /// reach: about a week and a half on the move, past a Neolithic war party's march
        /// (<c>RaidReach.NeolithicMaxTravelDays</c>, six days) so a newcomer is not always within raiding
        /// distance, and inside a medieval host's. SimWorld's own number. Where no site that close is good
        /// enough to settle, the newcomer settles wherever the world rewards it most, as before.
        /// </summary>
        public const float MigrationReachDays = 10f;

        /// <summary>
        /// The nearest a raiding band (a <c>permanentEnemy</c> newcomer) makes its camp to people already settled,
        /// in days of travel by the same reckoning as <see cref="MigrationReachDays"/> (backlog 68). Before this a
        /// reaver band took the best site in reach like any farmer and pitched its tents half a day from the town
        /// it raided. Real raiders camped at a remove: steppe peoples out on the grass days from the frontier
        /// towns, the Danes on islands and in fortified camps they could leave by water, border reivers in the
        /// hills; within a day's walk a town several times their number would have burned them out. Two days is
        /// still well inside any war party's reach (<c>Director.RaidReach.NeolithicMaxTravelDays</c>, six).
        /// On a world too small for anything in reach to lie that far (the arc bench's, where the whole reachable
        /// land is about a day across), the band takes the farther half of what is in reach instead.
        /// SimWorld's own number; <c>NewcomerMixTests</c> pins that a band never camps nearer, and on small worlds
        /// never in the nearer half.
        /// </summary>
        public const float RaiderCampMinDays = 2f;

        /// <summary>
        /// A settlement below this total population has nobody to spare for a new settlement — it is still
        /// close to its own founding-band size (<see cref="SettlementTuning.FoundingBandRange"/>) and has not
        /// yet grown into "more than one settlement's worth" of people. SimWorld's own judgement call; pinned
        /// by a test that a settlement under threshold never expands regardless of the MTB roll.
        /// </summary>
        public const int ExpansionPopulationThreshold = 100;

        /// <summary>
        /// Mean years between an eligible (above-threshold) settlement spinning off a new one. Deliberately
        /// faster than <see cref="NewCivilizationMTBYears"/>: growing into a second settlement is an ordinary
        /// demographic event for an established civilization, not the rarer, world-scale event a whole new
        /// rival civilization is.
        /// </summary>
        public const float ExpansionMTBYears = 50f;

        /// <summary>
        /// A civilization stops expanding once it holds this many settlements — reuses
        /// <see cref="Gen.WorldGenStep_Factions.SettlementsPerFactionRange"/>'s own upper bound (already
        /// authored for "how many settlements one faction instance gets") rather than inventing a second
        /// ceiling for the same idea.
        /// </summary>
        public static int MaxSettlementsPerFaction => Gen.WorldGenStep_Factions.SettlementsPerFactionRange.max;
    }
}
