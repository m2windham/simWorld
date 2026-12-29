using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.World.Gen;
using SimWorld.World.Siting;

namespace SimWorld.World
{
    /// <summary>
    /// Rival civilizations emerging from the running simulation instead of being placed at world generation
    /// (spec §5b.4/§5b.5, tracker items <c>settlements.emergence</c> and <c>worldgen.civscale</c>). Ticked
    /// from <see cref="World.WorldTick"/> — "something a caller ticks", per the module's own brief, not a
    /// second game loop: this class owns no clock of its own, reads <see cref="Find.TickManager"/> exactly
    /// like every other per-interval system in this codebase (<see cref="Settlement.GrowthTick"/>,
    /// <c>Director.Storyteller.StorytellerTick</c>), and does nothing on ticks that are not a whole
    /// <see cref="EmergenceTuning.CheckIntervalTicks"/> apart.
    /// <para/>
    /// Two distinct events, both routed through <see cref="SettlementFounder"/> so a settlement this class
    /// creates is a real <see cref="Settlement"/> exactly like every other one (spec §5b.5):
    /// <list type="bullet">
    /// <item><b>A new civilization emerges</b> (<see cref="TryEmergeNewCivilization"/>): a fresh
    /// <see cref="Faction"/> is created and given one settlement via <see cref="SettlementFounder.Found"/> —
    /// a real, live, Full-tier founding band, chronicled, exactly the founding moment the player's own start
    /// gets (spec §5b.3). Nothing emerges ahead of the world's age: every people lives in it
    /// (<see cref="FactionAdvancement.TechLevelOf(FactionDef)"/>), so any kind can arrive in any age
    /// (<see cref="EligibleFactionDefs"/>).</item>
    /// <item><b>An existing civilization grows into a second settlement</b>
    /// (<see cref="TryExpandExistingCivilizations"/>): once a settlement is large enough to spare people
    /// (<see cref="EmergenceTuning.ExpansionPopulationThreshold"/>), it may found a colony via
    /// <see cref="SettlementFounder.FoundColony"/> — a small, freshly-seeded Statistical population, not a
    /// live band (routine growth, not an origin story), sited within the parent's own <see cref="WorldRegion"/>
    /// and chronicled as an expansion rather than a founding.</item>
    /// </list>
    /// Both use this manager's own <see cref="RandomStream"/>, seeded once from the world at construction and
    /// never touched by anything else — the same seed always produces the same emergence history, regardless
    /// of what else in the game has consumed <see cref="Rand.Current"/> by the time a check runs.
    /// </summary>
    public sealed class EmergenceManager : IExposable
    {
        private RandomStream rand = null!;

        /// <summary>For Scribe's deep-load construction.</summary>
        public EmergenceManager()
        {
        }

        /// <summary>Seeds this manager's stream from the world's own seed, salted so it never draws the same
        /// sequence as world generation's own steps (each of which salts by its own defName — see
        /// <see cref="WorldGenStep.SeededStream"/>).</summary>
        public EmergenceManager(int worldSeed)
        {
            rand = new RandomStream(GenText.StableStringHash(worldSeed + "_Emergence"));
        }

        /// <summary>Call once per game tick (see <see cref="World.WorldTick"/>). Only acts every
        /// <see cref="EmergenceTuning.CheckIntervalTicks"/> ticks.</summary>
        public void Tick(World world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            int now = Find.TickManager.TicksGame;
            // Not on the very first tick: the game is still being set up, and the player has not founded the
            // settlement a newcomer would come to settle near.
            if (now <= 0 || now % EmergenceTuning.CheckIntervalTicks != 0) return;

            TryEmergeNewCivilization(world);
            TryExpandExistingCivilizations(world);
        }

        // ---- a new civilization emerges ----

        private void TryEmergeNewCivilization(World world)
        {
            float popMultiplier = WorldGenStep_Factions.PopulationMultiplier[world.info.overallPopulation];
            float mtb = EmergenceTuning.NewCivilizationMTBYearsFor(RivalCivilizations(world)) / Math.Max(popMultiplier, 0.05f);
            if (!rand.MTBEventOccurs(mtb, GenDate.TicksPerYear, EmergenceTuning.CheckIntervalTicks)) return;

            IReadOnlyList<FactionDef> eligible = EligibleFactionDefs(world);
            if (eligible.Count == 0) return; // nothing era-appropriate left room to emerge.

            FactionDef chosen = GenCollection.RandomElementByWeight(eligible, d => Math.Max(0.01f, d.NewcomerWeight), rand);

            SiteWeightDef? weights = CurrentSiteWeights();
            if (weights == null) return; // no site-weight content loaded; nothing to score against.

            var existing = new List<WorldObject>(world.worldObjects);
            if (!TryPickNewcomerSite(world, chosen, existing, weights, out int tile)) return;

            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Faction f in world.factions) usedNames.Add(f.name);
            string factionName = FactionNameMaker.MakeFactionName(chosen, rand, usedNames);
            var faction = new Faction(chosen, factionName, world.NextLoadId("Faction"));
            world.factions.Add(faction);
            Find.FactionManager.Add(faction);
            foreach (Faction other in world.factions)
            {
                if (!ReferenceEquals(other, faction)) faction.TryMakeInitialRelationsWith(other, rand);
            }

            int bandSize = rand.Range(SettlementTuning.FoundingBandRange);
            Settlement settlement = SettlementFounder.Found(world, tile, faction, bandSize, rand);

            Find.Storyteller.RecordChronicle(
                "Civilization emerged: " + factionName + " (" + chosen.LabelCap + "), founding " + settlement.name + ".");
        }

        /// <summary>
        /// How many civilizations share the world with the player's own: every faction that is neither the
        /// player's nor hidden. What <see cref="EmergenceTuning.NewCivilizationMTBYearsFor"/> reads to tell an
        /// empty world from a full one.
        /// </summary>
        public static int RivalCivilizations(World world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            int count = 0;
            foreach (Faction f in world.factions)
            {
                if (!f.def.isPlayer && !f.def.hidden) count++;
            }
            return count;
        }

        /// <summary>
        /// Where a newcomer of <paramref name="def"/> settles: the best site within
        /// <see cref="EmergenceTuning.MigrationReachDays"/> of a settlement already in the world, travelling water
        /// as a people of its kind in the world's age can (<see cref="Director.RaidReach.SeaReachOf(TechLevel)"/> of
        /// <see cref="FactionAdvancement.TechLevelOf(FactionDef)"/>: a borderland newcomer in the stone age paddles the
        /// coast like everyone else, rather than crossing open sea on its def's Industrial level), so the people it settles
        /// beside can actually meet it (backlog 13). When the world holds no settlement yet, or nothing that close
        /// scores above zero, the best site anywhere, as before. A raiding band (a <see cref="FactionDef.permanentEnemy"/>
        /// def) camps at <see cref="EmergenceTuning.RaiderCampMinDays"/> or more where it can, else in the farther half
        /// of the land in reach, and never in the nearer half (backlog 68).
        /// </summary>
        public static bool TryPickNewcomerSite(World world, FactionDef def, IReadOnlyList<WorldObject> existing, SiteWeightDef weights, out int tile)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (def == null) throw new ArgumentNullException(nameof(def));
            var homes = new List<int>();
            foreach (Settlement s in world.Settlements) homes.Add(s.tile);
            if (homes.Count > 0)
            {
                Dictionary<int, float> near = MigrationReach.TravelDaysWithin(
                    world.grid, homes, Director.RaidReach.SeaReachOf(FactionAdvancement.TechLevelOf(def)), EmergenceTuning.MigrationReachDays);
                // A raiding band camps out of easy reach of the people it means to raid: close enough to strike, far
                // enough not to be struck back before it can move (EmergenceTuning.RaiderCampMinDays). Where nothing
                // that far makes a camp (a small world, where the whole land in reach is about a day across, or no
                // good site out there), it takes the farther half of what is in reach: the edge of the settled land.
                // Never the doorstep: even the last resort below leaves the nearer half alone.
                var reachable = new List<(int Tile, float Days)>();
                foreach (int candidate in LandCandidateTiles(world.grid))
                {
                    if (near.TryGetValue(candidate, out float days)) reachable.Add((candidate, days));
                }
                if (!def.permanentEnemy)
                {
                    if (TryPickBestSite(world.grid, reachable.ConvertAll(r => r.Tile), existing, weights, out tile)) return true;
                }
                else if (reachable.Count > 0)
                {
                    var byDays = reachable.ConvertAll(r => r.Days);
                    byDays.Sort();
                    float edge = byDays[byDays.Count / 2];
                    foreach (float floor in new[] { EmergenceTuning.RaiderCampMinDays, edge })
                    {
                        List<int> far = reachable.FindAll(r => r.Days >= floor).ConvertAll(r => r.Tile);
                        if (TryPickBestSite(world.grid, far, existing, weights, out tile)) return true;
                    }
                    var doorstep = new HashSet<int>(reachable.FindAll(r => r.Days < edge).ConvertAll(r => r.Tile));
                    var away = new List<int>();
                    foreach (int candidate in LandCandidateTiles(world.grid))
                    {
                        if (!doorstep.Contains(candidate)) away.Add(candidate);
                    }
                    return TryPickBestSite(world.grid, away, existing, weights, out tile);
                }
            }
            return TryPickBestSite(world.grid, LandCandidateTiles(world.grid), existing, weights, out tile);
        }

        /// <summary>
        /// Every non-hidden, non-player <see cref="FactionDef"/> that could emerge right now: under its own
        /// <see cref="FactionDef.maxCountAtGameStart"/>
        /// (reused as a total-instance ceiling, not only a game-start one: the same authored cap that would
        /// have bounded this def's count at world generation bounds how many of it can ever exist). Public and
        /// pure so era-gating is directly testable without depending on a probabilistic MTB roll.
        ///
        /// <para/><b><see cref="FactionDef.canMakeRandomly"/> is read here, and this is the site the wiring
        /// audit's recorded reason had wrong.</b> That reason said the flag was blocked on "faction
        /// generation choosing randomly: FactionGenerator creates the shipped set outright". It does — but
        /// <see cref="FactionGenerator"/> stopped being the only thing that creates a faction the moment this
        /// class landed: <see cref="TryEmergeNewCivilization"/> picks a <see cref="FactionDef"/> at random,
        /// weighted by <see cref="FactionDef.settlementGenerationWeight"/>, every time a new civilization
        /// emerges during play. That <i>is</i> the random faction-count roll the flag exists to be excluded
        /// from, and it was not excluding anybody. On shipped content the filter changes nothing — the only
        /// def declaring <c>canMakeRandomly false</c> is the player's own, which the <c>isPlayer</c> test
        /// above already removes — so the flag is load-bearing for content rather than for today's behaviour:
        /// a scenario-only or placeholder def would otherwise have emerged on its own.
        ///
        /// <para/><b>Any age, not the def's.</b> This used to admit a def only once the player's civilization had
        /// mastered its <see cref="FactionDef.techLevel"/>, the "era seeding" half of <c>worldgen.civscale</c>, so
        /// nothing emerged more advanced than the most advanced people known. Every people now lives in the world's
        /// age (<see cref="FactionAdvancement.TechLevelOf(FactionDef)"/>), so nothing that emerges can be ahead of it,
        /// and the gate only kept kinds of people out of ages they belong in: a borderland, trading people could not
        /// turn up until the age of steam, and a reaver band not before bronze, though a populated world opens its
        /// stone age with both, and traders (the obsidian and amber roads) and raiding bands (Talheim) are as old as
        /// farming. So every kind can arrive in any age, armed and travelling as that age allows.
        /// </summary>
        public static IReadOnlyList<FactionDef> EligibleFactionDefs(World world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            var result = new List<FactionDef>();
            foreach (FactionDef def in DefDatabase<FactionDef>.AllDefsListForReading)
            {
                if (def.hidden || def.isPlayer || !def.canMakeRandomly) continue;
                int existingCount = world.factions.Count(f => f.def == def);
                if (existingCount >= def.maxCountAtGameStart) continue;
                result.Add(def);
            }
            return result;
        }

        // ---- an existing civilization grows into a second settlement ----

        private void TryExpandExistingCivilizations(World world)
        {
            float popMultiplier = WorldGenStep_Factions.PopulationMultiplier[world.info.overallPopulation];
            float mtb = EmergenceTuning.ExpansionMTBYears / Math.Max(popMultiplier, 0.05f);

            // Snapshot: only settlements that already existed when this check began are eligible to expand
            // this tick, so one expansion cannot chain into another within the same check.
            var settlements = world.worldObjects.OfType<Settlement>().ToList();
            foreach (Settlement settlement in settlements)
            {
                if (settlement.faction == null) continue;
                if (settlement.TotalPopulation < EmergenceTuning.ExpansionPopulationThreshold) continue;
                int settlementsOfFaction = settlements.Count(s => s.faction == settlement.faction);
                if (settlementsOfFaction >= EmergenceTuning.MaxSettlementsPerFaction) continue;
                if (!rand.MTBEventOccurs(mtb, GenDate.TicksPerYear, EmergenceTuning.CheckIntervalTicks)) continue;

                if (!TryFoundColonyFor(world, settlement)) continue; // no room in the parent's own region this time; try again next check.
            }
        }

        private bool TryFoundColonyFor(World world, Settlement parent)
        {
            SiteWeightDef? weights = CurrentSiteWeights();
            if (weights == null) return false;

            WorldRegion? region = world.regions.FirstOrDefault(r => r.tiles.Contains(parent.tile));
            IEnumerable<int> candidates = region != null
                ? region.tiles.Where(t => !world.grid.Tiles[t].WaterCovered && (world.grid.Tiles[t].biome?.canBuildBase ?? false))
                : LandCandidateTiles(world.grid);

            var existing = new List<WorldObject>(world.worldObjects);
            if (!TryPickBestSite(world.grid, candidates, existing, weights, out int tile)) return false;

            int population = rand.Range(SettlementTuning.FoundingBandRange);
            SettlementFounder.FoundColony(world, tile, parent.faction, population, rand);
            return true;
        }

        // ---- shared siting ----

        private static IEnumerable<int> LandCandidateTiles(WorldGrid grid)
        {
            for (int i = 0; i < grid.TilesCount; i++)
            {
                Tile tile = grid.Tiles[i];
                if (!tile.WaterCovered && (tile.biome?.canBuildBase ?? false)) yield return i;
            }
        }

        /// <summary>
        /// The best-scoring candidate (spec §5b.2: decisive, not advisory, for emergent foundings) at least
        /// <see cref="WorldGenStep_Factions.MinSettlementDistance"/> tiles from every existing settlement —
        /// the exact spacing rule world generation itself uses, so an emerged settlement never lands
        /// implausibly close to one placed at world start. False when nothing scored above zero (no
        /// necessity-satisfying tile available) or no candidate was far enough from an existing settlement.
        ///
        /// <para/>A candidate whose land cannot feed a people with no map is passed over
        /// (<see cref="Economy.SubsistenceGround.Feeds"/>, backlog 71): the scorer reads soil and game around a tile, the
        /// harvest reads the tile's biome, and on desert the two disagreed until a village of 38 starved to one.
        /// </summary>
        private static bool TryPickBestSite(WorldGrid grid, IEnumerable<int> candidates, IReadOnlyList<WorldObject> existing, SiteWeightDef weights, out int tile)
        {
            int minDistance = WorldGenStep_Factions.MinSettlementDistance(grid.TilesCount);
            int best = -1;
            float bestScore = 0f;
            foreach (int candidate in candidates)
            {
                bool tooClose = false;
                for (int i = 0; i < existing.Count; i++)
                {
                    if (grid.ApproxDistanceInTiles(candidate, existing[i].tile) < minDistance) { tooClose = true; break; }
                }
                if (tooClose) continue;
                if (!Economy.SubsistenceGround.Feeds(grid.Tiles[candidate].biome)) continue;

                float score = SiteScorer.Score(grid, candidate, weights);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }
            tile = best;
            return best >= 0;
        }

        /// <summary>The <see cref="SiteWeightDef"/> for the player's civilization's current era
        /// (<see cref="ResearchManager.CurrentEra"/>): newcomers settle by what the people they come to value.</summary>
        private static SiteWeightDef? CurrentSiteWeights() => SiteWeightDef.ForEra(Find.ResearchManager.CurrentEra);

        public void ExposeData()
        {
            int seed = rand?.Seed ?? 0;
            int iterations = rand != null ? unchecked((int)rand.Iterations) : 0;
            Scribe_Values.Look(ref seed, "randSeed", 0);
            Scribe_Values.Look(ref iterations, "randIterations", 0);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                rand = new RandomStream(seed);
                rand.Restore(seed, unchecked((uint)iterations));
            }
        }
    }
}
