using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// Bad blood between close neighbours (<see cref="BorderFriction"/>, backlog 102 and 112). The analogue is the
    /// Neolithic and Bronze Age village and its neighbours: competing for grazing, game and water, they soured into
    /// cattle raids and killings unless they kept in touch through markets, gifts and truce days. Behaviour is pinned as
    /// bands and trends, never as the tuned literals.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BorderFrictionTests : ContentTestBase
    {
        public BorderFrictionTests(CoreContentFixture content) : base(content)
        {
        }

        private static FactionDef PlayerDef => DefDatabase<FactionDef>.GetNamed("PlayerCivilization");
        private static FactionDef TribalDef => DefDatabase<FactionDef>.GetNamed("TribalCivilization");
        private static FactionDef ReaverDef => DefDatabase<FactionDef>.GetNamed("RoughOutlanders");

        // ---- a bare world: no grid, so every town is a neighbour of every other ----

        private static Faction BareWorld(int ourPeople = 30)
        {
            Find.FactionManager = new FactionManager();
            Find.World = new CoreWorld();
            Find.LetterStack = new LetterStack();
            var player = new Faction(PlayerDef, "Us", "F_Us");
            Find.FactionManager.Add(player);
            Find.World.factions.Add(player);
            Find.World.worldObjects.Add(Town(player, "Home", 10, ourPeople));
            return player;
        }

        private static CoreSettlement Town(Faction faction, string name, int tile, int people)
        {
            var s = new CoreSettlement(SimWorld.World.WorldObjectDefOf.Settlement, tile, faction, name, 0);
            s.AddStatisticalPeople(people);
            return s;
        }

        /// <summary>A tribal neighbour whose overlap with us lies in [<paramref name="min"/>, <paramref name="max"/>],
        /// found by trying names, at <paramref name="goodwill"/>.</summary>
        private static Faction Neighbour(Faction player, float min, float max, int goodwill = 0, int people = 30, FactionDef? def = null)
        {
            for (int i = 0; i < 1000; i++)
            {
                var them = new Faction(def ?? TribalDef, "Tribe" + i, "F_Tribe" + i);
                float overlap = BorderFriction.Overlap(player, them);
                if (overlap < min || overlap > max) continue;
                Find.FactionManager.Add(them);
                Find.World!.factions.Add(them);
                Find.World.worldObjects.Add(Town(them, them.name + " village", 20 + i, people));
                if (!them.IsPermanentEnemy) player.SetRelationDirect(them, Faction.KindFromGoodwill(goodwill), goodwill);
                else player.TryMakeInitialRelationsWith(them, new RandomStream(1));
                return them;
            }
            throw new InvalidOperationException("no name gave an overlap in the band");
        }

        /// <summary>Runs the faction manager's own tick (drift, friction, the world's diplomacy) over
        /// <paramref name="days"/> days, calling <paramref name="eachDay"/> at the start of each; stops early when
        /// <paramref name="until"/> holds. Returns the days run.</summary>
        private static int RunDays(int days, Func<bool>? until = null, Action<int>? eachDay = null)
        {
            int perDay = GenDate.TicksPerDay / Faction.GoodwillCheckInterval;
            // Line the clock up on a check tick, so the drift and the daily friction both fall on the steps below.
            int now = Find.TickManager.TicksGame;
            int aligned = (now + Faction.GoodwillCheckInterval - 1) / Faction.GoodwillCheckInterval * Faction.GoodwillCheckInterval;
            if (aligned != now) Find.TickManager.DebugSetTicksGame(aligned);
            for (int d = 1; d <= days; d++)
            {
                eachDay?.Invoke(d);
                for (int k = 0; k < perDay; k++)
                {
                    Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + Faction.GoodwillCheckInterval);
                    Find.FactionManager.FactionManagerTick();
                }
                if (until != null && until()) return d;
            }
            return days;
        }

        private static List<Letter> Letters() => Find.LetterStack.LettersListForReading.ToList();

        // ---- the pieces ----

        [Fact]
        public void Friction_is_full_close_by_fades_with_distance_and_is_gone_past_a_war_partys_march()
        {
            Assert.Equal(1f, BorderFriction.Closeness(0f));
            Assert.Equal(1f, BorderFriction.Closeness(BorderFriction.FullFrictionDays));
            Assert.Equal(0f, BorderFriction.Closeness(BorderFriction.FrictionReachDays));
            Assert.Equal(0f, BorderFriction.Closeness(float.PositiveInfinity));
            float last = 1f;
            for (float d = 0f; d <= BorderFriction.FrictionReachDays; d += 0.5f)
            {
                float c = BorderFriction.Closeness(d);
                Assert.True(c <= last, "closeness never rises with distance");
                last = c;
            }
            // A people too far to quarrel with us is too far to raid us on foot.
            Assert.True(BorderFriction.FrictionReachDays <= RaidReach.NeolithicMaxTravelDays);
        }

        [Fact]
        public void The_more_people_on_both_sides_the_more_they_meet_up_to_a_ceiling()
        {
            Assert.Equal(0f, BorderFriction.Crowding(0, 30));
            Assert.Equal(0f, BorderFriction.Crowding(30, 0));
            Assert.True(BorderFriction.Crowding(20, 20) < BorderFriction.Crowding(40, 20));
            Assert.True(BorderFriction.Crowding(40, 20) < BorderFriction.Crowding(40, 40));
            Assert.Equal(BorderFriction.MaxCrowding, BorderFriction.Crowding(5000, 5000));
        }

        [Fact]
        public void Each_pair_has_its_own_fixed_overlap_inside_the_band()
        {
            var player = new Faction(PlayerDef, "Us", "F_Us");
            var seen = new HashSet<int>();
            for (int i = 0; i < 50; i++)
            {
                var them = new Faction(TribalDef, "T" + i, "F_T" + i);
                float o = BorderFriction.Overlap(player, them);
                Assert.InRange(o, BorderFriction.MinOverlap, BorderFriction.MaxOverlap);
                Assert.Equal(o, BorderFriction.Overlap(player, them));
                seen.Add((int)(o * 10));
            }
            Assert.True(seen.Count >= 5, "overlap differs from pair to pair, so not every neighbour sours alike");
        }

        [Fact]
        public void Contact_stops_friction_for_a_while_and_it_comes_back_slowly()
        {
            Assert.Equal(0f, BorderFriction.ContactFactor(0f));
            Assert.Equal(0f, BorderFriction.ContactFactor(BorderFriction.ContactGraceDays));
            float mid = BorderFriction.ContactFactor(BorderFriction.ContactGraceDays + BorderFriction.ContactFadeDays / 2f);
            Assert.InRange(mid, 0.1f, 0.9f);
            Assert.Equal(1f, BorderFriction.ContactFactor(BorderFriction.ContactGraceDays + BorderFriction.ContactFadeDays + 1f));
        }

        // ---- the slide ----

        [Fact]
        public void An_untended_close_neighbour_sours_into_enmity_within_the_first_age_or_two()
        {
            Faction player = BareWorld();
            Faction them = Neighbour(player, 0.95f, 1.05f, goodwill: 0);

            int days = RunDays(400, () => them.HostileTo(player));

            Assert.True(them.HostileTo(player), "a close neighbour nobody keeps in touch with ends hostile");
            // From the middle of the starting range, an average neighbour of a founding band's size turns within a
            // band of days: weeks of warning, but inside the first age or two (a game year is 60 days).
            Assert.InRange(days, 40, 150);
        }

        [Fact]
        public void Quarrels_alone_take_a_neighbour_to_enmity_and_no_further()
        {
            // Grazing disputes make raiders, not wars of extermination: once relations reach the line where raids
            // start, friction stops pushing. Before, a town left alone slid on to -100 with every neighbour.
            Faction player = BareWorld();
            Faction them = Neighbour(player, 0.95f, 1.05f, goodwill: 0);

            int lowest = int.MaxValue;
            bool hostile = false;
            RunDays(300, eachDay: _ =>
            {
                int g = player.GoodwillWith(them);
                if (g < lowest) lowest = g;
                hostile |= them.HostileTo(player);
            });

            Assert.True(hostile, "the slide still reaches open enmity");
            Assert.True(lowest >= BorderFriction.HostileGoodwill - 1, "friction pushed relations to " + lowest + ", past the raiding line");
        }

        [Fact]
        public void A_town_quarrels_with_two_neighbours_at_once_not_the_whole_region()
        {
            Faction player = BareWorld();
            var all = new List<Faction>();
            // Disjoint bands, so each is a different people.
            float[] lo = { 0.85f, 0.95f, 1.05f, 1.15f };
            for (int i = 0; i < lo.Length; i++) all.Add(Neighbour(player, lo[i], lo[i] + 0.09f, goodwill: 0));

            RunDays(250);

            int soured = all.Count(f => player.GoodwillWith(f) <= BorderFriction.WarnGoodwill);
            Assert.Equal(BorderFriction.MaxQuarrels, soured);
            Assert.All(all.Where(f => player.GoodwillWith(f) > BorderFriction.WarnGoodwill),
                f => Assert.True(player.GoodwillWith(f) >= 0, f.name + " soured while two quarrels were already running"));
        }

        [Fact]
        public void A_war_with_a_neighbour_takes_one_of_the_two_places()
        {
            Faction player = BareWorld();
            Faction atWar = Neighbour(player, 0.95f, 1.05f, goodwill: 0);
            player.SetRelationDirect(atWar, FactionRelationKind.Hostile, -100);
            DiplomacyActions.DeclareWar(player, atWar, "a test");
            Assert.True(player.WarWith(atWar));
            var others = new List<Faction>();
            float[] lo = { 0.80f, 1.10f, 1.25f };
            for (int i = 0; i < lo.Length; i++) others.Add(Neighbour(player, lo[i], lo[i] + 0.09f, goodwill: 0));

            RunDays(250);

            Assert.Equal(BorderFriction.MaxQuarrels - 1, others.Count(f => player.GoodwillWith(f) <= BorderFriction.WarnGoodwill));
        }

        [Fact]
        public void A_neighbour_whose_life_overlaps_ours_little_sours_more_slowly()
        {
            Faction player = BareWorld();
            Faction close = Neighbour(player, 1.35f, 1.5f, goodwill: 0);
            Faction apart = Neighbour(player, 0.5f, 0.6f, goodwill: 0);
            int closeDays = RunDays(400, () => close.HostileTo(player));
            Assert.True(close.HostileTo(player));
            Assert.False(apart.HostileTo(player), "the neighbour that competes less is still not hostile when the other turns");
            Assert.True(player.GoodwillWith(apart) > player.GoodwillWith(close));
            Assert.True(closeDays < 150);
        }

        [Fact]
        public void A_people_far_away_feels_nothing_and_a_town_trading_every_month_keeps_the_peace()
        {
            Faction player = BareWorld();
            Faction them = Neighbour(player, 0.95f, 1.5f, goodwill: 0);

            // A caravan about once a month, and the town trades with it.
            RunDays(200, eachDay: d =>
            {
                if (d % 30 == 1) TradeTrust.RecordTrade(player, them, 400f);
            });

            Assert.False(them.HostileTo(player), "steady trade keeps a close neighbour from souring");
            Assert.True(player.GoodwillWith(them) > BorderFriction.WarnGoodwill, "and it never even came near a warning");
            Assert.DoesNotContain(Letters(), l => l.label == BorderFriction.FirstWarningLabel(them));
        }

        [Fact]
        public void A_gift_is_contact_too()
        {
            Faction player = BareWorld();
            Faction them = Neighbour(player, 0.95f, 1.5f, goodwill: 0);
            int now = Find.TickManager.TicksGame;
            Assert.Equal(-1, BorderFriction.LastContactTick(player, them));
            TradeTrust.RecordGift(player, them, 40f);
            Assert.Equal(now, BorderFriction.LastContactTick(player, them));
            Assert.Equal(0f, BorderFriction.Calm(player, them, now));
        }

        [Fact]
        public void A_pact_quarters_the_friction_and_an_alliance_ends_it()
        {
            Faction player = BareWorld();
            Faction them = Neighbour(player, 0.95f, 1.5f, goodwill: 60);
            int now = Find.TickManager.TicksGame;
            Assert.Equal(1f, BorderFriction.Calm(player, them, now));

            TreatyDef pact = DefDatabase<TreatyDef>.GetNamed("NonAggressionPact");
            Assert.True(player.SignTreaty(them, pact));
            Assert.Equal(BorderFriction.PactFactor, BorderFriction.Calm(player, them, now), 3);

            TreatyDef alliance = DefDatabase<TreatyDef>.GetNamed("Alliance");
            Assert.True(player.SignTreaty(them, alliance));
            Assert.Equal(0f, BorderFriction.Calm(player, them, now));
            BorderFrictionReading? r = BorderFriction.Read(player, them, Find.World!);
            Assert.Equal(0f, r!.Value.DailyFall);
        }

        [Fact]
        public void Permanent_enemies_peoples_at_war_and_the_defeated_are_not_counted()
        {
            Faction player = BareWorld();
            Faction band = Neighbour(player, 0.5f, 1.5f, def: ReaverDef);
            Assert.False(BorderFriction.Eligible(player, band));

            Faction foe = Neighbour(player, 0.5f, 1.5f, goodwill: -20);
            Assert.True(BorderFriction.Eligible(player, foe));
            Assert.True(DiplomacyActions.DeclareWar(player, foe, "test"));
            Assert.False(BorderFriction.Eligible(player, foe));

            Faction gone = Neighbour(player, 0.5f, 1.5f, goodwill: 0);
            gone.defeated = true;
            Assert.False(BorderFriction.Eligible(player, gone));
        }

        [Fact]
        public void A_people_with_no_town_has_nothing_to_quarrel_over()
        {
            Faction player = BareWorld();
            var homeless = new Faction(TribalDef, "Wanderers", "F_Wanderers");
            Find.FactionManager.Add(homeless);
            player.SetRelationDirect(homeless, FactionRelationKind.Neutral, 0);
            Assert.Null(BorderFriction.Read(player, homeless, Find.World!));
            RunDays(60);
            Assert.True(player.GoodwillWith(homeless) >= 0);
        }

        // ---- what the player is told ----

        [Fact]
        public void A_slide_brings_two_warnings_at_most_and_both_say_how_long_is_left()
        {
            Faction player = BareWorld();
            Faction them = Neighbour(player, 1.2f, 1.5f, goodwill: 0);

            RunDays(400, () => them.HostileTo(player));
            Assert.True(them.HostileTo(player));

            List<Letter> about = Letters().Where(l => l.label.Contains(them.name)).ToList();
            Assert.Equal(2, about.Count);
            Assert.Equal(BorderFriction.FirstWarningLabel(them), about[0].label);
            Assert.Equal(BorderFriction.LastWarningLabel(them), about[1].label);
            foreach (Letter l in about)
            {
                Assert.Contains("goodwill", l.text);
                Assert.Contains("count us enemies in about", l.text);
            }
            // No treasury in a bare world: the last warning cannot offer to pay, so it is a plain letter.
            Assert.IsNotType<ChoiceLetter>(about[1]);

            // Once hostile, the slide goes on without more letters: the raid letter says why.
            RunDays(60);
            Assert.Equal(2, Letters().Count(l => l.label.Contains(them.name)));
        }

        [Fact]
        public void A_raid_by_a_soured_neighbour_names_the_quarrels_dated_from_the_first()
        {
            Faction player = BareWorld();
            Faction them = Neighbour(player, 1.2f, 1.5f, goodwill: -10);
            RunDays(3);
            FactionGrievance? first = Grievances.Against(player, them);
            Assert.NotNull(first);
            Assert.Equal(GrievanceKind.BorderQuarrels, first!.kind);
            int firstTick = first.tick;

            RunDays(40);
            FactionGrievance later = Grievances.Against(player, them)!;
            Assert.Equal(GrievanceKind.BorderQuarrels, later.kind);
            Assert.Equal(firstTick, later.tick);
            Assert.Contains("quarrelling over the same land", later.ActAndWhen(Find.TickManager.TicksGame));
        }

        // ---- in a real world: the raid, the offer, the save ----

        /// <summary>A tribal people with a village a short march from the player's seat, past its first raiding day.</summary>
        private static Faction TribalNeighbour(ChoicePose pose, int goodwill, float minOverlap = 1.2f)
        {
            for (int i = 0; i < 1000; i++)
            {
                var them = new Faction(TribalDef, "Hill Folk " + i, "F_HillFolk" + i);
                if (BorderFriction.Overlap(pose.Player, them) < minOverlap) continue;
                Find.FactionManager.Add(them);
                pose.World.factions.Add(them);
                pose.Player.SetRelationDirect(them, Faction.KindFromGoodwill(goodwill), goodwill);
                int tile = NearTile(pose, pose.Home.tile);
                var s = new CoreSettlement(SimWorld.World.WorldObjectDefOf.Settlement, tile, them, them.name + " village", 0);
                s.AddStatisticalPeople(30);
                pose.World.worldObjects.Add(s);
                return them;
            }
            throw new InvalidOperationException("no name gave an overlap in the band");
        }

        private static int NearTile(ChoicePose pose, int from)
        {
            var taken = new HashSet<int>(pose.World.Settlements.Select(s => s.tile));
            var grid = pose.World.grid;
            int best = -1;
            float bestDays = float.MaxValue;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (taken.Contains(b) || grid.Tiles[b].WaterCovered) continue;
                if (!RaidReach.TryTravelDaysBetween(from, b, SeaReach.Coastal, out float d) || d < 0.3f) continue;
                if (d < bestDays)
                {
                    bestDays = d;
                    best = b;
                }
            }
            Assert.True(best >= 0);
            return best;
        }

        [Fact]
        public void A_neighbour_soured_this_way_can_raid()
        {
            ChoicePose pose = ChoicePose.New();
            Faction them = TribalNeighbour(pose, goodwill: -50);
            BorderFrictionReading reading = BorderFriction.Read(pose.Player, them, pose.World)!.Value;
            Assert.True(reading.TravelDays >= 0f && reading.TravelDays < BorderFriction.FrictionReachDays);
            Assert.Equal(BorderFriction.Closeness(reading.TravelDays), reading.Closeness);
            Assert.True(reading.NetFall > 0f);

            RunDays(200, () => them.HostileTo(pose.Player));
            Assert.True(them.HostileTo(pose.Player));
            if (!FactionRaidRules.CanRaidYet(them)) Find.TickManager.DebugSetTicksGame((them.def.earliestRaidDays + 1) * GenDate.TicksPerDay);

            Faction? raider = Find.FactionManager.RandomEnemyFaction(validator: f =>
                FactionRaidRules.CanRaidYet(f) && RaidReach.CanRaid(f, pose.Civ) && !IncidentWorker_RaidEnemy.Sworn(f));
            Assert.Same(them, raider);
        }

        [Fact]
        public void The_last_warning_offers_to_pay_for_the_harm_and_paying_mends_it_from_the_stores()
        {
            ChoicePose pose = ChoicePose.New();
            Faction them = TribalNeighbour(pose, goodwill: BorderFriction.LastWarnGoodwill + 2);
            ThingDef silver = EconomyThingDefOf.Silver!;
            pose.Home.AddStore(silver, 2000);

            RunDays(30, () => BorderCompensationTerms.AnyOpenOffer(them));
            QuestPart_BorderCompensation? offer = BorderCompensationTerms.OpenOffer(them);
            Assert.NotNull(offer);
            ChoiceLetter letter = Assert.IsType<ChoiceLetter>(Find.LetterStack.LettersListForReading.Last());
            Assert.Equal(BorderFriction.LastWarningLabel(them), letter.label);
            Assert.Contains(letter.choices, c => c.label == BorderCompensationTerms.PayLabel);
            Assert.Contains(letter.choices, c => c.label == BorderCompensationTerms.RefuseLabel);
            Assert.Contains(offer!.price.ToString(System.Globalization.CultureInfo.InvariantCulture) + " silver's worth", letter.text);
            Assert.Contains("If you refuse:", letter.text);

            int coins = pose.Home.StoreCountOf(silver);
            int before = pose.Player.GoodwillWith(them);
            offer.quest.Accept();

            Assert.True(offer.paid);
            Assert.Equal(coins - offer.price, pose.Home.StoreCountOf(silver));
            Assert.True(pose.Player.GoodwillWith(them) > before, "the harm paid for raises their goodwill");
            Assert.Equal(Find.TickManager.TicksGame, BorderFriction.LastContactTick(pose.Player, them));
            int afterPaying = pose.Player.GoodwillWith(them);
            RunDays((int)BorderFriction.ContactGraceDays - 1);
            Assert.True(pose.Player.GoodwillWith(them) >= afterPaying, "the quarrels go quiet for a while once paid for");
        }

        [Fact]
        public void Refusing_or_ignoring_the_offer_hands_nothing_over_and_the_slide_goes_on()
        {
            ChoicePose pose = ChoicePose.New();
            Faction them = TribalNeighbour(pose, goodwill: BorderFriction.LastWarnGoodwill + 2);
            ThingDef silver = EconomyThingDefOf.Silver!;
            pose.Home.AddStore(silver, 2000);
            RunDays(30, () => BorderCompensationTerms.AnyOpenOffer(them));
            QuestPart_BorderCompensation offer = BorderCompensationTerms.OpenOffer(them)!;
            int coins = pose.Home.StoreCountOf(silver);

            offer.quest.Reject();

            Assert.False(offer.paid);
            Assert.Equal(coins, pose.Home.StoreCountOf(silver));
            RunDays(200, () => them.HostileTo(pose.Player));
            Assert.True(them.HostileTo(pose.Player));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_quarrels_the_last_gift_and_the_open_offer()
        {
            ChoicePose pose = ChoicePose.New();
            Faction them = TribalNeighbour(pose, goodwill: BorderFriction.LastWarnGoodwill + 2);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 2000);
            RunDays(30, () => BorderCompensationTerms.AnyOpenOffer(them));
            QuestPart_BorderCompensation offer = BorderCompensationTerms.OpenOffer(them)!;
            pose.Player.RelationWith(them)!.lastGiftTick = 1234;
            BorderFrictionRecord rec = pose.Player.RelationWith(them)!.border!;

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Faction player = loaded.World!.factions.Single(f => f.def.isPlayer);
            Faction again = loaded.World.factions.Single(f => f.loadID == them.loadID);
            FactionRelation rel = player.RelationWith(again)!;
            Assert.Equal(1234, rel.lastGiftTick);
            Assert.NotNull(rel.border);
            Assert.Equal(rec.warned, rel.border!.warned);
            Assert.Equal(rec.lastOfferTick, rel.border.lastOfferTick);
            Assert.Equal(rec.carry, rel.border.carry, 4);
            Assert.Equal(GrievanceKind.BorderQuarrels, Grievances.Against(player, again)!.kind);

            Quest q = loaded.QuestManager.QuestsListForReading.Single(x => x.id == offer.quest.id);
            Assert.Equal(QuestState.NotYetAccepted, q.State);
            QuestPart_BorderCompensation part = q.PartsListForReading.OfType<QuestPart_BorderCompensation>().Single();
            Assert.Equal(offer.price, part.price);
            Assert.Equal(offer.neighbourLoadId, part.neighbourLoadId);
            Assert.Equal(offer.daysToHostile, part.daysToHostile);
        }
    }
}
