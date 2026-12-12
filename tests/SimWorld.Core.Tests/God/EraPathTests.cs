using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// Each era after the first offers a choice of civic paths (host ux-plan 2.5, core request C2): the town takes
    /// the default when the era turns, the player may choose another inside the window, and the path's levers act
    /// through the simulation's own machinery for the rest of the era. See <see cref="EraPathDef"/>.
    /// </summary>
    public class EraPathTests : ContentTestBase
    {
        public EraPathTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.ResearchManager = new ResearchManager();
            // A fresh god subscribed to the fresh research manager, so era turns reach it.
            Find.God = new GodManager();
        }

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static EraPathDef Path(string name) => DefDatabase<EraPathDef>.GetNamed(name);

        private static StatDef Stat(string name) => DefDatabase<StatDef>.GetNamed(name);

        private static EraPaths Paths => Find.God.EraPaths;

        private static readonly HashSet<string> ConsumedStats = new HashSet<string>
        {
            "ResearchSpeed", "GlobalLearningFactor", "MiningSpeed", "MiningYield", "PainShockThreshold",
            "ImmunityGainSpeed", "MedicalTendQuality", "MentalBreakThreshold",
        };

        /// <summary>Every path in content, named here because theory data is read before content loads;
        /// <see cref="The_path_list_here_is_every_path_in_content"/> keeps it honest.</summary>
        private static readonly string[] AllPaths =
        {
            "EraPath_Tillage", "EraPath_Herding", "EraPath_PalaceEconomy", "EraPath_WarriorAristocracy",
            "EraPath_Law", "EraPath_Letters", "EraPath_Legions", "EraPath_Guilds", "EraPath_Church",
            "EraPath_CoalAndSteam", "EraPath_CanalsAndTrade", "EraPath_PlannedState", "EraPath_OpenNetworks",
            "EraPath_Garden", "EraPath_Frontier",
        };

        public static IEnumerable<object[]> EveryPath() => AllPaths.Select(p => new object[] { p });

        [Fact]
        public void The_path_list_here_is_every_path_in_content()
        {
            Assert.Equal(AllPaths.OrderBy(n => n), DefDatabase<EraPathDef>.AllDefsListForReading.Select(p => p.defName).OrderBy(n => n));
        }

        /// <summary>Into <paramref name="era"/> silently, as a scenario start is: no turn, so no path yet.</summary>
        private static void PlayerIn(EraDef era)
        {
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (p.era != null && p.era.order < era.order) Find.ResearchManager.SetProjectFinishedForSetup(p);
            }
            Assert.Same(era, Find.ResearchManager.CurrentEra);
            Assert.Null(Paths.Current);
        }

        /// <summary>Learns the era the civilization is in, so it turns into the next one for real.</summary>
        private static void FinishCurrentEra()
        {
            foreach (ResearchProjectDef p in Find.ResearchManager.CurrentEra!.Projects)
            {
                if (!p.IsFinished) Find.ResearchManager.FinishProject(p);
            }
        }

        private static Pawn Citizen()
        {
            Pawn p = NewHuman("Citizen");
            p.SetFaction(new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Home", "F_Home"));
            return p;
        }

        private static EraPathView View() => GodViewSnapshot.Capture().Era.Path!;

        // ---- content ----

        [Fact]
        public void Every_era_after_the_first_offers_two_or_three_paths_with_one_default()
        {
            List<EraDef> ladder = ResearchManager.OrderedEras();
            Assert.Empty(EraPathDef.PathsFor(ladder[0]));
            for (int i = 1; i < ladder.Count; i++)
            {
                List<EraPathDef> paths = EraPathDef.PathsFor(ladder[i]);
                Assert.InRange(paths.Count, 2, 3);
                Assert.Single(paths, p => p.isDefault);
            }
        }

        [Fact]
        public void Every_path_moves_only_stats_the_simulation_reads_and_its_mood_comes_and_goes_with_it()
        {
            foreach (EraPathDef p in DefDatabase<EraPathDef>.AllDefsListForReading)
            {
                foreach (StatModifier m in p.statFactors.Concat(p.statOffsets))
                {
                    Assert.True(ConsumedStats.Contains(m.stat!.defName), p.defName + " moves " + m.stat.defName + ", which nothing reads.");
                }
                if (p.moodThought != null) Assert.IsType<ThoughtWorker_UnderEraPath>(p.moodThought.Worker);
            }
        }

        [Theory]
        [MemberData(nameof(EveryPath))]
        public void Every_path_gives_something_and_takes_something(string defName)
        {
            EraPathDef p = Path(defName);
            float mood = EdictOption.MoodOf(p.moodThought);
            bool Raises(StatModifier m) => m.stat!.defName == "MentalBreakThreshold" ? m.value < 0f : m.value > 0f;
            bool gain = mood > 0f || p.edictSlotOffset > 0 || p.fieldSizeFactor > 1f || p.raidDeterrenceFactor > 1f
                || p.researchCostFactor < 1f || p.importCostFactor < 1f
                || p.statFactors.Any(m => m.value > 1f) || p.statOffsets.Any(Raises);
            bool cost = mood < 0f || p.edictSlotOffset < 0 || p.fieldSizeFactor < 1f || p.raidDeterrenceFactor < 1f
                || p.researchCostFactor > 1f || p.importCostFactor > 1f
                || p.statFactors.Any(m => m.value < 1f) || p.statOffsets.Any(m => !Raises(m));
            Assert.True(gain, defName + " gains nothing.");
            Assert.True(cost, defName + " costs nothing.");
            Assert.True(EraPathOption.EffectsOf(p).Count >= 2, defName + " says too little about itself.");
        }

        [Fact]
        public void No_default_path_speeds_research_or_slows_it_by_more_than_a_twentieth_before_the_last_era()
        {
            // The defaults are what an unwatched run lives under. None may speed research (doing nothing would then
            // be the rush), and none may slow it by more than 5 in 100, so an unwatched run's era pace moves by little
            // (lane L6, decisions C3: every default, like every other path, costs something).
            foreach (EraPathDef p in DefDatabase<EraPathDef>.AllDefsListForReading.Where(p => p.isDefault))
            {
                if (p.era == ResearchManager.OrderedEras().Last()) continue;
                Assert.DoesNotContain(p.statFactors, m => m.stat!.defName == "ResearchSpeed");
                Assert.InRange(p.researchCostFactor, 1f, 1.05f);
            }
        }

        [Fact]
        public void No_default_path_carries_two_gains_and_only_a_mood_cost()
        {
            // Decisions F3: a default that gave a decree and wider fields for a small mood cost was pure upside. Every
            // default with a mood cost as its only cost now gives exactly one edge.
            foreach (EraPathDef p in DefDatabase<EraPathDef>.AllDefsListForReading.Where(p => p.isDefault))
            {
                List<EraPathEffect> lines = EraPathOption.EffectsOf(p);
                int gains = lines.Count(l => l.Side == EffectSide.Gain);
                int costs = lines.Count(l => l.Side == EffectSide.Cost);
                Assert.True(costs >= 1, p.defName + " costs nothing");
                if (costs == 1 && EdictOption.MoodOf(p.moodThought) < 0f) Assert.True(gains <= 1, p.defName + " gives " + gains + " for a mood cost alone");
            }
        }

        // ---- the choice ----

        [Fact]
        public void An_era_turn_takes_the_default_and_opens_the_choice()
        {
            FinishCurrentEra();

            Assert.Same(Era("Agrarian"), Find.ResearchManager.CurrentEra);
            Assert.Same(Path("EraPath_Tillage"), Paths.Current);
            Assert.False(Paths.ChosenByPlayer);

            EraPathView view = View();
            Assert.True(view.AwaitingChoice);
            Assert.Equal(EraPathTuning.WindowTicks, view.ChoiceTicksLeft);
            Assert.Equal("EraPath_Tillage", view.CurrentPathDefName);
            Assert.Equal("EraPath_Tillage", view.DefaultPathDefName);
            Assert.Equal(2, view.Options.Count);
            Assert.All(view.Options, o => Assert.True(o.CanChoose, o.RefusalReason));
            Assert.All(view.Options, o => Assert.NotEmpty(o.Effects));

            PendingDecisionView row = Assert.Single(GodViewSnapshot.Capture().PendingDecisions, d => d.Kind == DecisionKind.EraPath);
            Assert.Equal("EraPath_Tillage", row.EraPathDefName);
            Assert.Equal(EraPathTuning.WindowTicks, row.TicksLeft);
            Assert.Contains("Herding", row.Summary);
            Assert.Equal("Choose the path of the Agrarian age", row.Title);

            Assert.Equal(new[] { "EraPath_Tillage" }, GodViewSnapshot.Capture().Era.PathsTaken);
        }

        [Fact]
        public void The_era_letter_names_the_choice_and_the_default()
        {
            string? line = EraTransitionUtility.PathsLine(Era("Bronze"));
            Assert.NotNull(line);
            Assert.Contains("Palace economy", line);
            Assert.Contains("Warrior aristocracy", line);
            Assert.EndsWith("the town takes Palace economy.", line);
            Assert.Null(EraTransitionUtility.PathsLine(Era("SticksAndStones")));
        }

        [Fact]
        public void Choosing_another_path_replaces_the_default_and_closes_the_choice()
        {
            FinishCurrentEra();

            GodCommandResult result = GodCommands.ChooseEraPath("EraPath_Herding");

            Assert.Equal(GodCommandOutcome.Done, result.Outcome);
            Assert.Same(Path("EraPath_Herding"), Paths.Current);
            Assert.True(Paths.ChosenByPlayer);
            Assert.False(View().AwaitingChoice);
            Assert.DoesNotContain(GodViewSnapshot.Capture().PendingDecisions, d => d.Kind == DecisionKind.EraPath);
            Assert.Equal(new[] { "EraPath_Herding" }, GodViewSnapshot.Capture().Era.PathsTaken);

            // One pick per era.
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.ChooseEraPath("EraPath_Tillage").Outcome);
            Assert.False(View().Options.Single(o => o.DefName == "EraPath_Tillage").CanChoose);
        }

        [Fact]
        public void Naming_the_default_confirms_it()
        {
            FinishCurrentEra();

            Assert.Equal(GodCommandOutcome.Done, GodCommands.ChooseEraPath("EraPath_Tillage").Outcome);

            Assert.Same(Path("EraPath_Tillage"), Paths.Current);
            Assert.True(Paths.ChosenByPlayer);
            Assert.True(View().ChosenByPlayer);
            Assert.False(View().AwaitingChoice);
        }

        [Fact]
        public void Ignored_the_choice_lapses_and_the_default_stands()
        {
            FinishCurrentEra();
            int opened = Find.TickManager.TicksGame;

            Find.TickManager.DebugSetTicksGame(opened + EraPathTuning.WindowTicks - 1);
            Assert.Equal(1, View().ChoiceTicksLeft);

            Find.TickManager.DebugSetTicksGame(opened + EraPathTuning.WindowTicks);
            Assert.False(View().AwaitingChoice);
            Assert.Same(Path("EraPath_Tillage"), Paths.Current);
            Assert.False(Paths.ChosenByPlayer);
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.ChooseEraPath("EraPath_Herding").Outcome);
            Assert.Same(Path("EraPath_Tillage"), Paths.Current);
        }

        [Theory]
        [InlineData("EraPath_PalaceEconomy")]
        [InlineData("NoSuchPath")]
        [InlineData("")]
        public void A_path_of_another_era_or_none_is_refused(string defName)
        {
            FinishCurrentEra();
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.ChooseEraPath(defName).Outcome);
            Assert.Same(Path("EraPath_Tillage"), Paths.Current);
        }

        [Fact]
        public void The_next_era_replaces_the_path_and_the_record_keeps_both()
        {
            FinishCurrentEra();
            GodCommands.ChooseEraPath("EraPath_Herding");

            FinishCurrentEra();

            Assert.Same(Era("Bronze"), Find.ResearchManager.CurrentEra);
            Assert.Same(Path("EraPath_PalaceEconomy"), Paths.Current);
            Assert.False(Paths.ChosenByPlayer);
            Assert.True(View().AwaitingChoice);
            Assert.Equal(new[] { "EraPath_Herding", "EraPath_PalaceEconomy" }, GodViewSnapshot.Capture().Era.PathsTaken);
        }

        [Fact]
        public void The_first_era_has_no_path_to_show()
        {
            Assert.Null(GodViewSnapshot.Capture().Era.Path);
            Assert.DoesNotContain(GodViewSnapshot.Capture().PendingDecisions, d => d.Kind == DecisionKind.EraPath);
        }

        // ---- the levers, each path forced ----

        /// <summary>
        /// Forces <paramref name="defName"/> and checks every lever it declares moves the reading the simulation
        /// takes, in the declared direction, against the same town with no path at all.
        /// </summary>
        [Theory]
        [MemberData(nameof(EveryPath))]
        public void Every_paths_levers_move_what_the_simulation_reads(string defName)
        {
            EraPathDef path = Path(defName);
            PlayerIn(path.era!);
            Pawn citizen = Citizen();
            Pawn stranger = NewHuman("Raider");
            var stats = path.statFactors.Concat(path.statOffsets).Select(m => m.stat!).Distinct().ToList();
            var before = stats.ToDictionary(s => s, s => citizen.GetStatValue(s));
            var strangerBefore = stats.ToDictionary(s => s, s => stranger.GetStatValue(s));
            int slots = Find.God.EdictSlots;
            float quiet = RaidReputation.QuietDays(1);
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.AllDefsListForReading.First(p => p.era == path.era);
            float cost = EraPacing.CostFactorFor(project);

            Paths.Notify_EraReached(path.era!);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.ChooseEraPath(defName).Outcome);
            Assert.Same(path, Paths.Current);

            foreach (StatModifier m in path.statFactors)
            {
                float after = citizen.GetStatValue(m.stat!);
                if (m.value > 1f) Assert.True(after > before[m.stat!], defName + " did not raise " + m.stat!.defName);
                if (m.value < 1f) Assert.True(after < before[m.stat!], defName + " did not lower " + m.stat!.defName);
            }
            foreach (StatModifier m in path.statOffsets)
            {
                float after = citizen.GetStatValue(m.stat!);
                if (m.value > 0f) Assert.True(after > before[m.stat!], defName + " did not raise " + m.stat!.defName);
                if (m.value < 0f) Assert.True(after < before[m.stat!], defName + " did not lower " + m.stat!.defName);
            }
            foreach (StatDef s in stats) Assert.Equal(strangerBefore[s], stranger.GetStatValue(s), 4);

            Assert.Equal(slots + path.edictSlotOffset, Find.God.EdictSlots);
            Assert.Equal(quiet * path.raidDeterrenceFactor, RaidReputation.QuietDays(1), 3);
            Assert.Equal(cost * path.researchCostFactor, EraPacing.CostFactorFor(project), 4);
            Assert.Equal(path.fieldSizeFactor, Paths.FieldSizeFactor);
            Assert.Equal(path.importCostFactor, Paths.ImportCostFactor);

            if (path.moodThought != null)
            {
                Assert.True(path.moodThought.Worker!.CurrentState(citizen).Active, defName + "'s mood is not felt");
                Assert.False(path.moodThought.Worker!.CurrentState(stranger).Active);
            }
        }

        [Fact]
        public void Tillage_keeps_a_larger_field_than_herding()
        {
            CoreMap map = new CoreMap(60, 60, SimWorld.Map.TerrainDefOf.Soil);
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Farmtown", 0);
            for (int i = 0; i < 8; i++)
            {
                Pawn p = new Pawn(Human, "Farmer" + i);
                settlement.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(i, 0, 0), map);
            }
            int none = FarmingInitiative.FieldCellsWantedFor(settlement, map);
            Assert.True(none > 0);

            FinishCurrentEra();
            int tillage = FarmingInitiative.FieldCellsWantedFor(settlement, map);
            Find.God = new GodManager();
            Find.God.EraPaths.Notify_EraReached(Era("Agrarian"));
            GodCommands.ChooseEraPath("EraPath_Herding");
            int herding = FarmingInitiative.FieldCellsWantedFor(settlement, map);

            Assert.True(tillage > none, "tillage " + tillage + " against " + none);
            Assert.True(herding < none, "herding " + herding + " against " + none);
        }

        [Fact]
        public void Canals_halve_what_a_caravan_pays_for_ore()
        {
            PlayerIn(Era("Industrial"));
            WorldGrid grid = WorldGrid.Generate(2);
            for (int i = 0; i < grid.TilesCount; i++)
            {
                grid.Tiles[i].elevation = 50f;
                grid.Tiles[i].biome = BiomeDefOf.TemperateForest;
            }
            var world = new CoreWorld(new WorldInfo { name = "Test", seedString = "canal", seed = 11, subdivisionLevel = 2 }, grid);
            Find.World = world;
            var town = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Plainstead", 0);
            world.worldObjects.Add(town);
            int far = grid.NeighborsOf(grid.NeighborsOf(0).First()).First(t => t != 0);
            grid.Tiles[far].deposits.Add(new TileDeposit(DepositDefOf.Ore, 0.6f));
            var mine = new Settlement(WorldObjectDefOf.Settlement, far, null, "Orehold", 0);
            world.worldObjects.Add(mine);
            town.AddStore(EconomyThingDefOf.Silver, 50000);

            Find.God.EraPaths.Notify_EraReached(Era("Industrial"));
            GodCommands.ChooseEraPath("EraPath_CanalsAndTrade");
            (ThingDef Ore, int Count)? bought = MetalImport.TryImport(town, new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil));

            Assert.NotNull(bought);
            MetalImport.CheapestSupplier(grid, town, bought!.Value.Ore, out TradeRouteAccess route);
            float full = route.UnitCostFor(bought.Value.Ore) * bought.Value.Count;
            int paid = 50000 - town.StoreCountOf(EconomyThingDefOf.Silver);
            Assert.InRange(paid, 1, full * 0.5f + bought.Value.Count);
        }

        // ---- saves ----

        [Fact]
        public void An_open_choice_and_a_players_pick_survive_a_save()
        {
            FinishCurrentEra();
            int until = Paths.OpenUntilTick;

            GodManager open = RoundTrip(Find.God);
            Assert.Same(Path("EraPath_Tillage"), open.EraPaths.Current);
            Assert.Equal(until, open.EraPaths.OpenUntilTick);
            Assert.False(open.EraPaths.ChosenByPlayer);

            GodCommands.ChooseEraPath("EraPath_Herding");
            GodManager picked = RoundTrip(Find.God);
            Assert.Same(Path("EraPath_Herding"), picked.EraPaths.Current);
            Assert.True(picked.EraPaths.ChosenByPlayer);
            Assert.Equal(-1, picked.EraPaths.OpenUntilTick);
            Assert.Equal(new[] { Path("EraPath_Herding") }, picked.EraPaths.Taken);
        }

        [Fact]
        public void A_save_from_before_paths_loads_with_none()
        {
            FinishCurrentEra();
            string xml = Scribe.SaveToString(Find.God, "god");
            int start = xml.IndexOf("<eraPaths>", System.StringComparison.Ordinal);
            int end = xml.IndexOf("</eraPaths>", System.StringComparison.Ordinal) + "</eraPaths>".Length;
            Assert.True(start >= 0 && end > start, "the save carries no eraPaths node to strip");
            string old = xml.Remove(start, end - start);

            GodManager loaded = Scribe.Load<GodManager>(old, "god", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Null(loaded.EraPaths.Current);
            Assert.False(loaded.EraPaths.ChoiceOpen);
            Assert.Empty(loaded.EraPaths.Taken);
        }

        private static GodManager RoundTrip(GodManager god)
        {
            string xml = Scribe.SaveToString(god, "god");
            GodManager loaded = Scribe.Load<GodManager>(xml, "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            return loaded;
        }
    }
}
