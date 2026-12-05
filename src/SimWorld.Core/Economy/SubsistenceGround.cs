using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// Whether a people with no map can live off a piece of land: whether what its hands grow there, by
    /// <see cref="SettlementSubsistence"/>'s own rate, is at least what they eat (backlog 71).
    ///
    /// <para/><b>What was wrong.</b> A newcomer people picked its site by <see cref="World.Siting.SiteScorer"/>, which
    /// reads the soil, game and timber deposits on and around a tile, and then ate by
    /// <see cref="SettlementSubsistence"/>, which grows what the tile's biome allows. The two disagreed on desert: a
    /// desert tile beside arable soil scores as a good site, and a settlement there grows under half of what it eats.
    /// On solo seed 99 a tribe of 38 founded Whitemoor on desert 0.8 days from the player's town on day 15, ate its
    /// founding rations by day 30, lost 19 people to hunger on day 39 and was down to one by day 87. That one
    /// survivor went on sending caravans for the rest of the run.
    ///
    /// <para/><b>The rule now, from real life.</b> Settlers put a farming village where the land feeds it. Peoples
    /// of the desert lived as herders and traders at low density, or at an oasis; a band of forty does not sit down
    /// on sand and starve. So a newcomer people, and a colony an existing people sends out, settles only on land
    /// where <see cref="HarvestPerMouth"/> is at least one. This reads the same figures the harvest does
    /// (<see cref="SettlementSubsistenceTuning.YieldRatio"/> times
    /// <see cref="SettlementSubsistenceTuning.LandYieldFactor"/>), so the place a people chooses and the food it
    /// then grows can no longer disagree. On shipped content that rules out desert, extreme desert and ice; tundra
    /// and dry shrubland still feed a village. The player's own start and the world's opening towns are untouched:
    /// the first is placed by <c>World.Siting.FoundingGround</c>, and the second are counted, not fed.
    /// </summary>
    public static class SubsistenceGround
    {
        /// <summary>What a person working <paramref name="biome"/>'s land with no map grows, as a share of what
        /// they eat: 1 is break-even, above 1 a surplus, 0 for land that bears nothing edible or no biome.</summary>
        public static float HarvestPerMouth(BiomeDef? biome) =>
            SettlementSubsistenceTuning.YieldRatio * SettlementSubsistenceTuning.LandYieldFactor(biome);

        /// <summary>Whether a people settling on <paramref name="biome"/> grows at least what it eats.</summary>
        public static bool Feeds(BiomeDef? biome) => HarvestPerMouth(biome) >= 1f;
    }
}
