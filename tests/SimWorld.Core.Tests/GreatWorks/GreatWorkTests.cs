using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.GreatWorks;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using Xunit;

namespace SimWorld.Tests.GreatWorks
{
    /// <summary>
    /// The town's great work (<see cref="GreatWorkProject"/>): refused before its age, raised stage by stage on
    /// materials and builder-hours, stopped by hard times, and, once finished, offered as an ending that the recap
    /// tells. Behaviour, not the tuned numbers.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GreatWorkTests : ContentTestBase
    {
        public GreatWorkTests(CoreContentFixture content) : base(content)
        {
        }

        private static Game NewTown(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 2, soloStart: true, bandSize: 20);
            Settlement town = game.World!.worldObjects.OfType<Settlement>().First();
            if (town.InteriorMap == null) town.EnterMap(game.World);
            return game;
        }

        private static Settlement Town(Game game) => game.HomeSettlement()!;

        private static global::SimWorld.Map.Map MapOf(Game game) => Town(game).InteriorMap!;

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private static void ReachEra(EraDef era)
        {
            ResearchManager research = Find.ResearchManager;
            for (int guard = 0; guard < 20 && research.CurrentEra!.order < era.order; guard++)
            {
                EraDef current = research.CurrentEra!;
                foreach (ResearchProjectDef p in research.AllProjects.Where(p => p.era == current).ToList()) research.SetProjectFinishedForSetup(p);
            }
            Assert.True(research.CurrentEra!.order >= era.order);
        }

        private static GreatWorkDef Monument => GreatWorkDefOf.Monument;

        /// <summary>Puts everything every stage needs into the town's stores, over what the town keeps back for its
        /// fires and building (<see cref="GreatWorkReserve"/>).</summary>
        private static void StockEverything(Settlement town)
        {
            foreach (GreatWorkStage s in Monument.stages)
            {
                foreach (GreatWorkMaterial m in s.materials) town.AddStore(m.things[0], m.count + GreatWorkReserve.Keep(town.InteriorMap!, m.things[0]));
            }
        }

        private static Game StartedTown(string seed)
        {
            Game game = NewTown(seed);
            Run(game, 2 * RunStory.CheckIntervalTicks);
            ReachEra(Monument.minEra!);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.StartGreatWork().Outcome);
            MapOf(game).outdoorTemperature = 15f;
            Feed(Town(game));
            return game;
        }

        /// <summary>Fills the town's stores with food, so the test town is not hungry.</summary>
        private static void Feed(Settlement town)
        {
            ThingDef food = DefDatabase<ThingDef>.AllDefsListForReading
                .First(d => d.category == ThingCategory.Item && d.IsNutritionGivingIngestible && d.ingestible!.nutrition > 0f);
            town.AddStore(food, (int)(1000f / food.ingestible!.nutrition));
        }

        private static void FinishStage(Game game)
        {
            GreatWorkProject work = game.GreatWork;
            Assert.Equal("", work.Levy(Monument.stages[work.Stage], Town(game), MapOf(game)));
            work.AddHours(Monument, MapOf(game), work.HoursNeeded, Find.TickManager.TicksGame, Town(game));
        }

        [Fact]
        public void The_content_is_a_long_staged_work_of_a_late_age()
        {
            Assert.True(Monument.stages.Count >= 3);
            Assert.All(Monument.stages, s => Assert.NotEmpty(s.materials));
            Assert.True(Monument.minEra!.order >= 4, "a great work belongs to the age of cathedrals or later");
            // Hundreds of builder-days: the town's spare hands for seasons, not a building finished in a week.
            Assert.True(Monument.stages.Sum(s => s.builderDays) >= 300f);
        }

        [Fact]
        public void It_is_refused_before_its_age_with_a_reason()
        {
            Game game = NewTown("gw-early");
            Run(game, RunStory.CheckIntervalTicks);
            Assert.True(Find.ResearchManager.CurrentEra!.order < Monument.minEra!.order);

            GodViewSnapshot view = GodViewSnapshot.Capture();
            Assert.False(view.GreatWork!.CanStart);
            Assert.StartsWith("Reach the ", view.GreatWork.StartReason);
            GodCommandResult result = GodCommands.StartGreatWork();
            Assert.Equal(GodCommandOutcome.Refused, result.Outcome);
            Assert.Equal(view.GreatWork.StartReason, result.Reason);
            Assert.Equal(GreatWorkState.NotStarted, game.GreatWork.State);
        }

        [Fact]
        public void Starting_it_stakes_a_site_and_a_second_start_changes_nothing()
        {
            Game game = StartedTown("gw-start");
            Assert.Equal(GreatWorkState.Building, game.GreatWork.State);
            Assert.Single(MapOf(game).listerThings.ThingsOfDef(Monument.siteDef!));
            Assert.Equal(GodCommandOutcome.NoChange, GodCommands.StartGreatWork().Outcome);

            GreatWorkView view = GodViewSnapshot.Capture().GreatWork!;
            Assert.Equal(1, view.Stage);
            Assert.Equal(Monument.stages.Count, view.StageCount);
            Assert.Equal(Monument.siteDef!.defName, view.SiteDefName);
            Assert.Equal(0f, view.Percent);
        }

        [Fact]
        public void A_stage_waits_on_its_materials_and_takes_them_from_the_stores()
        {
            Game game = StartedTown("gw-materials");
            Settlement town = Town(game);
            GreatWorkProject work = game.GreatWork;
            GreatWorkMaterial stone = Monument.stages[0].materials[0];
            foreach (ThingDef d in stone.things.Concat(stone.rough)) town.SetStoreCount(d, 0);
            foreach (Thing t in stone.things.Concat(stone.rough).SelectMany(d => MapOf(game).listerThings.ThingsOfDef(d)).ToList()) t.Destroy();

            work.Tick(Find.TickManager.TicksGame, town, MapOf(game));
            Assert.Equal(GreatWorkWait.Materials, work.Wait);
            Assert.Contains(stone.label, work.WaitingOn);
            Assert.Equal(0f, work.HoursDone);
            Assert.StartsWith("Needs ", GodViewSnapshot.Capture().GreatWork!.WaitingOn);

            // Rough stone counts as cut blocks; the levy takes only what the stage still needs.
            town.AddStore(stone.rough[0], stone.count / GreatWorkTuning.BlocksPerChunk + 5);
            Assert.Equal("", work.Levy(Monument.stages[0], town, MapOf(game)));
            Assert.Equal(stone.count, work.Delivered(0));
            Assert.Equal(5, town.StoreCountOf(stone.rough[0]));
        }

        [Fact]
        public void A_stage_needs_its_builder_hours_and_then_the_next_stage_stands_on_the_site()
        {
            Game game = StartedTown("gw-labour");
            StockEverything(Town(game));
            GreatWorkProject work = game.GreatWork;
            Assert.Equal("", work.Levy(Monument.stages[0], Town(game), MapOf(game)));

            work.AddHours(Monument, MapOf(game), work.HoursNeeded / 2f, Find.TickManager.TicksGame, Town(game));
            Assert.Equal(0, work.Stage);
            float half = GodViewSnapshot.Capture().GreatWork!.StagePercent;
            Assert.InRange(half, 0.4f, 0.6f);

            work.AddHours(Monument, MapOf(game), work.HoursNeeded, Find.TickManager.TicksGame, Town(game));
            Assert.Equal(1, work.Stage);
            Assert.Single(MapOf(game).listerThings.ThingsOfDef(Monument.stages[0].building!));
            Assert.Empty(MapOf(game).listerThings.ThingsOfDef(Monument.siteDef!));
            // The next stage starts with nothing handed over: it needs its own materials.
            Assert.Equal(0, work.Delivered(0));
        }

        /// <summary>Someone standing on the site when the walls go up, or the finished work, is moved off it to a
        /// cell they can stand on, never walled in.</summary>
        [Fact]
        public void Nobody_is_walled_into_a_stage_that_cannot_be_walked()
        {
            Game game = StartedTown("gw-walledin");
            StockEverything(Town(game));
            global::SimWorld.Map.Map map = MapOf(game);
            GreatWorkProject work = game.GreatWork;
            var middle = new IntVec3(work.Site.x + Monument.width / 2, 0, work.Site.z + Monument.height / 2);
            for (int i = 0; i < Monument.stages.Count; i++)
            {
                Pawn bystander = map.mapPawns.AllPawnsSpawned.First(PawnUtility.IsColonist);
                bystander.Position = middle;
                FinishStage(game);
                Assert.True(GenGrid.Walkable(bystander.Position, map),
                    "stage " + i + " left " + bystander.Label + " on an unwalkable cell " + bystander.Position);
                ThingDef stage = Monument.stages[i].building!;
                if (stage.passability == Traversability.Impassable)
                {
                    Assert.False(bystander.Position.x >= work.Site.x && bystander.Position.x < work.Site.x + Monument.width
                        && bystander.Position.z >= work.Site.z && bystander.Position.z < work.Site.z + Monument.height,
                        "still inside the " + stage.defName);
                }
            }
            Assert.Equal(GreatWorkState.Finished, work.State);
        }

        /// <summary>Goods lying on the site when a stage goes up are set down beside it, whole, not destroyed.</summary>
        [Fact]
        public void Goods_on_the_site_are_set_aside_not_destroyed()
        {
            Game game = StartedTown("gw-setaside");
            StockEverything(Town(game));
            global::SimWorld.Map.Map map = MapOf(game);
            GreatWorkProject work = game.GreatWork;
            ThingDef wood = DefDatabase<ThingDef>.GetNamed("WoodLog");
            Thing logs = ThingMaker.MakeThing(wood);
            logs.stackCount = 37;
            GenSpawn.Spawn(logs, new IntVec3(work.Site.x + 1, 0, work.Site.z + 1), map);
            int before = map.listerThings.ThingsOfDef(wood).Where(t => t.Spawned).Sum(t => t.stackCount);

            FinishStage(game);
            Assert.True(logs.Spawned, "the town's logs were destroyed with the site");
            Assert.Equal(37, logs.stackCount);
            IntVec3 at = logs.Position;
            Assert.False(at.x >= work.Site.x && at.x < work.Site.x + Monument.width
                && at.z >= work.Site.z && at.z < work.Site.z + Monument.height, "the logs were left under the stage");
            Assert.Equal(before, map.listerThings.ThingsOfDef(wood).Where(t => t.Spawned).Sum(t => t.stackCount));
        }

        [Fact]
        public void Idle_builders_give_hours_at_their_building_pace()
        {
            Game game = StartedTown("gw-idle");
            Assert.True(GreatWorkProject.SpareBuilderHours(MapOf(game)) >= 0f);
            global::SimWorld.Pawns.Pawn a = MapOf(game).mapPawns.AllPawnsSpawned.First(p => p.skills != null);
            Assert.True(GreatWorkProject.BuilderPace(a) > 0f);
            // The pace is the frames' own construction speed curve: a better builder is faster.
            var curve = global::SimWorld.Building.JobDriver_ConstructFinishFrame.WorkSpeedFactorFromConstructionLevel;
            Assert.True(curve.Evaluate(15) > curve.Evaluate(2));
        }

        private static ThingDef Wood => DefDatabase<ThingDef>.GetNamed("WoodLog");

        /// <summary>Strips the map's loose logs and sets the ledger's, so a test knows every log the town has.</summary>
        private static void LogsHeld(Game game, int count)
        {
            foreach (Thing t in MapOf(game).listerThings.ThingsOfDef(Wood).ToList()) t.Destroy();
            Town(game).SetStoreCount(Wood, count);
        }

        /// <summary>Raises a hearth on the map, so the town has winter firewood to keep.</summary>
        private static void Hearth(Game game)
        {
            global::SimWorld.Map.Map map = MapOf(game);
            ThingDef hearth = DefDatabase<ThingDef>.GetNamed("Campfire");
            IntVec3 near = map.mapPawns.AllPawnsSpawned.First(PawnUtility.IsColonist).Position;
            foreach (IntVec3 offset in GenRadial.RadialPattern)
            {
                IntVec3 c = near + offset;
                if (!GenGrid.InBounds(c, map) || !GenGrid.Standable(c, map) || GenGrid.GetEdifice(c, map) != null) continue;
                GenSpawn.Spawn(ThingMaker.MakeThing(hearth), c, map);
                return;
            }
        }

        /// <summary>The walls want wood. A town whose logs are only its winter firewood keeps them, and the work waits in
        /// plain words; with logs to spare it takes the spare and leaves the firewood.</summary>
        [Fact]
        public void The_levy_leaves_the_winter_firewood_and_takes_only_the_spare()
        {
            Game game = StartedTown("gw-firewood");
            StockEverything(Town(game));
            FinishStage(game);
            Hearth(game);
            global::SimWorld.Map.Map map = MapOf(game);
            GreatWorkProject work = game.GreatWork;
            GreatWorkStage walls = Monument.stages[work.Stage];
            int woodIndex = walls.materials.FindIndex(m => m.things.Contains(Wood));
            int keep = GreatWorkReserve.Keep(map, Wood);
            Assert.True(keep > 0, "a town with a hearth keeps firewood");
            // A cold hearth in summer still counts: winter comes back.
            Assert.True(GreatWorkReserve.ColdDaysBurn(map, Wood) > 0f);

            LogsHeld(game, keep);
            work.Tick(Find.TickManager.TicksGame, Town(game), map);
            Assert.Equal(GreatWorkWait.Reserve, work.Wait);
            Assert.Contains("wood", work.WaitingOn);
            Assert.Equal(0, work.Delivered(woodIndex));
            Assert.Equal(keep, Town(game).StoreCountOf(Wood));
            string line = GodViewSnapshot.Capture().GreatWork!.WaitingOn;
            Assert.StartsWith("Waiting for spare wood", line);
            Assert.Empty(PlayerTextTerms.Find(line));
            // The woodcutters fell for the work, on top of the firewood.
            Assert.True(global::SimWorld.Building.WoodStock.Target(map, Wood) >= keep + walls.materials[woodIndex].count);

            int spare = 50;
            LogsHeld(game, keep + spare);
            Assert.Contains("wood", work.Levy(walls, Town(game), map));
            Assert.Equal(spare, work.Delivered(woodIndex));
            Assert.Equal(keep, Town(game).StoreCountOf(Wood));
        }

        /// <summary>A stack lying out past the home area and outside any stockpile is not the town's to hand over yet.</summary>
        [Fact]
        public void The_levy_takes_nothing_from_outside_the_town()
        {
            Game game = StartedTown("gw-outside");
            StockEverything(Town(game));
            FinishStage(game);
            global::SimWorld.Map.Map map = MapOf(game);
            GreatWorkProject work = game.GreatWork;
            LogsHeld(game, 0);
            IntVec3 far = IntVec3.Invalid;
            foreach (IntVec3 c in map.AllCells)
            {
                if (!map.areaManager.Home[c] && map.zoneManager.ZoneAt(c) == null && GenGrid.Standable(c, map)) { far = c; break; }
            }
            Assert.True(far.IsValid);
            Thing logs = ThingMaker.MakeThing(Wood);
            logs.stackCount = 60;
            GenSpawn.Spawn(logs, far, map);

            work.Levy(Monument.stages[work.Stage], Town(game), map);
            Assert.True(logs.Spawned);
            Assert.Equal(60, logs.stackCount);
        }

        [Fact]
        public void Frost_stops_the_work_and_takes_nothing()
        {
            Game game = StartedTown("gw-frost");
            StockEverything(Town(game));
            GreatWorkProject work = game.GreatWork;
            MapOf(game).outdoorTemperature = -12f;
            int before = Town(game).StoreCountOf(Monument.stages[0].materials[0].things[0]);

            work.Tick(Find.TickManager.TicksGame, Town(game), MapOf(game));
            Assert.Equal(GreatWorkWait.Frost, work.Wait);
            Assert.Equal(0, work.Delivered(0));
            Assert.Equal(before, Town(game).StoreCountOf(Monument.stages[0].materials[0].things[0]));
            Assert.StartsWith("Paused", GodViewSnapshot.Capture().GreatWork!.WaitingOn);

            MapOf(game).outdoorTemperature = 15f;
            work.Tick(Find.TickManager.TicksGame, Town(game), MapOf(game));
            Assert.NotEqual(GreatWorkWait.Frost, work.Wait);
        }

        /// <summary>A hostile band's man loose on the land stops the work; the same man held prisoner does not. A
        /// captive keeps his own faction, so the work used to stand still with "War" for as long as he was held.</summary>
        [Fact]
        public void A_loose_enemy_stops_the_work_and_the_same_one_held_prisoner_does_not()
        {
            Game game = StartedTown("gw-prisoner");
            global::SimWorld.Map.Map map = MapOf(game);
            Faction player = Find.FactionManager.OfPlayer!;
            var enemies = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Red Tribe", "F_RedTribe");
            Find.FactionManager.Add(enemies);
            player.SetRelationDirect(enemies, FactionRelationKind.Hostile, -100);
            Pawn captive = NewHuman("Captive");
            captive.faction = enemies;
            IntVec3 cell = map.mapPawns.AllPawnsSpawned.First(PawnUtility.IsColonist).Position;
            GenSpawn.Spawn(captive, cell, map);
            Assert.Equal(GreatWorkWait.War, GreatWorkProject.HardTimes(Town(game), map, Find.TickManager.TicksGame));

            player.prisoners.Add(new Pawn_GuestTracker(captive) { guestStatus = GuestStatus.Prisoner });
            Assert.True(PawnUtility.IsPrisonerOfColony(captive));
            Assert.NotEqual(GreatWorkWait.War, GreatWorkProject.HardTimes(Town(game), map, Find.TickManager.TicksGame));
        }

        [Fact]
        public void Hunger_stops_the_work()
        {
            Game game = StartedTown("gw-hunger");
            Settlement town = Town(game);
            global::SimWorld.Map.Map map = MapOf(game);
            foreach (Thing t in map.listerThings.AllThings.Where(t => t.def.IsNutritionGivingIngestible && !(t is global::SimWorld.Pawns.Pawn)).ToList()) t.Destroy();
            foreach (ThingDef d in DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.IsNutritionGivingIngestible)) town.SetStoreCount(d, 0);
            if (global::SimWorld.AI.HuntingInitiative.NutritionAvailable(town, map) >= GreatWorkTuning.HungryNutritionPerPerson) return; // nothing left to strip
            Assert.Equal(GreatWorkWait.Hunger, GreatWorkProject.HardTimes(town, map, Find.TickManager.TicksGame));
        }

        [Fact]
        public void Finishing_it_cheers_the_town_and_offers_an_ending_the_recap_tells()
        {
            Game game = StartedTown("gw-finish");
            StockEverything(Town(game));
            int letters = Find.LetterStack.LettersListForReading.Count;
            for (int i = 0; i < Monument.stages.Count; i++) FinishStage(game);

            GreatWorkProject work = game.GreatWork;
            Assert.Equal(GreatWorkState.Finished, work.State);
            Assert.Single(MapOf(game).listerThings.ThingsOfDef(Monument.stages.Last().building!));
            Assert.True(Find.LetterStack.LettersListForReading.Count > letters);
            global::SimWorld.Pawns.Pawn someone = MapOf(game).mapPawns.AllPawnsSpawned.First(p => global::SimWorld.Pawns.PawnUtility.IsColonist(p) && p.needs?.mood != null);
            Assert.Equal(1, someone.needs.mood!.thoughts.memories.NumMemoriesOfDef(Monument.finishedThought!));

            GodViewSnapshot view = GodViewSnapshot.Capture();
            Assert.Equal(GreatWorkStatus.Finished, view.GreatWork!.Status);
            Assert.Equal(1f, view.GreatWork.Percent);
            Assert.True(view.Ending.Available);
            Assert.Equal(RecapEnding.GreatWork, view.Ending.Kind);

            Assert.Equal(GodCommandOutcome.Done, GodCommands.EndStory().Outcome);
            Assert.Equal(EndingKind.GreatWork, game.RunStory.Ending);
            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(RecapOutcome.Ended, recap.Outcome);
            Assert.Equal(RecapEnding.GreatWork, recap.Ending);
            Assert.Contains("raised the monument", recap.ClosingLine);
            Assert.Contains(recap.Highlights, h => h.Kind == RecapHighlightKind.GreatWork);
            Assert.Equal(RecapHighlightKind.End, recap.Highlights.Last().Kind);
        }

        [Fact]
        public void Declining_the_ending_keeps_the_game_going()
        {
            Game game = StartedTown("gw-decline");
            StockEverything(Town(game));
            for (int i = 0; i < Monument.stages.Count; i++) FinishStage(game);
            Run(game, RunStory.CheckIntervalTicks);
            Assert.False(game.RunStory.Ended);
            Assert.Equal(RecapOutcome.InProgress, GodViewSnapshot.Capture().Recap!.Outcome);
            Assert.Equal(EndingKind.GreatWork, RunEndings.Offer().Kind);
        }

        [Fact]
        public void A_work_in_progress_round_trips_through_a_save()
        {
            Game game = StartedTown("gw-save");
            StockEverything(Town(game));
            FinishStage(game);
            GreatWorkProject work = game.GreatWork;
            Assert.Equal("", work.Levy(Monument.stages[1], Town(game), MapOf(game)));
            work.AddHours(Monument, MapOf(game), 37f, Find.TickManager.TicksGame, Town(game));

            string xml = Scribe.SaveToString(work, "work");
            GreatWorkProject copy = Scribe.Load<GreatWorkProject>(xml, "work");
            Assert.Equal(xml, Scribe.SaveToString(copy, "work"));

            Game loaded = Scribe.Load<Game>(Scribe.SaveToString(game, "game"), "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Assert.Equal(GreatWorkState.Building, loaded.GreatWork.State);
            Assert.Equal(1, loaded.GreatWork.Stage);
            Assert.Equal(37f, loaded.GreatWork.HoursDone, 3);
            Assert.Equal(work.Delivered(0), loaded.GreatWork.Delivered(0));
            Assert.Equal(work.StartedTick, loaded.GreatWork.StartedTick);
        }

        [Fact]
        public void No_great_work_line_names_a_banned_term()
        {
            Game game = StartedTown("gw-text");
            var lines = new List<string>();
            GreatWorkView v = GodViewSnapshot.Capture().GreatWork!;
            lines.AddRange(new[] { v.Label, v.StartReason, v.StageLabel, v.WaitingOn });
            StockEverything(Town(game));
            for (int i = 0; i < Monument.stages.Count; i++) FinishStage(game);
            GodCommands.EndStory();
            GodViewSnapshot view = GodViewSnapshot.Capture();
            lines.AddRange(new[] { view.GreatWork!.StartReason, view.GreatWork.WaitingOn, view.Recap!.ClosingLine });
            lines.AddRange(view.Recap.Highlights.SelectMany(h => new[] { h.Title, h.Line }));
            lines.AddRange(Find.LetterStack.LettersListForReading.Select(l => l.label + " " + l.text));
            lines.AddRange(Monument.stages.Select(s => s.label));
            Assert.DoesNotContain(lines, t => PlayerTextTerms.Find(t ?? "").Count > 0);
        }
    }
}
