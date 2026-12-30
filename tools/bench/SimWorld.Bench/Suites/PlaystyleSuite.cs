using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// <b>A played game, played a particular way.</b> <c>--suite playstyle --style NAME</c> runs the arc run's world
    /// (TribalStart, <c>--band</c>, <c>--solo</c>, <c>--threats</c>) and puts a stand-in player on it who acts only
    /// through what the god view offers a host: the snapshot to read and <see cref="GodCommands"/> to act. It never
    /// reaches into a manager, so a style can do nothing a real player could not, and every refusal it meets is the
    /// one a player would read.
    ///
    /// <para/>The point is the record, not the score. Each run prints a timeline a person can read like a play
    /// session: what the player did and was told, every chronicle line and letter as the player sees it (its own
    /// text), era turns, raids and deaths, with a short status line every <c>--arc-every</c> days. A designer reads
    /// that to judge pacing, decisions, feedback and tension; <c>playstyle-result:</c> at the end pools across seeds.
    ///
    /// <para/>The styles are deliberately plain policies, not good play. Their randomness (the chaotic style's) runs on
    /// its own <see cref="RandomStream"/> seeded from the run seed, so it never draws from the simulation's stream.
    /// </summary>
    internal static class PlaystyleSuite
    {
        public static readonly string[] Styles = { "handsoff", "builder", "trader", "militarist", "rusher", "chaotic" };

        public static void Run(BenchOptions opt)
        {
            if (opt == null) throw new ArgumentNullException(nameof(opt));
            string style = opt.Style;
            if (!Styles.Contains(style)) throw new ArgumentException("--style must be one of " + string.Join(", ", Styles));
            int every = Math.Max(1, opt.ArcEvery);

            Report.Heading("Play style '" + style + "', seed " + opt.Seed.ToString(CultureInfo.InvariantCulture) + ", " + Report.Int(opt.Days) + " days");
            Bootstrap.ResetSim(opt.Seed);
            Ablation.Clear();
            int founded = Math.Min(opt.Band, SimWorld.World.SettlementTuning.FoundingBandRange.max);
            Game game = Game.NewGame(
                ScenarioDefOf.TribalStart.scenario,
                opt.Seed.ToString(CultureInfo.InvariantCulture),
                temperature: opt.Temperature,
                subdivisionOverride: 3,
                soloStart: opt.Solo,
                bandSize: founded,
                difficultyDef: opt.Threats ? null : ArcSuite.MediumWithoutThreats());
            SimWorld.World.Settlement? home = game.CivilizationTarget.Seat;
            if (home == null) throw new InvalidOperationException("playstyle: the new game founded no settlement");
            GodCommands.OpenSettlement(home.tile);

            var outlawsStandIn = new OutlawStandIn(opt.Outlaws);
            PeaceStandIn? peace = opt.PeaceGiven && opt.AcceptPeace ? new PeaceStandIn() : null;
            var player = new Player(style, opt.Seed, outlawsStandIn, opt.PeaceGiven);
            StoryReading? story = StoryReading.Enabled ? new StoryReading() : null;
            var raids = new RaidReading(game);
            var names = new NameReading();
            ResearchManager research = Find.ResearchManager;
            int day = 0;
            string lastEra = research.CurrentEra?.defName ?? "-";
            var eraDays = new List<(string Era, int Day)>();
            var seenLetters = new HashSet<string>();
            int lastTick = 0;
            int popPeak = 0;
            float moodMin = 1f, moodSum = 0f;
            int moodN = 0;
            float foodMin = float.MaxValue;
            int quietStreak = 0, quietLongest = 0;
            int lettersAll = 0, lettersChoice = 0, raidsSeen = 0;
            var monthly = new List<string>();
            var rosterYesterday = new Dictionary<int, Pawn>();
            int statisticalYesterday = -1;

            ExposureWatch? watch = opt.DeathDetail ? new ExposureWatch() : null;
            Console.WriteLine("t d0 start: " + home.name + ", band " + founded + ", era " + lastEra);
            SimWorld.Sim.TickProfiler.Enabled = opt.Profile;
            SimWorld.Sim.TickProfiler.Reset();
            int profiledFrom = 0;
            long benchDay = 0;
            for (day = 1; day <= opt.Days; day++)
            {
                for (int i = 0; i < GenDate.TicksPerDay; i++)
                {
                    game.TickManager.DoSingleTick();
                    if (watch == null) continue;
                    // Read-only, as on the arc: a run with --death-detail is the same run without it.
                    SimWorld.World.Settlement watched = game.CivilizationTarget.Seat ?? home;
                    int now = Find.TickManager.TicksGame;
                    if (now % ExposureWatch.Every == 0) watch.Sample(watched, now);
                    if (now % 2500 == 0) watch.SampleBabies(watched);
                }
                story?.Daily();
                foreach (string clash in names.Daily(game.CivilizationTarget.Seat ?? home, day)) Console.WriteLine(clash);
                benchDay = SimWorld.Sim.TickProfiler.Begin();
                raids.DayTick();

                long captured = SimWorld.Sim.TickProfiler.Begin();
                GodViewSnapshot snap = GodViewSnapshot.Capture(200);
                SimWorld.Sim.TickProfiler.End("bench/GodViewSnapshot.Capture", captured);
                SimWorld.World.Settlement current = game.CivilizationTarget.Seat ?? home;
                int eventsToday = 0;

                // Who joined or left the roster today, and how (backlog 104: year summaries short of the count).
                var rosterToday = new Dictionary<int, Pawn>();
                foreach (Pawn p in current.Citizens) rosterToday[p.thingIDNumber] = p;
                if (statisticalYesterday >= 0)
                {
                    foreach (KeyValuePair<int, Pawn> kv in rosterYesterday)
                    {
                        if (rosterToday.ContainsKey(kv.Key)) continue;
                        Pawn p = kv.Value;
                        Console.WriteLine("x d" + day + " roster left: " + p.Label + (p.Dead ? " dead " + p.health.CauseOfDeath.ToString() : " alive")
                            + " faction " + (p.Faction?.name ?? "none") + (p.Spawned ? " on map" : " off map"));
                    }
                    foreach (KeyValuePair<int, Pawn> kv in rosterToday)
                    {
                        if (rosterYesterday.ContainsKey(kv.Key)) continue;
                        Pawn p = kv.Value;
                        Console.WriteLine("x d" + day + " roster joined: " + p.Label + " age "
                            + p.ageTracker.AgeBiologicalYears.ToString(CultureInfo.InvariantCulture));
                    }
                    if (current.StatisticalPopulation != statisticalYesterday)
                    {
                        Console.WriteLine("x d" + day + " roster statistical: " + statisticalYesterday + " -> " + current.StatisticalPopulation);
                    }
                }
                rosterYesterday = rosterToday;
                statisticalYesterday = current.StatisticalPopulation;

                foreach (ChronicleLine line in snap.RecentHistory.Where(l => l.Tick > lastTick).OrderBy(l => l.Tick))
                {
                    Console.WriteLine("t d" + day + " " + line.Kind.ToString().ToLowerInvariant() + ": " + Flat(line.Text));
                    eventsToday++;
                }
                if (snap.RecentHistory.Count > 0) lastTick = Math.Max(lastTick, snap.RecentHistory.Max(l => l.Tick));

                foreach (LetterView letter in snap.Letters)
                {
                    if (!seenLetters.Add(letter.LetterID)) continue;
                    lettersAll++;
                    if (letter.IsChoice) lettersChoice++;
                    Console.WriteLine("t d" + day + " letter" + (letter.IsChoice ? " (choice)" : "") + ": " + Flat(letter.Label) + " | " + (opt.FullLetters ? Flat(letter.Text) : Clip(Flat(letter.Text), 220)));
                    eventsToday++;
                }

                if (raids.Count > raidsSeen)
                {
                    Console.WriteLine("t d" + day + " raid: " + raids.Line());
                    raidsSeen = raids.Count;
                }

                string era = research.CurrentEra?.defName ?? "-";
                if (era != lastEra)
                {
                    eraDays.Add((era, day));
                    Console.WriteLine("t d" + day + " ERA: " + lastEra + " -> " + era);
                    lastEra = era;
                    eventsToday++;
                }

                long acted = SimWorld.Sim.TickProfiler.Begin();
                string? dealt = outlawsStandIn.DayTick(day, snap);
                if (dealt != null)
                {
                    Console.WriteLine(dealt);
                    eventsToday++;
                }
                peace?.DayTick();
                eventsToday += player.Act(day, snap, current, raids.Count);
                SimWorld.Sim.TickProfiler.End("bench/player.Act", acted);

                SettlementSummary? s = snap.Settlements.FirstOrDefault(x => x.Tile == current.tile) ?? snap.Settlements.FirstOrDefault();
                int pop = s?.TotalPopulation ?? 0;
                float mood = s?.MeanMood ?? 0f;
                float food = ArcSuite.StoresNutrition(current);
                popPeak = Math.Max(popPeak, pop);
                if (pop > 0)
                {
                    moodMin = Math.Min(moodMin, mood);
                    moodSum += mood;
                    moodN++;
                    foodMin = Math.Min(foodMin, food);
                }
                quietStreak = eventsToday == 0 ? quietStreak + 1 : 0;
                quietLongest = Math.Max(quietLongest, quietStreak);

                // A citizen going hungry with food in the stores is a story the player would want explained, and the
                // run log is the only place a headless run can show it. One line a day per starving citizen.
                if (current.InteriorMap is Map.Map interior)
                {
                    foreach (Pawn p in interior.mapPawns.AllPawnsSpawned)
                    {
                        if (p.Faction != current.faction || p.needs?.food == null || !p.needs.food.Starving) continue;
                        Console.WriteLine("x d" + day + " starving: " + p.Label
                            + (p.Downed ? " downed" : " on foot")
                            + " job " + (p.jobs?.curJob?.def.defName ?? "-")
                            + " at " + p.Position
                            + " hediffs " + string.Join(",", p.health.hediffSet.hediffs.Select(h => h.def.defName).Distinct())
                            + " stores " + food.ToString("0", CultureInfo.InvariantCulture)
                            + " " + StarvingDetail(p, interior));
                    }
                    // Heat and cold that have started to hurt (backlog 107 and 94): who, how far along, the air they
                    // stand in against the outdoors, whether there is a roof over them and what they are doing.
                    foreach (Pawn p in interior.mapPawns.AllPawnsSpawned)
                    {
                        // People only: a blind reader took a cold chicken for a child freezing (round 4, builder-101 d161).
                        if (p.Faction != current.faction || p.Dead || !p.RaceProps.Humanlike) continue;
                        foreach (Hediff h in p.health.hediffSet.hediffs)
                        {
                            if (h.def != Health.TemperatureDefOf.Heatstroke && h.def != Health.TemperatureDefOf.Hypothermia) continue;
                            if (h.CurStageIndex < (int)Health.TemperatureInjuryStage.Minor) continue;
                            Console.WriteLine("x d" + day + " " + h.def.defName.ToLowerInvariant() + ": " + p.Label
                                + " age " + p.ageTracker.AgeBiologicalYears.ToString(CultureInfo.InvariantCulture)
                                + " sev " + h.Severity.ToString("0.00", CultureInfo.InvariantCulture)
                                + " air " + Health.TemperatureInjuryUtility.AmbientTemperature(p).ToString("0", CultureInfo.InvariantCulture)
                                + " outdoor " + interior.outdoorTemperature.ToString("0", CultureInfo.InvariantCulture)
                                + (interior.roofGrid.Roofed(p.Position) ? " roofed" : " open")
                                + (p.Downed ? " downed" : "")
                                + " job " + (p.jobs?.curJob?.def.defName ?? "-")
                                + (p.InMentalState ? " mind " + p.MentalStateDef?.defName : "")
                                + (h.def == Health.TemperatureDefOf.Hypothermia && p.ageTracker.AgeBiologicalYears < 13 ? KeeperDetail(p, interior) : ""));
                        }
                    }
                }

                if (day % every == 0 || day == opt.Days || pop == 0)
                {
                    EraOutlook eo = snap.Era;
                    string line = "s d" + day + " pop " + pop + " mood " + mood.ToString("0.00", CultureInfo.InvariantCulture)
                        + " food " + food.ToString("0", CultureInfo.InvariantCulture)
                        + " wealth " + game.CivilizationTarget.PlayerWealthForStoryteller.ToString("0", CultureInfo.InvariantCulture)
                        + " era " + era + " " + (eo.Progress * 100f).ToString("0", CultureInfo.InvariantCulture) + "%"
                        + " conditions " + (eo.ConditionsMet ? "met" : string.Join("/", eo.Conditions.Where(c => !c.IsMet).Select(c => Flat(c.Text))))
                        + " researching " + (snap.Research.CurrentProjectDefName ?? "-")
                        + " edicts [" + string.Join(",", snap.Edicts.Where(e => e.IsActive).Select(e => e.DefName)) + "]"
                        + " deaths " + Find.Storyteller.deaths.Total
                        + " war " + snap.Civilizations.Count(c => c.AtWar) + "/" + snap.Civilizations.Count
                        + " silver " + current.StoreCountOf(SimWorld.Economy.EconomyThingDefOf.Silver).ToString(CultureInfo.InvariantCulture);
                    Console.WriteLine(line);
                    if (watch != null) Console.WriteLine(watch.CensusLine());
                    Console.WriteLine("  " + HousingLine(current));
                    monthly.Add(line);
                    SimWorld.Sim.TickProfiler.End("bench/day", benchDay);
                    benchDay = 0;
                    if (opt.Profile) ProfileReading.Print(day - profiledFrom, game, current);
                    profiledFrom = day;
                }
                SimWorld.Sim.TickProfiler.End("bench/day", benchDay);
                // --save-at, as the arc does: the game at the end of that day, for --suite resume (a late-game profile from
                // a save, backlog 120). Saving reads the game and changes nothing in it.
                if (opt.SaveAtDay > 0 && day == opt.SaveAtDay && opt.SavePath != null)
                {
                    Scribe.SaveToFile(game, "game", opt.SavePath);
                    Console.WriteLine("saved day " + day + " to " + opt.SavePath);
                }
                if (pop == 0)
                {
                    Console.WriteLine("t d" + day + " EXTINCT: the settlement is gone.");
                    break;
                }
            }

            Console.WriteLine();
            Console.WriteLine(player.Summary());
            Console.WriteLine(raids.Summary());
            var parts = new List<string>
            {
                "style=" + style,
                "seed=" + opt.Seed.ToString(CultureInfo.InvariantCulture),
                "day=" + Math.Min(day, opt.Days).ToString(CultureInfo.InvariantCulture),
                "popPeak=" + popPeak.ToString(CultureInfo.InvariantCulture),
                "moodMin=" + (moodN == 0 ? 0f : moodMin).ToString("0.000", CultureInfo.InvariantCulture),
                "moodMean=" + (moodN == 0 ? 0f : moodSum / moodN).ToString("0.000", CultureInfo.InvariantCulture),
                "foodStoresMin=" + (foodMin == float.MaxValue ? 0f : foodMin).ToString("0", CultureInfo.InvariantCulture),
                "deaths=" + Find.Storyteller.deaths.Total.ToString(CultureInfo.InvariantCulture),
                "raids=" + raids.Count.ToString(CultureInfo.InvariantCulture),
                "raidDeaths=" + raids.DeathsAfterRaids.ToString(CultureInfo.InvariantCulture),
                "letters=" + lettersAll.ToString(CultureInfo.InvariantCulture),
                "choiceLetters=" + lettersChoice.ToString(CultureInfo.InvariantCulture),
                "commands=" + player.Commands.ToString(CultureInfo.InvariantCulture),
                "refused=" + player.Refusals.ToString(CultureInfo.InvariantCulture),
                "quietLongest=" + quietLongest.ToString(CultureInfo.InvariantCulture),
                "moments=" + game.Storyteller.Moments.Count.ToString(CultureInfo.InvariantCulture),
                "era=" + lastEra,
                "peace.offered=" + Find.Storyteller.raidAftermath.Peace.Offered.ToString(CultureInfo.InvariantCulture),
                "peace.taken=" + Find.Storyteller.raidAftermath.Peace.Taken.ToString(CultureInfo.InvariantCulture),
                "peace.refused=" + Find.Storyteller.raidAftermath.Peace.Refused.ToString(CultureInfo.InvariantCulture),
                "peace.conflictsAtEnd=" + Find.Storyteller.raidAftermath.Peace.Wars.Count.ToString(CultureInfo.InvariantCulture),
                "outlaw.watchTurnedBack=" + Find.Storyteller.raidAftermath.Watch.TimesTurnedBack.ToString(CultureInfo.InvariantCulture),
                "outlaw.robberies=" + raids.Robberies.ToString(CultureInfo.InvariantCulture),
                "outlaw.raids=" + raids.OutlawRaids.ToString(CultureInfo.InvariantCulture),
                "outlaw.raidDeaths=" + raids.OutlawRaidDeaths.ToString(CultureInfo.InvariantCulture),
                "outlaw.largest=" + raids.OutlawLargest.ToString(CultureInfo.InvariantCulture),
            };
            if (opt.Outlaws != "none") parts.AddRange(outlawsStandIn.Tokens());
            parts.Add(names.ResultPairs());
            foreach ((string era, int d) in eraDays) parts.Add("eraDay." + era + "=" + d.ToString(CultureInfo.InvariantCulture));
            Console.WriteLine("playstyle-result: " + string.Join(" ", parts));
            if (story != null) StoryReading.Recap();
        }

        /// <summary>What the "under their own roof" share rests on, for a status line: households, the houses standing
        /// and going up (each as its plan, finished or not, and its household's members against its beds), and the
        /// dormitory's beds against the people no house sleeps. A run that stalls on housing is read from this.</summary>
        private static string HousingLine(SimWorld.World.Settlement town)
        {
            Map.Map? map = town.InteriorMap;
            if (map == null) return "housing: (no map)";
            IReadOnlyList<SimWorld.Building.Dwelling> dwellings = SimWorld.Building.DwellingUtility.DwellingsOn(map);
            SortedDictionary<int, int> households = SimWorld.Building.DwellingUtility.Households(town);
            int citizens = town.Citizens.Count;
            int housed = SimWorld.Building.DwellingUtility.HousedCitizens(town, map);
            int dormBeds = map.listerThings.ThingsOfDef(SimWorld.Building.ConstructionThingDefOf.Bed).Count(b => !SimWorld.Building.DwellingUtility.IsDwellingBed(b));
            var sizes = households.Values.GroupBy(v => v).OrderBy(g => g.Key).Select(g => g.Key + "x" + g.Count());
            var houses = dwellings.Select(d =>
            {
                households.TryGetValue(d.householdId, out int members);
                return d.def.defName.Replace("House_", "", StringComparison.Ordinal)
                    + (d.IsComplete(map) ? "" : d.IsHabitable(map) ? "~" : "?")
                    + (d.beingDemolished ? "-" : "")
                    + ":" + members + "/" + d.Beds(map).Count;
            });
            var unfinished = dwellings.Where(d => !d.beingDemolished && !d.IsComplete(map)).Select(d => PartsLine(map, d));
            return "housing: housed " + housed + "/" + citizens + ", households " + households.Count + " [sizes " + string.Join(" ", sizes) + "]"
                + ", going up " + SimWorld.Building.DwellingUtility.CountUnderway(map) + ", dorm beds " + dormBeds
                + ", houses [" + string.Join(" ", houses) + "]"
                + (unfinished.Any() ? "; unfinished " + string.Join(" | ", unfinished) : "")
                + "; " + WoodLine(town, map) + "; " + IrrigationLine(town, map) + "; " + JobsLine(town, map);
        }

        /// <summary>The town's irrigation: channels finished (of them clear of silt) and being dug, cells of irrigated
        /// ground, and the food field against what it wants and how short of ground the map leaves it.</summary>
        private static string IrrigationLine(SimWorld.World.Settlement town, Map.Map map)
        {
            var (channels, clear, underway, cells) = SimWorld.Farming.IrrigationWorks.Census(map);
            int wanted = SimWorld.Building.FarmingInitiative.FieldCellsWantedFor(town, map);
            int field = SimWorld.Building.FarmingInitiative.FieldOf(map)?.CellCount ?? 0;
            return "irrigation: channels " + channels + " (clear " + clear + ", digging " + underway + "), irrigated cells " + cells
                + ", food field " + field + " of " + wanted + ", short of ground " + Math.Max(0, SimWorld.Farming.IrrigationWorks.GroundShortfall(map, wanted));
        }

        /// <summary>The town's logs: on the map, in the ledger, what it wants held (its sites' lack, its fires' want and
        /// a season's burn), and the trees left to fell.</summary>
        private static string WoodLine(SimWorld.World.Settlement town, Map.Map map)
        {
            ThingDef wood = SimWorld.Crafting.StuffDefOf.WoodLog;
            int onMap = map.listerThings.ThingsOfDef(wood).Where(t => t.Spawned).Sum(t => t.stackCount);
            int trees = map.listerThings.ThingsInGroup(Map.ThingRequestGroup.Plant)
                .Count(t => t.def.plant != null && t.def.plant.IsTree && ReferenceEquals(t.def.plant.harvestedThingDef, wood));
            ThingDef bed = SimWorld.Building.ConstructionThingDefOf.Bed;
            var stuffs = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => SimWorld.Crafting.GenStuff.CanMake(d, bed))
                .Select(d => (d.defName, Map: map.listerThings.ThingsOfDef(d).Where(t => t.Spawned).Sum(t => t.stackCount), Ledger: town.StoreCountOf(d)))
                .Where(s => s.Map + s.Ledger > 0)
                .Select(s => s.defName + " " + s.Map + "+" + s.Ledger);
            var bedStuff = map.listerThings.ThingsOfDef(bed).GroupBy(b => b.Stuff?.defName ?? "-").Select(g => g.Key + "x" + g.Count());
            int farm = map.zoneManager.AllZones.OfType<SimWorld.Building.Zone_Growing>()
                .Where(z => z.plantDefToGrow?.plant?.IsTree == true).Sum(z => z.CellCount);
            SimWorld.Farming.CropDemandDef? treeDemand = DefDatabase<SimWorld.Farming.CropDemandDef>.GetNamedSilentFail("TreesForWood");
            string farmWhy = "";
            if (treeDemand != null)
            {
                ThingDef crop = treeDemand.crop;
                int bestPlants = map.mapPawns.AllPawnsSpawned.Where(p => p.RaceProps.Humanlike && p.Faction == town.faction)
                    .Select(p => p.skills?.GetSkill(SimWorld.Work.SkillDefOf.Plants)?.Level ?? 0).DefaultIfEmpty(0).Max();
                int sowable = map.AllCells.Count(c => SimWorld.Building.FarmingInitiative.CanSowIn(map, c, crop));
                int farmable = map.AllCells.Count(c => SimWorld.Building.FarmingInitiative.CanSowIn(map, c, crop)
                    && treeDemand.Worker.AllowsCell(map, c)
                    && (map.settlementCompound == null || !map.settlementCompound.Reserves(Map.CellRect.SingleCell(c))));
                int foodField = SimWorld.Building.FarmingInitiative.FieldOf(map)?.CellCount ?? 0;
                Map.IntVec3? band = SimWorld.Building.SettlementReach.BandCell(map);
                float regrown = band == null ? 0f : SimWorld.Building.WildPlantSpawner.TreesRegrownPerDayNear(map, band.Value);
                farmWhy = " (wanted " + treeDemand.Worker.CellsWanted(map, town) + ", wood/day "
                    + SimWorld.Farming.CropDemandWorker_Wood.WoodWantedPerDay(map, wood).ToString("0.0", CultureInfo.InvariantCulture)
                    + ", regrown trees/day " + regrown.ToString("0.00", CultureInfo.InvariantCulture)
                    + ", best Plants " + bestPlants + " of " + crop.plant!.sowMinSkill + ", sowable cells " + sowable + ", farm may take " + farmable + ", food field " + foodField + ")";
            }
            return "bed stuffs held [" + string.Join(", ", stuffs) + "], beds by stuff [" + string.Join(" ", bedStuff) + "], tree farm " + farm + farmWhy
                + "; wood map " + onMap + " ledger " + town.StoreCountOf(wood)
                + " target " + SimWorld.Building.WoodStock.Target(map, wood)
                + " (sites " + SimWorld.Building.WoodStock.SitesLack(map, wood)
                + ", fuel " + SimWorld.Building.WorkGiver_ConstructChopWood.FuelWanted(map, wood)
                + ", burn/day " + SimWorld.Building.WoodStock.DailyBurn(map, wood).ToString("0.0", CultureInfo.InvariantCulture)
                + "), trees " + trees;
        }

        /// <summary>What the town's citizens on the map are doing right now, by job.</summary>
        private static string JobsLine(SimWorld.World.Settlement town, Map.Map map)
        {
            var jobs = map.mapPawns.AllPawnsSpawned.Where(p => p.Faction == town.faction)
                .GroupBy(p => p.jobs?.curJob?.def.defName ?? "-").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => g.Key + "x" + g.Count());
            return "jobs " + string.Join(" ", jobs);
        }

        /// <summary>One unfinished house's parts, by kind: built, framed (with the share of work done and whether its
        /// materials are in), planned as a blueprint, or with nothing at all on the cell, and what else stands there.</summary>
        private static string PartsLine(Map.Map map, SimWorld.Building.Dwelling d)
        {
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var notes = new List<string>();
            foreach ((SimWorld.Building.DwellingPartKind kind, Map.IntVec3 cell, Map.Rot4 _) in d.Parts)
            {
                string state;
                if (SimWorld.Building.Dwelling.IsBuilt(map, kind, cell)) state = "built";
                else
                {
                    IReadOnlyList<Things.Thing> here = map.thingGrid.ThingsListAt(cell);
                    var frame = here.OfType<SimWorld.Building.Frame>().FirstOrDefault();
                    var bp = here.OfType<SimWorld.Building.Blueprint>().FirstOrDefault();
                    if (frame != null)
                    {
                        state = "frame";
                        if (notes.Count < 3)
                        {
                            notes.Add(kind + "@" + cell + " frame " + frame.EntityToBuild.defName + "/" + (frame.Stuff?.defName ?? "-")
                                + " " + (frame.PercentComplete * 100f).ToString("0", CultureInfo.InvariantCulture) + "% mats " + (frame.MaterialsFullySatisfied() ? "in" : "short"));
                        }
                    }
                    else if (bp != null) state = "bp";
                    else state = "none";
                    if (state != "frame" && notes.Count < 3)
                    {
                        notes.Add(kind + "@" + cell + " " + state + " " + (bp != null ? bp.EntityToBuild.defName + "/" + (bp.stuffToUse?.defName ?? "-") : "")
                            + " on [" + string.Join(",", here.Where(t => !(t is SimWorld.Building.Blueprint)).Select(t => t.def.defName)) + "]");
                    }
                }
                string key = kind.ToString().Substring(0, 1) + "." + state;
                counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;
            }
            return d.def.defName.Replace("House_", "", StringComparison.Ordinal) + "#" + d.id + " "
                + string.Join(" ", counts.Select(kv => kv.Key + "=" + kv.Value)) + " {" + string.Join("; ", notes) + "}";
        }

        internal static string Flat(string? s) => (s ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();

        /// <summary>Why a starving citizen has not eaten: their age and life stage, the food lying on their map, how
        /// much of it they could walk to and claim, and what the food-finder would hand them right now. Bench-only
        /// diagnosis for backlog items 98 and 106 (starving beside full stores).</summary>
        /// <summary>For a cold child (backlog 94/122): how warm being kept close makes it, its bed, and each parent
        /// or household member on the map: on foot or down, hungry or fed, the cold insulation they wear, what they
        /// are doing and how far away they are.</summary>
        private static string KeeperDetail(Pawn child, Map.Map map)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(" kept ").Append(AI.KeptCloseUtility.WarmthFromKeeper(child).ToString("0", CultureInfo.InvariantCulture));
            sb.Append(" bed ").Append(AI.RestUtility.CurrentBed(child) != null ? "yes" : "no");
            sb.Append(" kin [");
            bool first = true;
            foreach (Pawn k in map.mapPawns.AllPawnsSpawned)
            {
                if (ReferenceEquals(k, child) || k.Dead || k.ageTracker == null || k.ageTracker.AgeBiologicalYears < AI.KeptCloseUtility.KeeperMinAgeYears) continue;
                if (!AI.KeptCloseUtility.IsKin(k, child)) continue;
                if (!first) sb.Append("; ");
                first = false;
                sb.Append(k.Label)
                    .Append(k.Downed ? " down" : "")
                    .Append(' ').Append(k.needs?.food?.CurCategory.ToString() ?? "-")
                    .Append(" ins ").Append(AI.KeptCloseUtility.WornColdInsulation(k).ToString("0", CultureInfo.InvariantCulture))
                    .Append(' ').Append(k.jobs?.curJob?.def.defName ?? "-")
                    .Append(" dist ").Append(((int)(k.Position - child.Position).LengthHorizontal).ToString(CultureInfo.InvariantCulture));
            }
            return sb.Append(']').ToString();
        }

        private static string StarvingDetail(Pawn p, Map.Map map)
        {
            float onMap = 0f, reachable = 0f;
            int items = 0, reserved = 0;
            IReadOnlyList<Things.Thing> all = map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.Item);
            for (int i = 0; i < all.Count; i++)
            {
                Things.Thing t = all[i];
                if (!t.def.IsNutritionGivingIngestible) continue;
                float n = t.def.ingestible!.nutrition * t.stackCount;
                onMap += n;
                items++;
                if (!map.reservationManager.CanReserve(p, t)) { reserved++; continue; }
                if (AI.Reachability.CanReach(p, t, AI.PathEndMode.OnCell)) reachable += n;
            }
            string give = "-";
            try { give = new AI.JobGiver_GetFood().TryIssueJobPackage(p).Job?.def.defName ?? "none"; }
            catch (Exception e) { give = "threw " + e.GetType().Name; }
            return "age " + (p.ageTracker?.AgeBiologicalYearsFloat ?? 0f).ToString("0.0", CultureInfo.InvariantCulture)
                + " stage " + (p.ageTracker?.CurLifeStage?.defName ?? "?")
                + " mapfood " + onMap.ToString("0", CultureInfo.InvariantCulture) + "/" + items + " items"
                + " reachable " + reachable.ToString("0", CultureInfo.InvariantCulture)
                + " reserved " + reserved
                + " getfood " + give;
        }

        private static string Clip(string s, int n) => s.Length <= n ? s : s.Substring(0, n) + "…";

        /// <summary>One stand-in player. Each style reads the snapshot and calls god commands, and nothing else.</summary>
        private sealed class Player
        {
            private readonly string style;
            private readonly RandomStream rng;
            private readonly Dictionary<string, int> outcomes = new Dictionary<string, int>();
            private readonly HashSet<string> answered = new HashSet<string>();
            private int raidsActedOn;
            private int lastStrikeDay = -999;

            public int Commands { get; private set; }
            public int Refusals { get; private set; }

            private readonly OutlawStandIn outlaws;
            private readonly bool peaceGiven;

            public Player(string style, int seed, OutlawStandIn outlaws, bool peaceGiven)
            {
                this.style = style;
                rng = new RandomStream(seed * 7919 + 17);
                this.outlaws = outlaws;
                this.peaceGiven = peaceGiven;
            }

            /// <summary>Acts once for the day; returns how many things it did that a player would notice.</summary>
            public int Act(int day, GodViewSnapshot snap, SimWorld.World.Settlement seat, int raidCount)
            {
                if (style == "handsoff") return 0;
                int acted = 0;
                acted += Letters(day, snap);
                acted += EraPath(day, snap);
                acted += Research(day, snap);
                acted += Edicts(day, snap, raidCount);
                acted += Diplomacy(day, snap);
                acted += Trade(day, snap);
                acted += Hands(day, snap, seat);
                if (style == "chaotic" && day % 30 == 0)
                {
                    StorytellerView st = snap.Storyteller;
                    if (st.Storytellers.Count > 0)
                    {
                        acted += Do(day, "storyteller", () => GodCommands.SetStoryteller(st.Storytellers[rng.Range(0, st.Storytellers.Count)].DefName));
                    }
                    if (st.Difficulties.Count > 0)
                    {
                        acted += Do(day, "difficulty", () => GodCommands.SetDifficulty(st.Difficulties[rng.Range(0, st.Difficulties.Count)].DefName));
                    }
                }
                raidsActedOn = raidCount;
                return acted;
            }

            private int Letters(int day, GodViewSnapshot snap)
            {
                int acted = 0;
                foreach (PendingLetterView letter in snap.PendingLetters)
                {
                    if (letter.Choices.Count == 0 || answered.Contains(letter.LetterID)) continue;
                    bool tribute = letter.Quest != null && letter.Quest.SilverAsked > 0;
                    int accept = letter.Choices.ToList().FindIndex(c => IsAccept(c.Label));
                    int decline = letter.Choices.ToList().FindIndex(c => !IsAccept(c.Label));
                    int pick;
                    // --peace: the stand-in answers envoys (or lets them lapse); the style does not answer them too.
                    if (peaceGiven && letter.Label.StartsWith("Envoys from", StringComparison.Ordinal)) continue;
                    if (outlaws.InEffect && letter.Label.StartsWith("Outlaws on the roads", StringComparison.Ordinal))
                    {
                        // --outlaws: the band is paid quiet or the watch is out, so no posse rides after it as well.
                        pick = decline;
                    }
                    else if (style != "chaotic" && letter.Label.StartsWith("Call to arms:", StringComparison.Ordinal))
                    {
                        // An ally's call (AllianceObligation): the militarist and the builder send fighters, the trader
                        // and the rusher pay in their place; anyone who can do neither refuses.
                        var labels = letter.Choices.Select(x => x.Label).ToList();
                        int send = labels.FindIndex(l => l.StartsWith("Send", StringComparison.Ordinal));
                        int pay = labels.FindIndex(l => l.StartsWith("Pay", StringComparison.Ordinal));
                        bool fights = style == "militarist" || style == "builder";
                        pick = fights ? (send >= 0 ? send : pay) : (pay >= 0 ? pay : send);
                        if (pick < 0) pick = labels.Count - 1;
                    }
                    else if (style != "chaotic" && letter.Quest?.DaysOfFoodWithThem is int withThem)
                    {
                        // Refugees at the gate (backlog 123): a player reads what the offer says they cost in days of
                        // food and takes them in only if the stores would still hold the larder a town wants in hand.
                        // Every played style used to take everyone in, so a builder town at empty stores grew from 54
                        // to 74 on seed 99 and never put by the surplus the next age asks for.
                        pick = withThem >= SimWorld.Economy.TownIntake.WelcomeDays ? accept : decline;
                    }
                    else switch (style)
                    {
                        case "chaotic":
                            pick = rng.Range(0, letter.Choices.Count);
                            break;
                        case "militarist":
                            // Pays nobody; takes every fight or job that is offered.
                            pick = tribute ? decline : accept;
                            break;
                        default:
                            pick = accept;
                            if (tribute && letter.Quest!.CanPayNow == false && style == "rusher") pick = decline;
                            break;
                    }
                    if (pick < 0) continue;
                    answered.Add(letter.LetterID);
                    PendingLetterChoiceView c = letter.Choices[pick];
                    acted += Do(day, "letter '" + Flat(letter.Label) + "' -> " + Flat(c.Label)
                        + (letter.Quest != null ? " [asks: " + Flat(letter.Quest.Asks) + "; reward: " + Flat(letter.Quest.Reward) + "; if refused: " + Flat(letter.Quest.IfRefused) + "]" : ""),
                        () => GodCommands.ResolveLetterChoice(letter.LetterID, c.Index));
                }
                return acted;
            }

            /// <summary>Whether <paramref name="text"/> names <paramref name="label"/> as a whole word or phrase.</summary>
            private static bool Names(string text, string label) =>
                label.Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(text,
                    @"\b" + System.Text.RegularExpressions.Regex.Escape(label) + @"\b",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

            private static bool IsAccept(string label)
            {
                string l = label.ToLowerInvariant();
                return l.Contains("accept") || l.Contains("pay") || l.Contains("agree") || l.Contains("yes") || l.Contains("take") || l.Contains("welcome");
            }

            private int EraPath(int day, GodViewSnapshot snap)
            {
                EraPathView? path = snap.Era.Path;
                if (path == null || !path.AwaitingChoice) return 0;
                List<EraPathOption> can = path.Options.Where(o => o.CanChoose).ToList();
                if (can.Count == 0) return 0;
                string[] words = style switch
                {
                    "builder" => new[] { "build", "construct", "house", "home", "comfort" },
                    "trader" => new[] { "trade", "silver", "merchant", "caravan", "goodwill" },
                    "militarist" => new[] { "fight", "war", "defen", "arms", "raid", "shoot" },
                    "rusher" => new[] { "research", "learn", "study", "knowledge", "scholar" },
                    _ => Array.Empty<string>(),
                };
                EraPathOption pick = style == "chaotic"
                    ? can[rng.Range(0, can.Count)]
                    : can.OrderByDescending(o => words.Count(w => (o.Description + " " + string.Join(" ", o.Effects)).ToLowerInvariant().Contains(w))).ThenBy(o => o.IsDefault ? 1 : 0).First();
                if (pick.IsCurrent && style != "chaotic") return 0;
                return Do(day, "era path -> " + pick.DefName + " (" + Flat(pick.Label) + ": " + string.Join("; ", pick.Effects.Select(Flat)) + ")",
                    () => GodCommands.ChooseEraPath(pick.DefName));
            }

            private int Research(int day, GodViewSnapshot snap)
            {
                ResearchOverview r = snap.Research;
                List<ResearchProjectOption> open = r.Projects.Where(p => p.CanStartNow && !p.IsFinished && !p.IsCurrent).ToList();
                if (open.Count == 0) return 0;
                if (style != "chaotic" && day % 5 == 0)
                {
                    // A player who reads the age's condition does what it names: when a condition waits on research
                    // ("no house can be raised yet: the first plan waits on Windbreak shelters research, which comes
                    // after Woodworking"), they set the study it names, the cheapest one that can start now. Without
                    // this the played styles kept studying whatever was suggested while the age waited on something
                    // else, and a town left alone out-paced every played one (soak 2026-12-12).
                    string blockers = string.Join(" ", snap.Era.Conditions.Where(c => !c.IsMet && c.Blocker != null).Select(c => c.Blocker));
                    if (blockers.Length > 0)
                    {
                        ResearchProjectOption? cur = r.Projects.FirstOrDefault(p => p.IsCurrent);
                        bool curNamed = cur != null && Names(blockers, cur.Label);
                        ResearchProjectOption? named = open
                            .Where(p => Names(blockers, p.Label))
                            .OrderBy(p => p.Cost).FirstOrDefault();
                        if (!curNamed && named != null)
                        {
                            return Do(day, "research -> " + named.DefName + " (the age waits on it)", () => GodCommands.SetResearchProject(named.DefName));
                        }
                    }
                }
                if (style == "rusher" && (r.AwaitingResearchPick || day % 5 == 0))
                {
                    // Cheapest open project that gates the next era first, then the cheapest of all.
                    HashSet<string> gates = new HashSet<string>(snap.Era.MissingGates.Select(g => g.DefName));
                    ResearchProjectOption best = open.OrderByDescending(p => gates.Contains(p.DefName)).ThenBy(p => p.Cost).First();
                    ResearchProjectOption? cur = r.Projects.FirstOrDefault(p => p.IsCurrent);
                    if (cur != null && gates.Contains(cur.DefName)) return 0;
                    return Do(day, "research -> " + best.DefName + (gates.Contains(best.DefName) ? " (era gate)" : ""), () => GodCommands.SetResearchProject(best.DefName));
                }
                if (style == "chaotic" && day % 3 == 0)
                {
                    ResearchProjectOption any = open[rng.Range(0, open.Count)];
                    return Do(day, "research -> " + any.DefName, () => GodCommands.SetResearchProject(any.DefName));
                }
                if (r.AwaitingResearchPick && r.SuggestedProjectDefName != null && style != "chaotic")
                {
                    string pick = r.SuggestedProjectDefName;
                    return Do(day, "research -> " + pick + " (the suggestion)", () => GodCommands.SetResearchProject(pick));
                }
                return 0;
            }

            private static readonly Dictionary<string, string[]> Preferred = new Dictionary<string, string[]>
            {
                ["builder"] = new[] { "GreatWorksMandate", "PublicHealthAct", "FactoryActs", "FourDayWeek", "GuildApprenticeship" },
                ["trader"] = new[] { "GuildApprenticeship", "PublicHealthAct", "FactoryActs", "UniversityCharter" },
                ["militarist"] = new[] { "IronDiscipline", "IndustrialMobilization", "GreatWorksMandate", "BroadcastPropaganda" },
                ["rusher"] = new[] { "PatronageOfLearning", "UniversityCharter", "MassHigherEducation", "NeuralTutoring", "GuildApprenticeship" },
            };

            private int Edicts(int day, GodViewSnapshot snap, int raidCount)
            {
                List<EdictOption> available = snap.Edicts.Where(e => e.Availability == EdictAvailability.Available).ToList();
                if (style == "chaotic")
                {
                    if (day % 2 != 0) return 0;
                    int acted = 0;
                    List<EdictOption> active = snap.Edicts.Where(e => e.IsActive).ToList();
                    if (active.Count > 0 && rng.Bool)
                    {
                        EdictOption off = active[rng.Range(0, active.Count)];
                        acted += Do(day, "rescind " + off.DefName, () => GodCommands.RescindEdict(off.DefName));
                    }
                    List<EdictOption> any = snap.Edicts.Where(e => !e.IsActive).ToList();
                    if (any.Count > 0)
                    {
                        EdictOption on = any[rng.Range(0, any.Count)];
                        acted += Do(day, "issue " + on.DefName, () => GodCommands.IssueEdict(on.DefName));
                    }
                    return acted;
                }

                // Bursts the style reaches for when its moment comes.
                if (style == "militarist" && raidCount > raidsActedOn)
                {
                    EdictOption? arms = available.FirstOrDefault(e => e.DefName == "TakeUpArms");
                    if (arms != null) return Do(day, "issue TakeUpArms (raid)", () => GodCommands.IssueEdict("TakeUpArms"));
                }
                if (style == "builder" && day % 15 == 0)
                {
                    EdictOption? roofs = available.FirstOrDefault(e => e.DefName == "RaiseTheRoofs");
                    if (roofs != null) return Do(day, "issue RaiseTheRoofs", () => GodCommands.IssueEdict("RaiseTheRoofs"));
                }
                if ((style == "builder" || style == "trader") && day % 60 == 30)
                {
                    EdictOption? feast = available.FirstOrDefault(e => e.DefName == "HarvestFeast");
                    if (feast != null) return Do(day, "issue HarvestFeast", () => GodCommands.IssueEdict("HarvestFeast"));
                }

                if (day % 5 != 0) return 0;
                string[] pref = Preferred.TryGetValue(style, out string[]? p) ? p : Array.Empty<string>();
                EdictOption? standing = available
                    .Where(e => e.DurationDays <= 0f && e.DefName != "LeanRations" && e.DefName != "TakeUpArms")
                    .OrderBy(e => Array.IndexOf(pref, e.DefName) < 0 ? 99 : Array.IndexOf(pref, e.DefName))
                    .ThenBy(e => e.DefName, StringComparer.Ordinal)
                    .FirstOrDefault();
                if (standing != null) return Do(day, "issue " + standing.DefName, () => GodCommands.IssueEdict(standing.DefName));

                // Full: swap the least preferred active one for a more preferred one that is waiting on a slot.
                EdictOption? want = snap.Edicts
                    .Where(e => e.Availability == EdictAvailability.NoSlotFree && Array.IndexOf(pref, e.DefName) >= 0)
                    .OrderBy(e => Array.IndexOf(pref, e.DefName)).FirstOrDefault();
                EdictOption? drop = snap.Edicts.Where(e => e.IsActive && e.DurationDays <= 0f && Array.IndexOf(pref, e.DefName) < 0).FirstOrDefault();
                if (want != null && drop != null)
                {
                    int a = Do(day, "rescind " + drop.DefName + " for " + want.DefName, () => GodCommands.RescindEdict(drop.DefName));
                    return a + Do(day, "issue " + want.DefName, () => GodCommands.IssueEdict(want.DefName));
                }
                return 0;
            }

            private int Diplomacy(int day, GodViewSnapshot snap)
            {
                int acted = 0;
                IReadOnlyList<FactionRelationView> civs = snap.Civilizations;
                switch (style)
                {
                    case "builder":
                    case "trader":
                    case "rusher":
                        if (day % 10 != 0) return 0;
                        foreach (FactionRelationView c in civs.Where(c => c.AtWar && !c.Defeated))
                        {
                            acted += Do(day, "make peace with " + Flat(c.Name), () => GodCommands.MakePeace(c.CivilizationId));
                        }
                        foreach (FactionRelationView c in civs.Where(c => !c.Defeated && !c.AtWar))
                        {
                            foreach (TreatyOfferView t in c.TreatyOffers.Where(t => t.CanSign))
                            {
                                if (c.Treaties.Any(x => x.Active && x.DefName == t.DefName)) continue;
                                if (style != "trader" && c.Treaties.Any(x => x.Active)) continue;
                                acted += Do(day, "sign " + t.DefName + " with " + Flat(c.Name), () => GodCommands.SignTreaty(c.CivilizationId, t.DefName));
                                break;
                            }
                        }
                        return acted;
                    case "militarist":
                        if (day % 30 == 0 && civs.Count(c => c.AtWar && !c.Defeated) < 3)
                        {
                            FactionRelationView? target = civs.Where(c => !c.AtWar && !c.Defeated).OrderBy(c => c.Goodwill).ThenBy(c => c.CivilizationId, StringComparer.Ordinal).FirstOrDefault();
                            if (target != null) acted += Do(day, "declare war on " + Flat(target.Name) + " (goodwill " + target.Goodwill + ")", () => GodCommands.DeclareWar(target.CivilizationId));
                        }
                        if (day - lastStrikeDay >= 10)
                        {
                            // Only a fight it expects to win: half again their fighters, from no more than two thirds of ours.
                            StrikeOptionView? camp = snap.StrikeOptions
                                .Where(o => o.CanStrike && o.AbleFighters * 2 / 3 >= o.FightingMen * 3 / 2 + 1)
                                .OrderBy(o => o.FightingMen).FirstOrDefault();
                            if (camp != null)
                            {
                                int send = Math.Min(camp.AbleFighters * 2 / 3, camp.FightingMen * 2 + 2);
                                lastStrikeDay = day;
                                acted += Do(day, "strike " + Flat(camp.CampName) + " (" + camp.FightingMen + " fighters there) with " + send, () => GodCommands.StrikeCamp(camp.FromTile, camp.CampTile, send));
                            }
                            else if (day % 30 == 0)
                            {
                                StrikeOptionView? why = snap.StrikeOptions.OrderBy(o => o.FightingMen).FirstOrDefault();
                                if (why != null) Note(day, "no strike worth making: nearest camp " + Flat(why.CampName) + " has " + why.FightingMen + " fighters, we can field " + why.AbleFighters + (why.CanStrike ? "" : " (" + Flat(why.Reason) + ")"));
                            }
                        }
                        return acted;
                    case "chaotic":
                        if (day % 15 != 0 || civs.Count == 0) return 0;
                        FactionRelationView pickC = civs[rng.Range(0, civs.Count)];
                        return pickC.AtWar
                            ? Do(day, "make peace with " + Flat(pickC.Name), () => GodCommands.MakePeace(pickC.CivilizationId))
                            : Do(day, "declare war on " + Flat(pickC.Name), () => GodCommands.DeclareWar(pickC.CivilizationId));
                }
                return 0;
            }

            private int Trade(int day, GodViewSnapshot snap)
            {
                if (style != "trader" && style != "chaotic") return 0;
                int acted = 0;
                foreach (VisitingTraderView t in snap.VisitingTraders)
                {
                    if (!t.TrustAllowsTrade)
                    {
                        if (style == "trader" && t.SettlementSilver >= 30)
                        {
                            acted += Do(day, "gift 20 silver to " + Flat(t.TraderKindLabel) + " (" + Flat(t.TrustReason) + ")", () => GodCommands.GiftToTrader(t.SettlementTile, "Silver", 20));
                        }
                        continue;
                    }
                    if (style == "chaotic")
                    {
                        if (t.Goods.Count == 0 || !rng.Bool) continue;
                        TradeLineView g = t.Goods[rng.Range(0, t.Goods.Count)];
                        acted += rng.Bool
                            ? Do(day, "buy 5 " + g.DefName, () => GodCommands.BuyFromTrader(t.SettlementTile, g.DefName, 5))
                            : Do(day, "sell 5 " + g.DefName, () => GodCommands.SellToTrader(t.SettlementTile, g.DefName, 5));
                        continue;
                    }
                    // Sell the two biggest surpluses (a quarter of each), then buy what a town cannot make for itself.
                    foreach (TradeLineView g in t.Goods.Where(g => g.DefName != "Silver" && g.CountSettlementHas >= 40 && g.UnitSellPrice > 0f)
                                 .OrderByDescending(g => g.CountSettlementHas * g.UnitSellPrice).Take(2).ToList())
                    {
                        int n = g.CountSettlementHas / 4;
                        acted += Do(day, "sell " + n + " " + g.DefName + " @" + g.UnitSellPrice.ToString("0.0", CultureInfo.InvariantCulture), () => GodCommands.SellToTrader(t.SettlementTile, g.DefName, n));
                    }
                    string[] want = { "Copper", "Tin", "Bronze", "Iron", "Steel", "Ore", "Medicine", "Component", "Coal" };
                    foreach (TradeLineView g in t.Goods.Where(g => g.CountTraderHas > 0 && g.UnitBuyPrice > 0f && want.Any(w => g.DefName.Contains(w, StringComparison.Ordinal))).ToList())
                    {
                        int afford = (int)(t.SettlementSilver * 0.4f / g.UnitBuyPrice);
                        int n = Math.Min(g.CountTraderHas, afford);
                        if (n <= 0) continue;
                        acted += Do(day, "buy " + n + " " + g.DefName + " @" + g.UnitBuyPrice.ToString("0.0", CultureInfo.InvariantCulture), () => GodCommands.BuyFromTrader(t.SettlementTile, g.DefName, n));
                    }
                }
                return acted;
            }

            private int Hands(int day, GodViewSnapshot snap, SimWorld.World.Settlement seat)
            {
                if (style == "rusher" && day % 30 == 1)
                {
                    WorkPriorityTable? table = GodViewSnapshot.WorkPrioritiesOf(seat.tile);
                    if (table == null) return 0;
                    int acted = 0;
                    foreach (WorkPriorityRow row in table.Rows.Take(3))
                    {
                        acted += Do(day, "work: " + Flat(row.Name) + " researches first", () => GodCommands.SetWorkPriority(row.ThingId, "Research", 1));
                    }
                    return acted;
                }
                if (style == "chaotic" && day % 3 == 0)
                {
                    WorkPriorityTable? table = GodViewSnapshot.WorkPrioritiesOf(seat.tile);
                    if (table == null || table.Rows.Count == 0 || table.WorkTypes.Count == 0) return 0;
                    WorkPriorityRow row = table.Rows[rng.Range(0, table.Rows.Count)];
                    WorkTypeColumn col = table.WorkTypes[rng.Range(0, table.WorkTypes.Count)];
                    int prio = rng.Range(0, WorkPriorityTable.LowestPriority + 1);
                    return Do(day, "work: " + Flat(row.Name) + " " + col.DefName + "=" + prio, () => GodCommands.SetWorkPriority(row.ThingId, col.DefName, prio));
                }
                return 0;
            }

            private int Do(int day, string what, Func<GodCommandResult> command)
            {
                GodCommandResult r;
                try
                {
                    r = command();
                }
                catch (Exception e)
                {
                    Console.WriteLine("t d" + day + " PLAYER " + what + " => EXCEPTION " + e.GetType().Name + ": " + Flat(e.Message));
                    Refusals++;
                    return 1;
                }
                Commands++;
                string key = r.Outcome.ToString();
                outcomes[key] = outcomes.TryGetValue(key, out int n) ? n + 1 : 1;
                if (!r.Changed) Refusals++;
                Console.WriteLine("t d" + day + " PLAYER " + what + " => " + r.Outcome + (string.IsNullOrEmpty(r.Reason) ? "" : " (" + Flat(r.Reason) + ")"));
                return 1;
            }

            private static void Note(int day, string what) => Console.WriteLine("t d" + day + " PLAYER " + what);

            public string Summary() =>
                "player '" + style + "': " + Commands + " commands, " + Refusals + " refused; outcomes "
                + string.Join(", ", outcomes.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value));
        }
    }
}
