using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// An alliance binds both ways (<see cref="AllianceObligation"/>, backlog 83): an ally beset by raiders or at war
    /// calls on us to send fighters, or silver in their place (the Delian League's ships or silver, feudal service or
    /// scutage), and an ally who refuses loses the alliance and its good name. The pose is a real generated world with
    /// every born faction retired, the player's seat with its founding band, an allied civilization camped a short
    /// march away, and a reaver band in reach of it. Expectations read the constants the code uses or compare
    /// outcomes; none pins a tuned literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class AllianceObligationTests : ContentTestBase
    {
        public AllianceObligationTests(CoreContentFixture content) : base(content)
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

        private static AllianceObligation Obligation => Find.Storyteller.allyCalls;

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
            Find.LetterStack = new LetterStack();
            return new Pose { Game = game, World = world, Player = player, Home = home, Civ = game.CivilizationTarget, Reachable = Reachable(world, home.tile) };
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

        private static int FreeTile(Pose pose, int index)
        {
            var taken = new HashSet<int>(pose.World.Settlements.Select(s => s.tile));
            return pose.Reachable.Where(t => !taken.Contains(t)).ElementAt(index);
        }

        private static int Day(float days) => (int)(days * GenDate.TicksPerDay);

        /// <summary>A civilization with a town a short march from ours, at goodwill high enough to ally.</summary>
        private static Faction Civilization(Pose pose, string name, int reachIndex = 1)
        {
            var civ = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), name, "F_" + name);
            Find.FactionManager.Add(civ);
            pose.World.factions.Add(civ);
            pose.Player.SetRelationDirect(civ, FactionRelationKind.Neutral, 50);
            var town = new Settlement(WorldObjectDefOf.Settlement, FreeTile(pose, reachIndex), civ, name + " town", 0);
            town.AddStatisticalPeople(80);
            pose.World.worldObjects.Add(town);
            return civ;
        }

        /// <summary>A reaver band camped near the ally: at war with everyone from its founding, as world generation sets it.</summary>
        private static Faction Band(Pose pose, int reachIndex = 2)
        {
            var band = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Reavers", "F_Reavers");
            Find.FactionManager.Add(band);
            pose.World.factions.Add(band);
            var rand = new RandomStream(7);
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading.ToList())
            {
                if (!ReferenceEquals(f, band)) band.TryMakeInitialRelationsWith(f, rand);
            }
            var camp = new Settlement(WorldObjectDefOf.Settlement, FreeTile(pose, reachIndex), band, "Reaver camp", 0);
            camp.AddStatisticalPeople(40);
            pose.World.worldObjects.Add(camp);
            return band;
        }

        private static void Ally(Pose pose, Faction civ) => Assert.True(pose.Player.SignTreaty(civ, AllianceDefOf.Alliance));

        private static AllyCall Call(Pose pose, Faction ally, Faction foe)
        {
            AllyCall? call = Obligation.Issue(ally, foe, declaredWar: false, pose.Civ);
            Assert.NotNull(call);
            return call!;
        }

        private static ChoiceLetter LetterOf(AllyCall call) => Assert.IsType<ChoiceLetter>(Find.LetterStack.FindByID(call.letterID));

        private static int ChoiceIndex(AllyCall call, AllyCallAnswer answer)
        {
            int i = call.answers.IndexOf(answer);
            Assert.True(i >= 0, answer + " was not offered");
            return i;
        }

        private static GodCommandResult Choose(AllyCall call, AllyCallAnswer answer) =>
            GodCommands.ResolveLetterChoice(call.letterID, ChoiceIndex(call, answer));

        /// <summary>Runs the obligation's own interval tick over <paramref name="days"/> from now.</summary>
        private static void RunDays(Pose pose, float days)
        {
            int start = Find.TickManager.TicksGame;
            int end = start + Day(days);
            for (int t = start - start % Storyteller.IncidentCycleLengthTicks + Storyteller.IncidentCycleLengthTicks; t <= end; t += Storyteller.IncidentCycleLengthTicks)
            {
                Find.TickManager.DebugSetTicksGame(t);
                Obligation.CallTick(t, pose.Civ);
            }
        }

        private static void At(Pose pose, int tick)
        {
            Find.TickManager.DebugSetTicksGame(tick);
            Obligation.CallTick(tick, pose.Civ);
        }

        // ---- when the call comes ----

        [Fact]
        public void An_ally_beset_by_raiders_calls_on_us_within_a_year_but_a_trade_partner_never_does()
        {
            Pose pose = NewWorld();
            Find.TickManager.DebugSetTicksGame(Day(5));
            Faction partner = Civilization(pose, "Partners");
            Band(pose);
            TreatyDef trade = DefDatabase<TreatyDef>.GetNamed("TradeAgreement");
            TreatyDef pact = DefDatabase<TreatyDef>.GetNamed("NonAggressionPact");
            Assert.True(pose.Player.SignTreaty(partner, trade));
            Assert.True(pose.Player.SignTreaty(partner, pact));

            RunDays(pose, GenDate.DaysPerYear);
            Assert.Empty(Obligation.OpenCalls);
            Assert.Equal(0, Obligation.CallsIssued);

            Ally(pose, partner);
            int signed = Find.TickManager.TicksGame;
            RunDays(pose, GenDate.DaysPerYear * 1.5f);

            Assert.True(Obligation.CallsIssued >= 1, "an ally beset by raiders never called in a year and a half");
            AllyStanding standing = Assert.IsType<AllyStanding>(Obligation.StandingWith(partner));
            Assert.True(standing.lastCallTick - signed >= AllianceObligation.GraceAfterSigningTicks,
                "the ally called in the alliance's first season");
        }

        [Fact]
        public void An_ally_with_no_enemy_in_reach_does_not_call()
        {
            Pose pose = NewWorld();
            Find.TickManager.DebugSetTicksGame(Day(5));
            Faction ally = Civilization(pose, "Allies");
            Ally(pose, ally);

            RunDays(pose, GenDate.DaysPerYear * 1.5f);

            Assert.Equal(0, Obligation.CallsIssued);
            Assert.Null(AllianceObligation.FoeOf(ally, pose.Player, out _));
        }

        [Fact]
        public void An_ally_calls_at_most_once_a_year()
        {
            Pose pose = NewWorld();
            Find.TickManager.DebugSetTicksGame(Day(5));
            Faction ally = Civilization(pose, "Allies");
            Band(pose);
            Ally(pose, ally);
            pose.Home.AddStore(EconomyThingDefOf.Silver, 50000);

            var issued = new List<int>();
            int end = Find.TickManager.TicksGame + Day(GenDate.DaysPerYear * 3);
            while (Find.TickManager.TicksGame < end)
            {
                RunDays(pose, 1f);
                AllyCall? open = Obligation.OpenCalls.FirstOrDefault();
                if (open == null) continue;
                issued.Add(open.issuedTick);
                Assert.True(Obligation.Answer(open, AllyCallAnswer.PayInLieu), "the payment was refused");
            }

            Assert.True(issued.Count >= 2, "fewer than two calls in three years");
            for (int i = 1; i < issued.Count; i++)
            {
                Assert.True(issued[i] - issued[i - 1] >= GenDate.TicksPerYear, "an ally called twice within a year");
            }
        }

        // ---- the offer ----

        [Fact]
        public void The_call_names_what_every_answer_costs()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            pose.Home.AddStore(EconomyThingDefOf.Silver, 5000);

            AllyCall call = Call(pose, ally, band);
            ChoiceLetter letter = LetterOf(call);

            Assert.Equal(new[] { AllyCallAnswer.SendFighters, AllyCallAnswer.PayInLieu, AllyCallAnswer.Refuse }, call.answers);
            Assert.Equal(AllianceDefOf.AllyCall, letter.def);
            Assert.Contains("Allies", letter.label);
            Assert.All(letter.choices, c => Assert.Equal(LetterChoiceKind.AllyCall, c.kind));
            Assert.Equal("Send " + call.fighters + (call.fighters == 1 ? " fighter" : " fighters"), letter.choices[0].label);
            Assert.Contains(call.lieuValue.ToString(System.Globalization.CultureInfo.InvariantCulture), letter.choices[1].label);

            string text = letter.text;
            Assert.Contains("Reavers", text);
            Assert.Contains(call.fighters + " fighter", text);
            Assert.Contains("days away in all", text);
            Assert.Contains(call.lieuValue + " silver's worth", text);
            // What would go is named before the answer (backlog 130): here, coin.
            Assert.Contains(call.lieuValue + " silver's worth from our stores (as they stand now, " + call.lieuValue + " silver)", text);
            Assert.Contains(AllianceObligation.GoodwillForRefusal + " goodwill", text);
            Assert.Contains("the alliance ends", text);
            Assert.Contains("silence as a refusal", text);
            Assert.True(call.fighters >= 1 && call.fighters <= AllianceObligation.MaxLevy);
            Assert.True(call.fighters <= PunitiveStrike.AbleFighters(pose.Home).Count);
        }

        [Fact]
        public void A_payment_the_stores_cannot_cover_is_not_offered()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            foreach (KeyValuePair<ThingDef, int> e in pose.Home.Stores.ToList()) pose.Home.AddStore(e.Key, -e.Value);

            AllyCall call = Call(pose, ally, band);

            Assert.DoesNotContain(AllyCallAnswer.PayInLieu, call.answers);
            Assert.Contains(AllyCallAnswer.Refuse, call.answers);
            Assert.Contains("Pay in their place: not possible", LetterOf(call).text);
        }

        // ---- the answers ----

        [Fact]
        public void Sending_fighters_takes_named_people_away_and_brings_the_survivors_home()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            int goodwillBefore = ally.GoodwillWith(pose.Player);
            List<Pawn> best = PunitiveStrike.AbleFighters(pose.Home);

            AllyCall call = Call(pose, ally, band);
            GodCommandResult result = Choose(call, AllyCallAnswer.SendFighters);
            Assert.True(result.Outcome == GodCommandOutcome.Done, result.Reason);

            AllyContingent away = Assert.Single(Obligation.Away);
            Assert.Equal(call.fighters, away.sent);
            Assert.Equal(best.Take(call.fighters).Select(p => p.thingIDNumber), away.members.Select(p => p.thingIDNumber));
            Assert.All(away.members, p => Assert.True(p.Suspended));
            Assert.Empty(Obligation.OpenCalls);
            Assert.Null(Find.LetterStack.FindByID(call.letterID));
            Assert.True(AllianceObligation.Allied(pose.Player, ally));
            Assert.True(away.returnTick - away.departTick >= Day(AllianceObligation.ServiceDays));

            At(pose, away.fightTick);
            Assert.True(away.fought);
            At(pose, away.returnTick);

            Assert.Empty(Obligation.Away);
            foreach (Pawn p in away.members)
            {
                Assert.False(p.Suspended);
                if (!p.Dead) Assert.Contains(p, pose.Home.Citizens);
            }
            Assert.Equal(goodwillBefore + AllianceObligation.GoodwillForFighters, ally.GoodwillWith(pose.Player));
            AllyStanding standing = Obligation.StandingWith(ally)!;
            Assert.Equal(1, standing.callsAnswered);
            Assert.True(standing.aidOwed > 0);
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("Home from the war", System.StringComparison.Ordinal));
        }

        [Fact]
        public void An_ally_we_fought_for_sends_help_when_raiders_next_cost_us_lives()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            At(pose, Find.TickManager.TicksGame + Storyteller.IncidentCycleLengthTicks); // the ledger is read once before any loss
            AllyCall call = Call(pose, ally, band);
            Assert.True(Obligation.Answer(call, AllyCallAnswer.SendFighters));
            AllyContingent away = Obligation.Away[0];
            At(pose, away.returnTick);
            int owed = Obligation.StandingWith(ally)!.aidOwed;
            Assert.True(owed > 0);
            int silverBefore = pose.Home.StoreCountOf(EconomyThingDefOf.Silver);

            RunDays(pose, 1f);
            Assert.Equal(silverBefore, pose.Home.StoreCountOf(EconomyThingDefOf.Silver));

            Find.Storyteller.deaths.RecordAttributed(IncidentDefOf.RaidEnemy.defName, 2);
            RunDays(pose, 1f);

            Assert.Equal(silverBefore + owed, pose.Home.StoreCountOf(EconomyThingDefOf.Silver));
            Assert.Equal(0, Obligation.StandingWith(ally)!.aidOwed);
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Help from Allies");
        }

        [Fact]
        public void Paying_in_their_place_takes_the_stores_and_keeps_the_alliance()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            pose.Home.AddStore(EconomyThingDefOf.Silver, 5000);
            int silver = pose.Home.StoreCountOf(EconomyThingDefOf.Silver);
            int goodwill = ally.GoodwillWith(pose.Player);

            AllyCall call = Call(pose, ally, band);
            Assert.True(call.lieuValue <= silver);
            GodCommandResult result = Choose(call, AllyCallAnswer.PayInLieu);
            Assert.True(result.Outcome == GodCommandOutcome.Done, result.Reason);

            Assert.Equal(silver - call.lieuValue, pose.Home.StoreCountOf(EconomyThingDefOf.Silver));
            Assert.True(AllianceObligation.Allied(pose.Player, ally));
            Assert.Equal(goodwill + AllianceObligation.GoodwillForPayment, ally.GoodwillWith(pose.Player));
            Assert.Empty(Obligation.Away);
            Assert.Equal(0, Obligation.StandingWith(ally)!.aidOwed);
        }

        [Fact]
        public void Refusing_ends_the_alliance_costs_goodwill_and_is_remembered()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction other = Civilization(pose, "Onlookers", reachIndex: 3);
            Faction band = Band(pose);
            Ally(pose, ally);
            int goodwill = ally.GoodwillWith(pose.Player);
            int otherGoodwill = other.GoodwillWith(pose.Player);
            float priceGain = pose.Player.TradeAccessPriceGainWith(ally);
            Assert.True(priceGain > 0f);

            AllyCall call = Call(pose, ally, band);
            GodCommandResult result = Choose(call, AllyCallAnswer.Refuse);
            Assert.True(result.Outcome == GodCommandOutcome.Done, result.Reason);

            Assert.False(AllianceObligation.Allied(pose.Player, ally));
            Assert.False(AllianceObligation.Allied(ally, pose.Player));
            Assert.Equal(0f, pose.Player.TradeAccessPriceGainWith(ally));
            Treaty kept = pose.Player.RelationWith(ally)!.treaties.Single(t => t.def == AllianceDefOf.Alliance);
            Assert.Equal(Find.TickManager.TicksGame, kept.endTick);
            Assert.Equal(goodwill + AllianceObligation.GoodwillForRefusal, ally.GoodwillWith(pose.Player));
            Assert.Equal(otherGoodwill + AllianceObligation.GoodwillOthers, other.GoodwillWith(pose.Player));
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Alliance broken: Allies");

            // Nobody allies with a faithless people for a year, however well they think of us.
            other.TryAffectGoodwillWith(pose.Player, 100);
            string? refusal = DiplomaticConsent.TreatyRefusal(pose.Player, other, AllianceDefOf.Alliance);
            Assert.NotNull(refusal);
            Assert.Contains("broke faith", refusal);
            Assert.Null(DiplomaticConsent.TreatyRefusal(pose.Player, other, DefDatabase<TreatyDef>.GetNamed("TradeAgreement")));

            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + AllianceObligation.FaithlessTicks);
            Assert.Null(DiplomaticConsent.TreatyRefusal(pose.Player, other, AllianceDefOf.Alliance));
        }

        [Fact]
        public void Silence_past_the_deadline_is_a_refusal()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);

            AllyCall call = Call(pose, ally, band);
            At(pose, call.deadlineTick - Storyteller.IncidentCycleLengthTicks);
            Assert.True(AllianceObligation.Allied(pose.Player, ally));
            Assert.Single(Obligation.OpenCalls);

            At(pose, call.deadlineTick);

            Assert.Empty(Obligation.OpenCalls);
            Assert.False(AllianceObligation.Allied(pose.Player, ally));
            Letter broken = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "Alliance broken: Allies");
            Assert.Contains("silence", broken.text);
        }

        [Fact]
        public void A_call_lapses_when_the_war_is_over_before_we_answer()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            AllyCall call = Call(pose, ally, band);

            band.defeated = true;
            At(pose, Find.TickManager.TicksGame + Storyteller.IncidentCycleLengthTicks);

            Assert.Empty(Obligation.OpenCalls);
            Assert.True(AllianceObligation.Allied(pose.Player, ally));
            Assert.Null(Find.LetterStack.FindByID(call.letterID));
            GodCommandResult late = GodCommands.ResolveLetterChoice(call.letterID, 0);
            Assert.Equal(GodCommandOutcome.Refused, late.Outcome);
        }

        [Fact]
        public void Sending_fighters_when_nobody_is_fit_is_refused_and_the_letter_stays()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            AllyCall call = Call(pose, ally, band);
            int send = ChoiceIndex(call, AllyCallAnswer.SendFighters);

            foreach (Pawn p in PunitiveStrike.AbleFighters(pose.Home)) p.Suspended = true;
            GodCommandResult result = GodCommands.ResolveLetterChoice(call.letterID, send);

            Assert.Equal(GodCommandOutcome.Refused, result.Outcome);
            Assert.Contains("nobody fit to fight", result.Reason);
            Assert.NotNull(Find.LetterStack.FindByID(call.letterID));
            Assert.Single(Obligation.OpenCalls);
            Assert.True(AllianceObligation.Allied(pose.Player, ally));
        }

        [Fact]
        public void The_pending_letter_shows_an_answer_closed_with_its_reason_and_the_time_left_to_answer()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            AllyCall call = Call(pose, ally, band);
            int send = ChoiceIndex(call, AllyCallAnswer.SendFighters);
            int refuse = ChoiceIndex(call, AllyCallAnswer.Refuse);

            PendingLetterView open = Assert.Single(GodViewSnapshot.Capture().PendingLetters, l => l.LetterID == call.letterID);
            Assert.All(open.Choices, c => Assert.True(c.CanChooseNow, c.Label + " was shown closed: " + c.Refusal));
            Assert.Null(open.Quest);
            Assert.Equal(call.deadlineTick - Find.TickManager.TicksGame, open.TicksLeftToAnswer);
            Assert.NotNull(open.TimeLeftText);

            foreach (Pawn p in PunitiveStrike.AbleFighters(pose.Home)) p.Suspended = true;
            PendingLetterView after = Assert.Single(GodViewSnapshot.Capture().PendingLetters, l => l.LetterID == call.letterID);
            PendingLetterChoiceView closed = after.Choices[send];
            Assert.False(closed.CanChooseNow);

            // The same words the command gives when the closed answer is pressed anyway.
            GodCommandResult pressed = GodCommands.ResolveLetterChoice(call.letterID, send);
            Assert.Equal(GodCommandOutcome.Refused, pressed.Outcome);
            Assert.Contains(closed.Refusal!, pressed.Reason);
            Assert.True(after.Choices[refuse].CanChooseNow);
        }

        // ---- saves ----

        [Fact]
        public void An_open_call_and_a_contingent_away_survive_a_save_and_the_letter_still_answers()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction second = Civilization(pose, "Kin", reachIndex: 3);
            Faction band = Band(pose);
            Ally(pose, ally);
            Ally(pose, second);
            pose.Home.AddStore(EconomyThingDefOf.Silver, 5000);

            AllyCall first = Call(pose, ally, band);
            Assert.True(Obligation.Answer(first, AllyCallAnswer.SendFighters));
            AllyContingent away = Obligation.Away[0];
            List<int> sentIds = away.members.Select(p => p.thingIDNumber).ToList();
            AllyCall open = Call(pose, second, band);

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Assert.Same(loaded, Find.CurrentGame);

            AllianceObligation back = Find.Storyteller.allyCalls;
            AllyCall call = Assert.Single(back.OpenCalls);
            Assert.Equal(open.letterID, call.letterID);
            Assert.Equal("Kin", call.ally!.name);
            Assert.Equal("Reavers", call.foe!.name);
            Assert.Equal(open.answers, call.answers);
            Assert.Equal(open.lieuValue, call.lieuValue);
            Assert.Equal(open.deadlineTick, call.deadlineTick);
            Assert.True(back.StandingWith(call.ally)!.lastCallTick >= 0);

            AllyContingent c = Assert.Single(back.Away);
            Assert.Equal(sentIds, c.members.Select(p => p.thingIDNumber).ToList());
            Assert.All(c.members, p => Assert.True(p.Suspended));
            Assert.Equal(away.returnTick, c.returnTick);
            Assert.Equal(away.serviceValue, c.serviceValue);

            ChoiceLetter letter = Assert.IsType<ChoiceLetter>(Find.LetterStack.FindByID(call.letterID));
            Assert.All(letter.choices, x => Assert.Equal(LetterChoiceKind.AllyCall, x.kind));
            Settlement home = Find.World!.Settlements.First(s => s.tile == pose.Home.tile);
            int silver = home.StoreCountOf(EconomyThingDefOf.Silver);
            GodCommandResult paid = GodCommands.ResolveLetterChoice(call.letterID, call.answers.IndexOf(AllyCallAnswer.PayInLieu));
            Assert.True(paid.Outcome == GodCommandOutcome.Done, paid.Reason);
            Assert.Equal(silver - call.lieuValue, home.StoreCountOf(EconomyThingDefOf.Silver));
            Assert.Empty(back.OpenCalls);

            Find.TickManager.DebugSetTicksGame(c.returnTick);
            back.CallTick(c.returnTick, Find.CurrentGame!.CivilizationTarget);
            Assert.Empty(back.Away);
            Assert.All(c.members, p => Assert.False(p.Suspended));
        }

        [Fact]
        public void A_broken_alliance_stays_broken_across_a_save()
        {
            Pose pose = NewWorld();
            Faction ally = Civilization(pose, "Allies");
            Faction band = Band(pose);
            Ally(pose, ally);
            Assert.True(Obligation.Answer(Call(pose, ally, band), AllyCallAnswer.Refuse));

            string xml = Scribe.SaveToString(pose.Game, "game");
            Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Faction player = Find.FactionManager.OfPlayer!;
            Faction loadedAlly = Find.FactionManager.AllFactionsListForReading.Single(f => f.name == "Allies");
            Assert.False(AllianceObligation.Allied(player, loadedAlly));
            Assert.True(Find.Storyteller.allyCalls.BrokenFaithTick >= 0);
            Assert.NotNull(AllianceObligation.FaithlessRefusal(player, loadedAlly, AllianceDefOf.Alliance));
        }
    }
}
