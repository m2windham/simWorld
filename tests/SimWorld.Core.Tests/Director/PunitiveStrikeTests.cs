using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A town can send a war party at a raiders' camp (backlog 72): muster, march, fight in the abstract, losses both
    /// ways, home again. The poses are <see cref="HostileNeighbourTests"/>' own: a real generated world, every born
    /// faction retired, the player's seat with its founding band, and a band camped a short march away. Expectations
    /// read the constants the code uses or compare outcomes; none pins a tuned literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PunitiveStrikeTests : ContentTestBase
    {
        public PunitiveStrikeTests(CoreContentFixture content) : base(content)
        {
        }

        // ---- fixtures ----

        private sealed class Pose
        {
            public Game Game = null!;
            public CoreWorld World = null!;
            public Faction Player = null!;
            public Settlement Home = null!;
            public CivilizationTarget Civ = null!;
            public List<int> Reachable = null!;
        }

        private static Pose NewWorld(string seed = "1")
        {
            Game game = Game.NewGame(SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: false,
                startTile: global::SimWorld.Tests.Content.WrittenOnSite.OfPopulated(seed), bandSize: 20);
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player)) f.defeated = true;
            }
            CoreWorld world = game.World!;
            Settlement home = game.CivilizationTarget.Seat!;
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { home });
            Find.LetterStack = new LetterStack();
            return new Pose { Game = game, World = world, Player = player, Home = home, Civ = civ, Reachable = Reachable(world, home.tile) };
        }

        /// <summary>A command names a settlement by its tile, so a pose's own camp has to stand on a tile no retired
        /// faction's settlement still holds.</summary>
        private static int FreeTile(Pose pose, int index)
        {
            var taken = new HashSet<int>(pose.World.Settlements.Select(s => s.tile));
            return pose.Reachable.Where(t => !taken.Contains(t)).ElementAt(index);
        }

        private static List<int> Reachable(CoreWorld world, int from)
        {
            var list = new List<(int Tile, float Cost)>();
            WorldGrid grid = world.grid;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (b == from || grid.Tiles[b].WaterCovered) continue;
                if (SeaLanes.TryRoute(grid, from, b, SeaReach.Coastal, out float cost)) list.Add((b, cost));
            }
            return list.OrderBy(x => x.Cost).Select(x => x.Tile).ToList();
        }

        private static FactionDef Reavers => DefDatabase<FactionDef>.GetNamed("RoughOutlanders");

        private static (Faction band, Settlement camp) Band(Pose pose, int people, string name = "Reavers", int reachIndex = 2,
            FactionDef? def = null)
        {
            var band = new Faction(def ?? Reavers, name, "F_" + name);
            Find.FactionManager.Add(band);
            pose.World.factions.Add(band);
            pose.Player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            var camp = new Settlement(WorldObjectDefOf.Settlement, FreeTile(pose, reachIndex), band, name + " camp", 0);
            camp.AddStatisticalPeople(people);
            pose.World.worldObjects.Add(camp);
            if (Find.TickManager.TicksGame < (int)((Reavers.earliestRaidDays + 1f) * GenDate.TicksPerDay))
            {
                Find.TickManager.DebugSetTicksGame((int)((Reavers.earliestRaidDays + 1f) * GenDate.TicksPerDay));
            }
            return (band, camp);
        }

        private static global::SimWorld.Map.Map Open(Pose pose)
        {
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(pose.Home.tile).Outcome);
            return pose.Home.InteriorMap!;
        }

        private static StrikeParty Strike(Pose pose, Settlement camp, int fighters)
        {
            GodCommandResult result = GodCommands.StrikeCamp(pose.Home.tile, camp.tile, fighters);
            Assert.True(result.Outcome == GodCommandOutcome.Done, result.Reason);
            return PunitiveStrike.PartyFrom(pose.Home.tile)!;
        }

        /// <summary>Runs the party's own world-object tick at the tick it reaches the camp, then at the tick it is home.</summary>
        private static void MarchOut(Pose pose, StrikeParty party)
        {
            Find.TickManager.DebugSetTicksGame(party.ArriveTick);
            party.Tick(pose.World);
        }

        private static void MarchHome(Pose pose, StrikeParty party)
        {
            if (!party.Arrived) MarchOut(pose, party);
            Find.TickManager.DebugSetTicksGame(party.ReturnTick);
            party.Tick(pose.World);
        }

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static bool CanFire(Pose pose) =>
            IncidentDefOf.RaidEnemy.Worker.CanFireNow(new IncidentParms { target = pose.Civ, points = 400f });

        private static string Refusal(Pose pose, Settlement camp, int fighters)
        {
            GodCommandResult r = GodCommands.StrikeCamp(pose.Home.tile, camp.tile, fighters);
            Assert.Equal(GodCommandOutcome.Refused, r.Outcome);
            return r.Reason;
        }

        // ---- refusals: only the impossible ----

        [Fact]
        public void A_people_that_is_not_hostile_cannot_be_struck()
        {
            Pose pose = NewWorld();
            var neighbours = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Neighbours", "F_Neighbours");
            Find.FactionManager.Add(neighbours);
            pose.Player.SetRelationDirect(neighbours, FactionRelationKind.Neutral, 0);
            var town = new Settlement(WorldObjectDefOf.Settlement, FreeTile(pose, 2), neighbours, "Neighbour town", 0);
            town.AddStatisticalPeople(40);
            pose.World.worldObjects.Add(town);

            Assert.Contains("not our enemies", Refusal(pose, town, 3));
            Assert.Null(PunitiveStrike.PartyFrom(pose.Home.tile));
        }

        [Fact]
        public void Our_own_town_is_not_a_camp_to_strike()
        {
            Pose pose = NewWorld();
            Assert.Contains("one of ours", Refusal(pose, pose.Home, 3));
        }

        [Fact]
        public void A_non_aggression_pact_forbids_a_strike_as_it_forbids_a_declaration()
        {
            Pose pose = NewWorld();
            var empire = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Empire", "F_Empire");
            Find.FactionManager.Add(empire);
            var seat = new Settlement(WorldObjectDefOf.Settlement, FreeTile(pose, 2), empire, "Empire seat", 0);
            seat.AddStatisticalPeople(200);
            pose.World.worldObjects.Add(seat);
            pose.Player.SetRelationDirect(empire, FactionRelationKind.Neutral, -20);
            TreatyDef pact = DefDatabase<TreatyDef>.AllDefsListForReading.First(d => d.nonAggression);
            Assert.True(pose.Player.SignTreaty(empire, pact));
            pose.Player.SetRelationDirect(empire, FactionRelationKind.Hostile, -100);

            Assert.Contains("non-aggression pact", Refusal(pose, seat, 3));
        }

        [Fact]
        public void A_camp_beyond_our_march_is_refused_and_not_offered()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 40);
            float days = PunitiveStrike.MarchDays(pose.Home, camp, pose.Player);
            Assert.True(days > 0f && !float.IsInfinity(days));

            float saved = pose.Player.def.maxRaidTravelDays;
            try
            {
                pose.Player.def.maxRaidTravelDays = days / 2f;
                Assert.Contains("days' march", Refusal(pose, camp, 3));
                Assert.DoesNotContain(GodViewSnapshot.Capture().StrikeOptions, o => o.CampTile == camp.tile);
            }
            finally
            {
                pose.Player.def.maxRaidTravelDays = saved;
            }
            Assert.Contains(GodViewSnapshot.Capture().StrikeOptions, o => o.CampTile == camp.tile && o.CanStrike);
        }

        [Fact]
        public void A_party_of_none_or_of_more_than_the_town_has_is_refused()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 40);
            int able = PunitiveStrike.AbleFighters(pose.Home).Count;
            Assert.True(able > 0);

            Assert.Contains("at least one", Refusal(pose, camp, 0));
            Assert.Contains("only " + able, Refusal(pose, camp, able + 1));
        }

        [Fact]
        public void A_town_with_a_party_out_cannot_send_another_and_one_with_nobody_fit_cannot_send_any()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 40);
            Strike(pose, camp, 1);
            Assert.Contains("already away", Refusal(pose, camp, 1));

            Pose second = NewWorld("2");
            (_, Settlement secondCamp) = Band(second, 40);
            foreach (Pawn p in second.Home.Citizens) p.ageTracker.DebugSetAge(PunitiveStrike.MaxFightingAge + 5);
            Assert.Empty(PunitiveStrike.AbleFighters(second.Home));
            Assert.Contains("nobody fit to fight", Refusal(second, secondCamp, 1));
        }

        [Fact]
        public void An_unwise_strike_a_few_against_a_great_band_is_never_refused()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 400, "Horde");
            Assert.True(PunitiveStrike.FightingMenAt(camp) > 50);

            GodCommandResult result = GodCommands.StrikeCamp(pose.Home.tile, camp.tile, 1);
            Assert.Equal(GodCommandOutcome.Done, result.Outcome);
            Assert.NotNull(PunitiveStrike.PartyFrom(pose.Home.tile));
        }

        // ---- muster and march ----

        [Fact]
        public void The_best_fighters_muster_and_leave_the_map_and_the_towns_defence_but_stay_its_citizens()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 40);
            global::SimWorld.Map.Map map = Open(pose);
            int population = pose.Home.TotalPopulation;
            int musterBefore = SettlementRaidResolver.MusterOf(pose.Home);
            List<Pawn> able = PunitiveStrike.AbleFighters(pose.Home);
            Assert.True(able.Count >= 4);
            List<Pawn> expected = able.Take(3).ToList();
            Assert.All(expected, p => Assert.True(p.Spawned));

            StrikeParty party = Strike(pose, camp, 3);

            Assert.Equal(expected, party.Living);
            Assert.All(expected, p =>
            {
                Assert.False(p.Spawned);
                Assert.True(p.Suspended);
                Assert.Contains(p, pose.Home.Citizens);
            });
            Assert.Equal(population, pose.Home.TotalPopulation);
            Assert.Equal(musterBefore - 3, SettlementRaidResolver.MusterOf(pose.Home));

            // The rare sweep that places every Full citizen on the town's ground leaves them where they are: away.
            pose.Home.SyncCitizenSpawns();
            Assert.All(expected, p => Assert.False(p.Spawned));
            Assert.Same(map, pose.Home.InteriorMap);
        }

        [Fact]
        public void A_raid_on_the_town_while_the_party_is_away_neither_musters_nor_kills_it()
        {
            Pose pose = NewWorld();
            (Faction band, Settlement camp) = Band(pose, 400, "Horde");
            List<Pawn> sent = PunitiveStrike.AbleFighters(pose.Home);
            Strike(pose, camp, sent.Count);

            for (int i = 0; i < 4; i++)
            {
                Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 3000f, faction = band, forced = true });
            }
            Assert.All(sent, p => Assert.False(p.Dead));
        }

        [Fact]
        public void The_party_carries_food_for_the_round_trip_from_the_granary_and_marches_without_it_if_there_is_none()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 40);
            ThingDef ration = SettlementLarder.ProvisionDef()!;
            pose.Home.SetStoreCount(ration, pose.Home.StoreCountOf(ration) + 500);
            float before = SettlementLarder.StoredNutrition(pose.Home);
            StrikeParty party = Strike(pose, camp, 2);
            float days = (party.ArriveTick - party.DepartTick) / (float)GenDate.TicksPerDay;
            float taken = before - SettlementLarder.StoredNutrition(pose.Home);
            Assert.InRange(taken, 2 * 2 * days * PunitiveStrike.NutritionPerHeadPerDay - 0.001f, before);

            Pose hungry = NewWorld("2");
            (_, Settlement hungryCamp) = Band(hungry, 40);
            foreach (KeyValuePair<ThingDef, int> kv in hungry.Home.Stores.ToList()) hungry.Home.SetStoreCount(kv.Key, 0);
            StrikeParty unfed = Strike(hungry, hungryCamp, 2);
            Assert.Equal(0f, unfed.Provisioned);
            Assert.True(PunitiveStrike.PartyStrength(unfed.Living, 0f) < PunitiveStrike.PartyStrength(unfed.Living, 1f));
        }

        [Fact]
        public void The_survivors_come_home_after_the_march_back_and_take_their_places_again()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 400, "Horde");
            Open(pose);
            StrikeParty party = Strike(pose, camp, 4);
            Assert.True(party.ReturnTick > party.ArriveTick && party.ArriveTick > party.DepartTick);

            MarchOut(pose, party);
            Assert.True(party.Arrived);
            Assert.False(party.Finished);
            List<Pawn> survivors = party.Living.ToList();
            Assert.All(survivors, p => Assert.True(p.Suspended));

            MarchHome(pose, party);
            Assert.True(party.Finished);
            Assert.Null(PunitiveStrike.PartyFrom(pose.Home.tile));
            Assert.All(survivors.Where(p => !p.Dead), p =>
            {
                Assert.False(p.Suspended);
                Assert.True(p.Spawned, p.Label + " did not come back onto the town's ground");
            });
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label.EndsWith(camp.name));
        }

        // ---- the fight ----

        /// <summary>The whole muster of a provisioned town against a camp of fifteen, eight times over on eight days so
        /// each fight draws its own stream: the camp is burned in all but a rare unlucky fight, and once it is, its
        /// band is gone from the world and its raids stop.</summary>
        [Fact]
        public void A_strong_party_against_a_small_camp_burns_it_and_its_raids_stop()
        {
            int burned = 0;
            for (int trial = 0; trial < 8; trial++)
            {
                Pose pose = NewWorld();
                (Faction band, Settlement camp) = Band(pose, 15, "Band" + trial);
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + trial * GenDate.TicksPerDay);
                Stock(pose);
                Assert.True(CanFire(pose));
                int able = PunitiveStrike.AbleFighters(pose.Home).Count;
                StrikeParty party = Strike(pose, camp, able);
                float ours = PunitiveStrike.PartyStrength(party.Living, party.Provisioned);
                float theirs = PunitiveStrike.CampStrength(camp);
                Assert.True(ours > 3f * theirs, "party " + ours + " (" + able + " fighters) against camp " + theirs);

                MarchOut(pose, party);
                if (!party.CampBroken)
                {
                    Assert.Contains(camp, pose.World.worldObjects);
                    continue;
                }
                burned++;
                Assert.DoesNotContain(camp, pose.World.worldObjects);
                Assert.True(band.defeated);
                Assert.False(CanFire(pose), "the burned camp's band still raids");
                Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Strike:"));

                MarchHome(pose, party);
                Assert.Contains(Find.LetterStack.LettersListForReading,
                    l => l.label == "Camp burned: " + camp.name || l.label == "Strike beaten off: " + camp.name);
            }
            Assert.True(burned >= 7, "the camp was broken in only " + burned + " of 8 strikes");
        }

        /// <summary>A camp burned by a people who owe us blood pays the debt back, by name, in the letter the party
        /// brings home and in the chronicle (lane L3, <see cref="BloodLedger"/>).</summary>
        [Fact]
        public void A_burned_camp_avenges_the_dead_its_band_owed()
        {
            for (int trial = 0; trial < 8; trial++)
            {
                Pose pose = NewWorld();
                (Faction band, Settlement camp) = Band(pose, 15, "Band" + trial);
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + trial * GenDate.TicksPerDay);
                Stock(pose);
                BloodLedger blood = Find.Storyteller.raidAftermath.Blood;
                blood.CreditOurDead(band, 2, new[] { "Grimshaw", "Tamsin" }, Find.TickManager.TicksGame);
                StrikeParty party = Strike(pose, camp, PunitiveStrike.AbleFighters(pose.Home).Count);

                MarchOut(pose, party);
                if (!party.CampBroken)
                {
                    Assert.True(blood.Owed(band) >= 2, "a lost fight settles nothing");
                    continue;
                }
                Assert.Equal(0, blood.Owed(band));
                Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Avenged: the burning of their camp at " + camp.name, System.StringComparison.Ordinal));

                MarchHome(pose, party);
                Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "Camp burned: " + camp.name);
                Assert.Contains("Grimshaw", letter.text, System.StringComparison.Ordinal);
                Assert.Contains("Avenged:", letter.text, System.StringComparison.Ordinal);
                return;
            }
            Assert.Fail("no camp was burned in eight strikes");
        }

        /// <summary>Fills the town's granary with enough rations for any march here.</summary>
        private static void Stock(Pose pose)
        {
            ThingDef ration = SettlementLarder.ProvisionDef()!;
            pose.Home.SetStoreCount(ration, pose.Home.StoreCountOf(ration) + 2000);
        }

        /// <summary>Over a dozen strikes, each on its own day so each fight draws its own stream: a party of two
        /// against a band of a hundred and fifty loses more than it kills, and almost always loses.</summary>
        [Fact]
        public void A_weak_party_against_a_strong_camp_loses_more_than_it_kills()
        {
            int ourDead = 0, theirDead = 0, beaten = 0;
            for (int trial = 0; trial < 12; trial++)
            {
                Pose pose = NewWorld();
                (_, Settlement camp) = Band(pose, 150, "Horde" + trial);
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + trial * GenDate.TicksPerDay);
                StrikeParty party = Strike(pose, camp, 2);
                Assert.True(PunitiveStrike.PartyStrength(party.Living, party.Provisioned) < PunitiveStrike.CampStrength(camp) / 3f);
                MarchOut(pose, party);
                ourDead += party.OurDead;
                theirDead += party.TheirDead;
                if (party.Result == StrikeResult.BeatenOff) beaten++;
                Assert.Contains(camp, pose.World.worldObjects);
            }
            Assert.True(ourDead > theirDead, "we lost " + ourDead + " and killed " + theirDead);
            Assert.True(beaten >= 10, "beaten off only " + beaten + " times in 12");
        }

        [Fact]
        public void Losses_fall_on_both_sides_and_come_off_the_bands_own_count()
        {
            int ourDead = 0, theirDead = 0, wounded = 0;
            for (int trial = 0; trial < 8; trial++)
            {
                Pose pose = NewWorld();
                (_, Settlement camp) = Band(pose, 60, "Band" + trial);
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + trial * GenDate.TicksPerDay);
                int campBefore = camp.TotalPopulation;
                int homeBefore = pose.Home.TotalPopulation;
                int able = PunitiveStrike.AbleFighters(pose.Home).Count;
                StrikeParty party = Strike(pose, camp, able);
                MarchOut(pose, party);

                Assert.Equal(homeBefore - party.OurDead, pose.Home.TotalPopulation);
                if (!party.CampBroken) Assert.Equal(campBefore - party.TheirDead, camp.TotalPopulation);
                Assert.True(party.OurDead > 0 || party.TheirDead > 0, "a fight that cost nobody anything");
                ourDead += party.OurDead;
                theirDead += party.TheirDead;

                // The wounded walk home with a dressed cut, not a bleeding one.
                Assert.InRange(party.Wounded, 0, party.Living.Count);
                List<Pawn> hurt = party.Living.Where(p => p.health.hediffSet.GetHediffs<global::SimWorld.Health.Hediff_Injury>().Any()).ToList();
                Assert.True(hurt.Count >= party.Wounded, "wounded " + party.Wounded + ", hurt " + hurt.Count + ": " + string.Join("; ", party.Living.Select(p => p.Label + "=" + string.Join(",", p.health.hediffSet.hediffs.Select(h => h.def.defName)))));
                Assert.All(hurt, p => Assert.Equal(0f, p.health.hediffSet.BleedRateTotal));
                wounded += party.Wounded;
            }
            Assert.True(ourDead > 0, "the camp never killed any of ours");
            Assert.True(theirDead > 0, "the party never killed any of theirs");
            Assert.True(wounded > 0, "nobody came home wounded");
        }

        [Fact]
        public void A_struck_band_is_not_made_friendlier_and_a_truce_it_was_paid_is_broken()
        {
            Pose pose = NewWorld();
            (Faction band, Settlement camp) = Band(pose, 400, "Horde");
            band.GrantTruce(pose.Player, GenDate.TicksPerYear);
            int goodwill = pose.Player.GoodwillWith(band);
            StrikeParty party = Strike(pose, camp, 1);
            MarchOut(pose, party);

            Assert.False(band.InTruceWith(pose.Player));
            Assert.True(band.GoodwillWith(pose.Player) <= goodwill);
            Assert.True(band.HostileTo(pose.Player));
        }

        [Fact]
        public void A_camp_gone_before_the_party_arrives_is_not_fought_and_the_party_comes_home()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 40);
            StrikeParty party = Strike(pose, camp, 2);
            Assert.True(WarBand.Abandon(camp));

            MarchOut(pose, party);
            Assert.Equal(StrikeResult.CampGone, party.Result);
            Assert.Equal(0, party.OurDead);
            MarchHome(pose, party);
            Assert.Equal(2, party.Living.Count);
            Assert.All(party.Living, p => Assert.False(p.Suspended));
        }

        // ---- the god view ----

        [Fact]
        public void The_view_offers_exactly_the_strikes_the_command_accepts_with_its_reasons()
        {
            Pose pose = NewWorld();
            (_, Settlement near) = Band(pose, 40, "Near", 2);
            (_, Settlement other) = Band(pose, 60, "Other", 4);

            AssertViewMatchesCommand(pose);
            GodViewSnapshot before = GodViewSnapshot.Capture();
            Assert.Contains(before.StrikeOptions, o => o.CampTile == near.tile && o.CanStrike && o.Reason == "");
            StrikeOptionView row = before.StrikeOptions.First(o => o.CampTile == near.tile);
            Assert.Equal(PunitiveStrike.AbleFighters(pose.Home).Count, row.AbleFighters);
            Assert.Equal(PunitiveStrike.FightingMenAt(near), row.FightingMen);

            Strike(pose, near, 1);
            AssertViewMatchesCommand(pose);
            GodViewSnapshot after = GodViewSnapshot.Capture();
            Assert.All(after.StrikeOptions.Where(o => o.FromTile == pose.Home.tile), o => Assert.False(o.CanStrike));
            Assert.Single(after.StrikesUnderway);
            Assert.Equal(near.tile, after.StrikesUnderway[0].CampTile);
            Assert.Contains(after.StrikeOptions, o => o.CampTile == other.tile);
        }

        /// <summary>For every settlement in the world: the command accepts a party of one exactly when the view lists
        /// the camp as strikeable, and where the view lists a camp it cannot strike, the reasons are the same words.
        /// Probed on a copy of the question, never by launching: the refusal is asked of the one shared rule.</summary>
        private static void AssertViewMatchesCommand(Pose pose)
        {
            IReadOnlyList<StrikeOptionView> options = GodViewSnapshot.Capture().StrikeOptions;
            foreach (Settlement s in pose.World.Settlements.ToList())
            {
                string? refusal = PunitiveStrike.Refusal(pose.Home, s, pose.Player, 1);
                StrikeOptionView? row = options.FirstOrDefault(o => o.FromTile == pose.Home.tile && o.CampTile == s.tile);
                if (refusal == null)
                {
                    Assert.NotNull(row);
                    Assert.True(row!.CanStrike);
                }
                else if (row != null)
                {
                    Assert.False(row.CanStrike);
                    Assert.Equal(refusal, row.Reason);
                    Assert.Equal(refusal, GodCommands.StrikeCamp(pose.Home.tile, s.tile, 1).Reason);
                }
            }
        }

        // ---- save and load ----

        private static FactionDef Tribe => DefDatabase<FactionDef>.GetNamed("TribalCivilization");

        /// <summary>A people whose caravans sell copper ore and tin keeps them in its camps: a party that burns one of its
        /// camps carries some home, and they are in the town's stores when it gets there (<see cref="Plunder"/>).</summary>
        [Fact]
        public void A_burned_camp_of_an_ore_trading_people_sends_its_ore_home_with_the_party()
        {
            ThingDef copper = DefDatabase<ThingDef>.GetNamed("CopperOre");
            ThingDef tin = DefDatabase<ThingDef>.GetNamed("Tin");
            int burned = 0;
            for (int trial = 0; trial < 6; trial++)
            {
                Pose pose = NewWorld();
                (_, Settlement camp) = Band(pose, 12, "Ore" + trial, def: Tribe);
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + trial * GenDate.TicksPerDay);
                Stock(pose);
                int copperBefore = pose.Home.StoreCountOf(copper), tinBefore = pose.Home.StoreCountOf(tin);
                StrikeParty party = Strike(pose, camp, PunitiveStrike.AbleFighters(pose.Home).Count);
                MarchOut(pose, party);
                if (party.Result != StrikeResult.CampBurned)
                {
                    Assert.Empty(party.Spoil);
                    continue;
                }
                burned++;
                Assert.Contains(party.Spoil, s => s.Def == copper || s.Def == tin);
                Assert.Equal(copperBefore, pose.Home.StoreCountOf(copper));

                MarchHome(pose, party);
                int copperGot = pose.Home.StoreCountOf(copper) - copperBefore, tinGot = pose.Home.StoreCountOf(tin) - tinBefore;
                Assert.True(copperGot + tinGot > 0, "the party came home with no ore");
                Assert.Contains(Find.LetterStack.LettersListForReading,
                    l => l.label == "Camp burned: " + camp.name && l.text.Contains("carried home"));
            }
            Assert.True(burned >= 5, "only " + burned + " of 6 strikes burned the camp");
        }

        [Fact]
        public void A_bigger_camp_holds_more_and_fewer_carriers_bring_home_less_and_a_people_that_trades_nothing_yields_nothing()
        {
            int Units(int campPeople, int carriers) => Plunder.Take(Tribe, campPeople, carriers, new RandomStream(5))
                .Where(s => s.Def != EconomyThingDefOf.Silver).Sum(s => s.Count);

            Assert.True(Units(20, 40) > Units(5, 40), "a camp of 20 held no more than a camp of 5");
            Assert.True(Units(20, 2) < Units(20, 40), "two carriers brought home as much as forty");
            Assert.True(Units(20, 2) <= 2 * Plunder.CarryUnitsPerFighter);
            Assert.True(Units(5, 40) <= 5 * Plunder.HeldUnitsPerCampMember);
            Assert.DoesNotContain(Plunder.Take(Reavers, 20, 40, new RandomStream(5)), s => s.Def != EconomyThingDefOf.Silver);
        }

        /// <summary>Men on foot take what is worth carrying: the spoil of a small party is its most valuable goods, not
        /// its logs.</summary>
        [Fact]
        public void A_small_party_takes_the_most_valuable_goods_first()
        {
            List<(ThingDef Def, int Count)> spoil = Plunder.Take(Tribe, 30, 1, new RandomStream(9))
                .Where(s => s.Def != EconomyThingDefOf.Silver).ToList();
            Assert.NotEmpty(spoil);
            Assert.DoesNotContain(spoil, s => s.Def.defName == "WoodLog");
        }

        [Fact]
        public void Scribe_round_trip_between_the_fight_and_the_return_keeps_the_spoil()
        {
            ThingDef copper = DefDatabase<ThingDef>.GetNamed("CopperOre");
            for (int trial = 0; trial < 6; trial++)
            {
                Pose pose = NewWorld();
                (_, Settlement camp) = Band(pose, 12, "Kept" + trial, def: Tribe);
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + trial * GenDate.TicksPerDay);
                Stock(pose);
                StrikeParty party = Strike(pose, camp, PunitiveStrike.AbleFighters(pose.Home).Count);
                MarchOut(pose, party);
                if (party.Result != StrikeResult.CampBurned) continue;
                var spoil = party.Spoil.ToList();
                int homeTile = pose.Home.tile;

                string xml = Scribe.SaveToString(pose.Game, "game");
                Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
                Assert.Empty(errors);
                StrikeParty again = loaded.World!.worldObjects.OfType<StrikeParty>().Single();
                Assert.Equal(spoil.Select(s => (s.Def.defName, s.Count)), again.Spoil.Select(s => (s.Def.defName, s.Count)));

                Settlement home = loaded.World.worldObjects.OfType<Settlement>().Single(s => s.tile == homeTile);
                int before = home.StoreCountOf(copper);
                var loadedPose = new Pose { Game = loaded, World = loaded.World, Player = Find.FactionManager.OfPlayer!, Home = home };
                MarchHome(loadedPose, again);
                int expected = spoil.Where(s => s.Def == copper).Sum(s => s.Count);
                Assert.Equal(before + expected, home.StoreCountOf(copper));
                return;
            }
            Assert.Fail("no strike burned its camp in 6 trials");
        }

        [Fact]
        public void Scribe_round_trip_mid_march_keeps_the_party_and_it_still_fights_and_comes_home()
        {
            Pose pose = NewWorld();
            (_, Settlement camp) = Band(pose, 30);
            int able = PunitiveStrike.AbleFighters(pose.Home).Count;
            StrikeParty party = Strike(pose, camp, able);
            List<int> ids = party.Living.Select(p => p.thingIDNumber).ToList();
            int homeTile = pose.Home.tile, campTile = camp.tile;
            Find.TickManager.DebugSetTicksGame(party.DepartTick + (party.ArriveTick - party.DepartTick) / 2);

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            StrikeParty again = loaded.World!.worldObjects.OfType<StrikeParty>().Single();
            Assert.NotSame(party, again);
            Assert.Equal(homeTile, again.FromTile);
            Assert.Equal(campTile, again.CampTile);
            Assert.Equal(party.ArriveTick, again.ArriveTick);
            Assert.Equal(party.ReturnTick, again.ReturnTick);
            Assert.Equal(party.Sent, again.Sent);
            Assert.Equal(party.Provisioned, again.Provisioned);
            Assert.Equal(party.Band!.name, again.Band!.name);
            Assert.Equal(ids, again.Living.Select(p => p.thingIDNumber).ToList());

            Settlement home = loaded.World.worldObjects.OfType<Settlement>().Single(s => s.tile == homeTile);
            Assert.All(again.Living, p =>
            {
                Assert.True(p.Suspended);
                Assert.Contains(p, home.Citizens);
            });
            Assert.Same(again, PunitiveStrike.PartyFrom(homeTile));

            var loadedPose = new Pose { Game = loaded, World = loaded.World, Player = Find.FactionManager.OfPlayer!, Home = home };
            MarchOut(loadedPose, again);
            Assert.NotEqual(StrikeResult.Pending, again.Result);
            Assert.NotEqual(StrikeResult.CampGone, again.Result);
            MarchHome(loadedPose, again);
            Assert.True(again.Finished);
            Assert.All(again.Living, p => Assert.False(p.Suspended));
        }
    }
}
