using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.AI.Group;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Raids with goals (backlog 82, tension blueprint C3). Every raid used to walk straight at a town several times
    /// its size and break the same day. Now a band weighs the odds when it reaches the town: strong enough, it
    /// assaults; outnumbered, it goes for what real raiders went for: the herd by night (the border reivers, the Irish
    /// cattle raids), whoever works away from the houses (Viking and steppe raiders), the standing crops (the
    /// chevauchées). Each shape ends in the raid's one account, saying what was taken or burned.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidShapeTests : ContentTestBase
    {
        public RaidShapeTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
        }

        private const string RaidDef = "RaidEnemy";

        private static RaidStrategyDef Strategy(string defName) => DefDatabase<RaidStrategyDef>.GetNamed(defName);

        private static RaidStrategyDef Assault => Strategy("ImmediateAttack");

        private sealed class Pose
        {
            public CoreMap Map = null!;
            public Faction Ours = null!;
            public Faction Theirs = null!;
            public Settlement Town = null!;
        }

        /// <summary>A 60-cell map with a town of <paramref name="citizens"/> grown people in its middle.</summary>
        private static Pose Town(int citizens)
        {
            var map = new CoreMap(60, 60, SimWorld.Map.TerrainDefOf.Soil);
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, ours, "Ashford", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = NewHuman("Ashford" + i);
                p.faction = ours;
                town.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(50 + i % 5, 0, 50 + i / 5), map);
            }
            return new Pose { Map = map, Ours = ours, Theirs = theirs, Town = town };
        }

        private static List<Pawn> Band(Pose pose, int count, IntVec3 first, string? weapon = null)
        {
            var band = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                Pawn r = NewHuman("Raider" + i);
                r.faction = pose.Theirs;
                r.spawnedByIncident = RaidDef;
                if (weapon != null) r.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(weapon)));
                GenSpawn.Spawn(r, first + new IntVec3(0, 0, i), pose.Map);
                band.Add(r);
            }
            return band;
        }

        /// <summary>The band's members as values, for <see cref="RaidShapes.Choose"/>, unspawned (it only counts them).</summary>
        private static List<Pawn> Count(int n) => Enumerable.Range(0, n).Select(i => NewHuman("Counted" + i)).ToList();

        private static List<Pawn> Herd(Pose pose, int head, IntVec3 first)
        {
            var herd = new List<Pawn>();
            for (int i = 0; i < head; i++)
            {
                var beast = new Pawn(DefDatabase<ThingDef>.GetNamed("Muffalo"), "Muffalo" + i);
                beast.faction = pose.Ours;
                GenSpawn.Spawn(beast, first + new IntVec3(i, 0, 0), pose.Map);
                herd.Add(beast);
            }
            return herd;
        }

        private static void Fields(CoreMap map, int crops, IntVec3 corner)
        {
            var zone = new Zone_Growing { plantDefToGrow = DefDatabase<ThingDef>.GetNamed("Plant_Rice") };
            map.zoneManager.RegisterZone(zone);
            for (int i = 0; i < crops; i++)
            {
                IntVec3 c = corner + new IntVec3(i % 6, 0, i / 6);
                map.zoneManager.AddCell(zone, c);
                var plant = (Plant)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Plant_Rice"));
                plant.Growth = 0.8f;
                GenSpawn.Spawn(plant, c, map);
            }
        }

        private static void HomeAround(CoreMap map, IntVec3 centre, int radius)
        {
            for (int x = -radius; x <= radius; x++)
            {
                for (int z = -radius; z <= radius; z++) map.areaManager.Home[centre + new IntVec3(x, 0, z)] = true;
            }
        }

        private static void AtHour(int hour) => Find.TickManager.DebugSetTicksGame(hour * GenDate.TicksPerHour);

        private static void TickLordsWithTheClock(CoreMap map) =>
            Find.TickManager.PostTickers.Add(_ => map.lordManager.LordManagerTick());

        /// <summary>Runs every pawn on the map, and the lords, until the band is gone or <paramref name="max"/> ticks pass.</summary>
        private static void RunUntilGone(CoreMap map, Lord lord, int max)
        {
            Pawn[] everyone = map.mapPawns.AllPawnsSpawned.ToArray();
            for (int t = 0; t < max && map.lordManager.lords.Contains(lord); t += 100) RunTicks(100, everyone);
        }

        private static RaidAccounts Accounts => Find.Storyteller.raidAftermath.Accounts;

        private static Letter? Account() =>
            Find.LetterStack.LettersListForReading.SingleOrDefault(l => l.label.StartsWith("After the raid", StringComparison.Ordinal));

        private static void WriteAccounts()
        {
            int at = Find.TickManager.TicksGame + RaidAccounts.QuietTicks + 1000;
            Find.TickManager.DebugSetTicksGame(at);
            Accounts.AccountsTick(at, Find.Storyteller.deaths, Find.Storyteller.raidAftermath.Blood);
        }

        // ---- the choice, by the odds ----

        [Fact]
        public void An_outnumbered_band_with_a_herd_in_reach_comes_for_the_herd()
        {
            Pose pose = Town(8);
            Herd(pose, 6, new IntVec3(30, 0, 30));

            RaidStrategyDef shape = RaidShapes.Choose(Assault, pose.Theirs, Count(2), pose.Town, pose.Map, Rand.Current);

            Assert.Same(Strategy("CattleRaid"), shape);
            Assert.True(shape.Worker.ChosenByOdds);
            Assert.IsType<LordJob_CattleRaid>(shape.Worker.MakeLordJob(pose.Theirs, pose.Map, pose.Town));
            Assert.Contains("herd", shape.description, StringComparison.Ordinal);
        }

        [Fact]
        public void A_band_strong_enough_for_the_town_assaults_as_before()
        {
            Pose pose = Town(8);
            Herd(pose, 6, new IntVec3(30, 0, 30));
            Fields(pose.Map, 12, new IntVec3(20, 0, 10));
            HomeAround(pose.Map, new IntVec3(52, 0, 51), 6);

            Assert.Same(Assault, RaidShapes.Choose(Assault, pose.Theirs, Count(6), pose.Town, pose.Map, Rand.Current));
            Assert.Same(Assault, RaidShapes.Choose(Assault, pose.Theirs, Count(12), pose.Town, pose.Map, Rand.Current));
            Assert.IsType<LordJob_AssaultColony>(Assault.Worker.MakeLordJob(pose.Theirs, pose.Map, pose.Town));
        }

        [Fact]
        public void No_herd_means_no_cattle_raid_and_a_town_with_nothing_soft_is_assaulted_whatever_the_odds()
        {
            Pose pose = Town(8);
            Assert.Empty(RaidShapes.SoftTargets(pose.Theirs, pose.Town, pose.Map));
            Assert.Same(Assault, RaidShapes.Choose(Assault, pose.Theirs, Count(2), pose.Town, pose.Map, Rand.Current));

            // One beast is not a herd worth the night.
            Herd(pose, 1, new IntVec3(30, 0, 30));
            Assert.DoesNotContain(Strategy("CattleRaid"), RaidShapes.SoftTargets(pose.Theirs, pose.Town, pose.Map));

            // Standing crops and no herd: they come to burn the fields.
            Fields(pose.Map, 12, new IntVec3(20, 0, 10));
            Assert.Same(Strategy("BurnFields"), RaidShapes.Choose(Assault, pose.Theirs, Count(2), pose.Town, pose.Map, Rand.Current));

            // A built-on home area gives the band an outside to lie in wait in.
            HomeAround(pose.Map, new IntVec3(52, 0, 51), 6);
            List<RaidStrategyDef> soft = RaidShapes.SoftTargets(pose.Theirs, pose.Town, pose.Map);
            Assert.Contains(Strategy("Ambush"), soft);
            Assert.Contains(Strategy("BurnFields"), soft);
            Assert.DoesNotContain(Strategy("CattleRaid"), soft);
        }

        [Fact]
        public void Children_and_the_downed_are_not_counted_among_the_defenders()
        {
            Pose pose = Town(4);
            Assert.Equal(4, RaidShapes.AbleDefenders(pose.Town, pose.Map));
            pose.Town.Citizens[0].health.ForceDowned = true;
            Assert.Equal(3, RaidShapes.AbleDefenders(pose.Town, pose.Map));
        }

        [Fact]
        public void Near_even_odds_are_a_gamble_and_long_odds_never_are()
        {
            Pose pose = Town(8);
            Herd(pose, 6, new IntVec3(30, 0, 30));
            var nearEven = new HashSet<RaidStrategyDef>();
            var longOdds = new HashSet<RaidStrategyDef>();
            for (int seed = 1; seed <= 40; seed++)
            {
                nearEven.Add(RaidShapes.Choose(Assault, pose.Theirs, Count(5), pose.Town, pose.Map, new RandomStream(seed)));
                longOdds.Add(RaidShapes.Choose(Assault, pose.Theirs, Count(3), pose.Town, pose.Map, new RandomStream(seed)));
            }
            // Five against eight: some bands back themselves, some go for the herd.
            Assert.Contains(Assault, nearEven);
            Assert.Contains(Strategy("CattleRaid"), nearEven);
            // Three against eight never storm the town while the herd is there to take.
            Assert.DoesNotContain(Assault, longOdds);
        }

        [Fact]
        public void The_shapes_are_never_drawn_up_front_and_each_says_what_they_came_for()
        {
            foreach (RaidStrategyDef def in DefDatabase<RaidStrategyDef>.AllDefsListForReading)
            {
                if (!def.Worker.ChosenByOdds) continue;
                Assert.IsAssignableFrom<RaidStrategyWorker_Shape>(def.Worker);
                Assert.DoesNotContain("head straight", def.description, StringComparison.Ordinal);
                Assert.Equal(1f, def.pointsFactor);
            }
            Assert.Equal(3, DefDatabase<RaidStrategyDef>.AllDefsListForReading.Count(d => d.Worker.ChosenByOdds));
            Assert.False(Assault.Worker.ChosenByOdds);
        }

        // ---- the cattle raid, on a real map ----

        [Fact]
        public void A_cattle_raid_by_night_drives_off_part_of_the_herd_and_leaves_in_good_order()
        {
            Pose pose = Town(4);
            List<Pawn> herd = Herd(pose, 8, new IntVec3(30, 0, 30));
            List<Pawn> band = Band(pose, 3, new IntVec3(1, 0, 28));
            AtHour(23);
            // The town has gone to bed.
            foreach (Pawn c in pose.Town.Citizens) c.needs.rest!.CurLevel = 0.05f;
            var job = new LordJob_CattleRaid(pose.Theirs, pose.Ours);
            Lord lord = LordMaker.MakeNewLord(pose.Theirs, job, pose.Map, band);
            Accounts.OpenFor(pose.Theirs, lord, pose.Town, band.Count, forewarned: false);
            TickLordsWithTheClock(pose.Map);

            RunTicks(100, pose.Map.mapPawns.AllPawnsSpawned.ToArray());
            // The town is asleep: they are already on the move for the herd, and nobody up has seen them.
            Assert.Same(RaidShapeDutyDefOf.RaidRoundUpHerd, band[0].mindState.duty);
            Assert.False(TurnOut.UnderRaid(pose.Town.Citizens[0]));

            RunUntilGone(pose.Map, lord, 12000);

            Assert.DoesNotContain(lord, pose.Map.lordManager.lords);
            Assert.True(job.RoundedUp > 0, "they rounded up nothing");
            Assert.InRange(job.LivestockTaken, 1, 4);   // never more than half the herd
            Assert.Equal(8 - job.LivestockTaken, RaidSpoils.LivestockCount(pose.Map, pose.Ours));
            Assert.All(herd.Where(b => !b.Spawned), b => Assert.Same(pose.Theirs, b.faction));
            Assert.All(band, r => Assert.False(r.Spawned));   // every raider walked off; nobody broke

            WriteAccounts();
            Letter account = Assert.IsAssignableFrom<Letter>(Account());
            Assert.Same(LetterDefOf.NegativeEvent, account.def);
            Assert.Contains("They were in and gone within", account.text, StringComparison.Ordinal);
            Assert.Contains("They drove off " + (job.LivestockTaken == 1 ? "one head" : job.LivestockTaken + " head") + " of livestock", account.text, StringComparison.Ordinal);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.Contains("drove off", StringComparison.Ordinal));
        }

        [Fact]
        public void By_day_the_band_lies_hidden_and_the_town_does_not_turn_out_until_it_moves()
        {
            Pose pose = Town(4);
            Herd(pose, 6, new IntVec3(30, 0, 30));
            List<Pawn> band = Band(pose, 3, new IntVec3(1, 0, 28));
            AtHour(10);
            Lord lord = LordMaker.MakeNewLord(pose.Theirs, new LordJob_CattleRaid(pose.Theirs, pose.Ours), pose.Map, band);
            TickLordsWithTheClock(pose.Map);

            RunTicks(300, pose.Map.mapPawns.AllPawnsSpawned.ToArray());
            Assert.IsType<LordToil_Lurk>(lord.CurLordToil);
            Assert.Same(RaidShapeDutyDefOf.RaidLurk, band[0].mindState.duty);
            Assert.All(band, r => Assert.True(r.Position.x <= 3, "a lurking raider wandered off to " + r.Position));
            Assert.False(TurnOut.UnderRaid(pose.Town.Citizens[0]));

            // Night falls and they move on the herd, unseen: the town sleeps on.
            AtHour(22);
            RunTicks(100, pose.Map.mapPawns.AllPawnsSpawned.ToArray());
            Assert.IsType<LordToil_RaidDuty>(lord.CurLordToil);
            Assert.False(TurnOut.UnderRaid(pose.Town.Citizens[0]));

            // Until someone up and about comes on them: then the hue and cry goes up, and stays up.
            Pawn up = pose.Town.Citizens[1];
            up.DeSpawn();
            GenSpawn.Spawn(up, band[0].Position + new IntVec3(4, 0, 0), pose.Map);
            up.Asleep = false;
            Assert.True(TurnOut.UnderRaid(pose.Town.Citizens[0]));
            up.DeSpawn();
            GenSpawn.Spawn(up, new IntVec3(55, 0, 55), pose.Map);
            Assert.True(TurnOut.UnderRaid(pose.Town.Citizens[0]));
        }

        [Fact]
        public void A_cattle_raid_that_breaks_drops_the_herd_and_the_account_says_it_was_saved()
        {
            Pose pose = Town(4);
            Herd(pose, 8, new IntVec3(10, 0, 30));
            List<Pawn> band = Band(pose, 4, new IntVec3(10, 0, 31));
            var job = new LordJob_CattleRaid(pose.Theirs, pose.Ours);
            Lord lord = LordMaker.MakeNewLord(pose.Theirs, job, pose.Map, band);
            Accounts.OpenFor(pose.Theirs, lord, pose.Town, band.Count, forewarned: true);

            // Among the herd: they turn for home with it in hand.
            Assert.True(job.AmongTheHerd(lord));
            job.RoundUp(lord);
            lord.GotoToil(lord.Graph!.lordToils.OfType<LordToil_ExitMap>().Single());
            Assert.Equal(4, job.RoundedUp);

            // Caught at it: half of them go down and the rest run, driving nothing.
            band[0].health.ForceDowned = true;
            band[1].health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            Assert.IsType<LordToil_PanicFlee>(lord.CurLordToil);
            band[2].DeSpawn();
            band[3].DeSpawn();
            pose.Map.lordManager.LordManagerTick();

            Assert.Equal(0, job.LivestockTaken);
            Assert.Equal(8, RaidSpoils.LivestockCount(pose.Map, pose.Ours));
            WriteAccounts();
            Letter account = Assert.IsAssignableFrom<Letter>(Account());
            Assert.Contains("broke and ran", account.text, StringComparison.Ordinal);
            Assert.Contains("They had 4 head rounded up when they broke, and the herd was saved.", account.text, StringComparison.Ordinal);
        }

        // ---- the hit-and-run ----

        [Fact]
        public void An_ambush_falls_on_whoever_works_away_from_the_houses_and_then_withdraws()
        {
            Pose pose = Town(4);
            HomeAround(pose.Map, new IntVec3(52, 0, 51), 6);
            Pawn woodcutter = NewHuman("Woodcutter");
            woodcutter.faction = pose.Ours;
            pose.Town.AddCitizen(woodcutter);
            GenSpawn.Spawn(woodcutter, new IntVec3(14, 0, 30), pose.Map);
            List<Pawn> band = Band(pose, 3, new IntVec3(1, 0, 28), weapon: "MeleeWeapon_Spear");
            var job = new LordJob_Ambush(pose.Theirs, pose.Ours, pose.Map);
            Lord lord = LordMaker.MakeNewLord(pose.Theirs, job, pose.Map, band);
            Accounts.OpenFor(pose.Theirs, lord, pose.Town, band.Count, forewarned: false);
            TickLordsWithTheClock(pose.Map);

            Pawn[] everyone = pose.Map.mapPawns.AllPawnsSpawned.ToArray();
            for (int t = 0; t < 8000 && !(lord.CurLordToil is LordToil_ExitMap) && pose.Map.lordManager.lords.Contains(lord); t += 100)
                RunTicks(100, everyone);

            Assert.True(woodcutter.Dead || woodcutter.Downed, "the woodcutter was never caught");
            Assert.Contains(woodcutter.Label, job.Caught);
            // One caught of a band of three is what it came for: it goes before the town gathers.
            Assert.Equal(1, LordJob_Ambush.StrikeQuota(3));
            Assert.True(!pose.Map.lordManager.lords.Contains(lord) || lord.CurLordToil is LordToil_ExitMap);
            // Nobody inside the home area was touched.
            Assert.All(pose.Town.Citizens.Where(c => c != woodcutter), c => Assert.False(c.Dead || c.Downed));

            RunUntilGone(pose.Map, lord, 8000);
            Assert.DoesNotContain(lord, pose.Map.lordManager.lords);
            WriteAccounts();
            Letter account = Assert.IsAssignableFrom<Letter>(Account());
            Assert.Contains("They fell on " + woodcutter.Label, account.text, StringComparison.Ordinal);
            Assert.Contains("out beyond the houses.", account.text, StringComparison.Ordinal);
        }

        [Fact]
        public void An_ambush_that_finds_nobody_out_slips_away_and_says_so()
        {
            Pose pose = Town(3);
            HomeAround(pose.Map, new IntVec3(52, 0, 51), 6);
            List<Pawn> band = Band(pose, 2, new IntVec3(1, 0, 28));
            var job = new LordJob_Ambush(pose.Theirs, pose.Ours, pose.Map);
            Lord lord = LordMaker.MakeNewLord(pose.Theirs, job, pose.Map, band);
            Accounts.OpenFor(pose.Theirs, lord, pose.Town, band.Count, forewarned: false);

            // Nobody outside: they lie in wait.
            RunTicks(200, band.ToArray());
            Assert.All(band, r => Assert.Same(RaidShapeJobDefOf.RaidLurk, r.jobs.curJob?.def));

            // Their patience runs out.
            lord.GotoToil(lord.Graph!.lordToils.OfType<LordToil_ExitMap>().Single());
            foreach (Pawn r in band) r.DeSpawn();
            pose.Map.lordManager.LordManagerTick();
            WriteAccounts();
            Letter account = Assert.IsAssignableFrom<Letter>(Account());
            Assert.Contains("caught nobody, and slipped away", account.text, StringComparison.Ordinal);
            Assert.Same(LetterDefOf.NegativeEvent, account.def);
        }

        [Fact]
        public void An_ambush_cut_down_where_it_lay_does_not_slip_away()
        {
            Pose pose = Town(3);
            HomeAround(pose.Map, new IntVec3(52, 0, 51), 6);
            List<Pawn> band = Band(pose, 2, new IntVec3(1, 0, 28));
            var job = new LordJob_Ambush(pose.Theirs, pose.Ours, pose.Map);
            Lord lord = LordMaker.MakeNewLord(pose.Theirs, job, pose.Map, band);
            Accounts.OpenFor(pose.Theirs, lord, pose.Town, band.Count, forewarned: false);
            RunTicks(200, band.ToArray());

            // Found and killed where they lay, catching nobody.
            foreach (Pawn r in band) r.health.Kill(null, null);
            pose.Map.lordManager.LordManagerTick();
            WriteAccounts();
            Letter account = Assert.IsAssignableFrom<Letter>(Account());
            Assert.Contains("caught nobody", account.text, StringComparison.Ordinal);
            Assert.DoesNotContain("slipped away", account.text, StringComparison.Ordinal);
        }

        // ---- the fields ----

        [Fact]
        public void A_burning_party_puts_torches_to_the_standing_crops_and_runs()
        {
            Pose pose = Town(4);
            Fields(pose.Map, 18, new IntVec3(12, 0, 26));
            List<Pawn> band = Band(pose, 2, new IntVec3(1, 0, 28));
            var job = new LordJob_BurnFields(pose.Theirs, pose.Ours, pose.Map);
            Assert.Equal(18, job.CropsAtStart);
            Lord lord = LordMaker.MakeNewLord(pose.Theirs, job, pose.Map, band);
            Accounts.OpenFor(pose.Theirs, lord, pose.Town, band.Count, forewarned: false);
            TickLordsWithTheClock(pose.Map);

            Pawn[] everyone = pose.Map.mapPawns.AllPawnsSpawned.ToArray();
            for (int t = 0; t < 4000 && !(lord.CurLordToil is LordToil_ExitMap) && pose.Map.lordManager.lords.Contains(lord); t += 100)
                RunTicks(100, everyone);

            Assert.True(job.Torched >= LordJob_BurnFields.TorchesWanted(2), "torched only " + job.Torched);
            Assert.NotEmpty(FireUtility.AllFires(pose.Map));
            Assert.IsType<LordToil_ExitMap>(lord.CurLordToil);

            RunUntilGone(pose.Map, lord, 8000);
            Assert.DoesNotContain(lord, pose.Map.lordManager.lords);
            WriteAccounts();
            Letter account = Assert.IsAssignableFrom<Letter>(Account());
            Assert.Same(LetterDefOf.NegativeEvent, account.def);
            Assert.Contains("They set the fields alight in " + job.Torched + " places", account.text, StringComparison.Ordinal);
        }

        // ---- saved state ----

        private sealed class SaveRoot : IExposable
        {
            public CoreMap? map;
            public List<Faction> factions = new List<Faction>();

            public void ExposeData()
            {
                CoreMap? m = map;
                Scribe_Deep.Look(ref m, "map");
                map = m;
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
            }
        }

        private static SaveRoot RoundTrip(Pose pose)
        {
            string xml = Scribe.SaveToString(new SaveRoot { map = pose.Map, factions = new List<Faction> { pose.Ours, pose.Theirs } }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            return loaded;
        }

        [Fact]
        public void A_cattle_raid_mid_drive_survives_a_save_with_its_herd_in_hand()
        {
            Pose pose = Town(2);
            Herd(pose, 8, new IntVec3(10, 0, 30));
            List<Pawn> band = Band(pose, 3, new IntVec3(10, 0, 31));
            var job = new LordJob_CattleRaid(pose.Theirs, pose.Ours);
            Lord lord = LordMaker.MakeNewLord(pose.Theirs, job, pose.Map, band);
            job.RoundUp(lord);
            lord.GotoToil(lord.Graph!.lordToils.OfType<LordToil_ExitMap>().Single());
            band[0].DeSpawn();
            pose.Map.lordManager.LordManagerTick();
            Assert.Equal(3, job.LivestockTaken);

            SaveRoot loaded = RoundTrip(pose);
            Lord back = Assert.Single(loaded.map!.lordManager.lords);
            var loadedJob = Assert.IsType<LordJob_CattleRaid>(back.LordJob);
            Assert.IsType<LordToil_ExitMap>(back.CurLordToil);
            Assert.Equal(3, loadedJob.LivestockTaken);
            Assert.Equal(4, loadedJob.RoundedUp);
            Assert.Equal("Ours", loadedJob.Town!.name);

            // The one head still in hand goes with the next raider out, and no more: half of eight is four.
            foreach (Pawn r in back.ownedPawns.ToList())
            {
                r.DeSpawn();
                loaded.map.lordManager.LordManagerTick();
            }
            Assert.Equal(4, loadedJob.LivestockTaken);
            Assert.Equal(4, RaidSpoils.LivestockCount(loaded.map, loadedJob.Town));
        }

        [Fact]
        public void Ambush_and_burning_state_survives_a_save()
        {
            Pose pose = Town(2);
            Fields(pose.Map, 10, new IntVec3(20, 0, 10));
            Pawn caughtOut = pose.Town.Citizens[0];
            List<Pawn> band = Band(pose, 2, new IntVec3(1, 0, 28));
            var ambush = new LordJob_Ambush(pose.Theirs, pose.Ours, pose.Map);
            LordMaker.MakeNewLord(pose.Theirs, ambush, pose.Map, band.Take(1));
            var burn = new LordJob_BurnFields(pose.Theirs, pose.Ours, pose.Map);
            LordMaker.MakeNewLord(pose.Theirs, burn, pose.Map, band.Skip(1));
            burn.Notify_Torched();
            burn.Notify_Torched();

            // The first citizen is cut down by the band.
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");
            BodyPartRecord torso = caughtOut.RaceProps.body!.GetPartByLabel("torso")!;
            cut.Worker.Apply(new DamageInfo(cut, 8f, 0f, band[0], torso), caughtOut);
            caughtOut.health.ForceDowned = true;
            ambush.TakeTheFallen(pose.Map);
            Assert.Equal(new[] { caughtOut.Label }, ambush.Caught);

            SaveRoot loaded = RoundTrip(pose);
            List<Lord> lords = loaded.map!.lordManager.lords;
            var loadedAmbush = Assert.Single(lords.Select(l => l.LordJob).OfType<LordJob_Ambush>());
            var loadedBurn = Assert.Single(lords.Select(l => l.LordJob).OfType<LordJob_BurnFields>());
            Assert.Equal(new[] { caughtOut.Label }, loadedAmbush.Caught);
            Assert.Equal(2, loadedBurn.Torched);
            Assert.Equal(10, loadedBurn.CropsAtStart);
        }
    }
}
