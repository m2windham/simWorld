using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// Refusing a tribute brings the reprisal its letter promises (<see cref="QuestPart_Tribute"/>, "The
    /// reprisal"), sized to the demand and to how the rival already stands with the civilization.
    ///
    /// <para/>Before: turning the demand down, or ignoring it until it lapsed, cleaned the quest up and did
    /// nothing else. Only accepting could cost anything — the silver, or goodwill if the treasury was short when
    /// it fell due — so accepting was never the better answer, and "or threatens reprisal" was untrue of the one
    /// answer that avoided both. Now an unmet demand, however it goes unmet, costs goodwill with the rival, and if
    /// that leaves the rival hostile and able to raid, the rival raids once, later, at the demand's own points.
    ///
    /// <para/>Every expectation reads its figure off the demand, the faction or the constant the part uses —
    /// never a tuned literal — per the repository's rule for numbers this port chose itself.
    /// </summary>
    [Collection("GlobalDefs")]
    public class TributeReprisalTests : ContentTestBase
    {
        private const string Rival = "OutlanderCivilization";
        private const string RivalName = "Varn Reach";

        private readonly ITestOutputHelper output;

        public TributeReprisalTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        // ---- fixtures ----

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static (Faction player, Faction rival) TwoFactions()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed(Rival), RivalName, "F_Varn");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(rival);
            TributeStrength.Pose(player, rival);
            return (player, rival);
        }

        /// <summary>Puts the rival at <paramref name="goodwill"/>, with the standing that goodwill reads as.</summary>
        private static void Standing(Faction player, Faction rival, int goodwill) =>
            player.SetRelationDirect(rival, Faction.KindFromGoodwill(goodwill), goodwill);

        /// <summary>Moves the clock past the day the rival may first raid (<see cref="FactionDef.earliestRaidDays"/>).</summary>
        private static void PastEarliestRaidDay(Faction rival) =>
            Find.TickManager.DebugSetTicksGame((int)((rival.def.earliestRaidDays + 1f) * GenDate.TicksPerDay));

        private static (CivilizationTarget target, Settlement seat) CivilizationHolding(int silver)
        {
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Seat", 0);
            if (silver > 0) seat.AddStore(Silver, silver);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return (target, seat);
        }

        private static Quest Generate(float points = 140f)
        {
            var slate = new Slate();
            slate.Set("points", points);
            Quest quest = QuestGen.Generate(DefDatabase<QuestScriptDef>.GetNamed("Quest_Tribute"), slate);
            Find.QuestManager.Add(quest);
            return quest;
        }

        /// <summary>Offers the tribute through the real incident, so the letter and its choices are a game's own.</summary>
        private static (Quest quest, ChoiceLetter letter) Offer(CivilizationTarget target, float points = 140f)
        {
            QuestScriptDef wanted = DefDatabase<QuestScriptDef>.GetNamed("Quest_Tribute");
            foreach (QuestScriptDef other in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                if (other != wanted) Find.QuestManager.Notify_QuestScriptFired(other, Find.TickManager.TicksGame);
            }
            IncidentDef give = DefDatabase<IncidentDef>.GetNamed("GiveQuest_Random");
            Assert.True(give.Worker.TryExecute(new IncidentParms { target = target, points = points, forced = true }));
            Quest quest = Find.QuestManager.QuestsListForReading.Last();
            Assert.Same(wanted, quest.root);
            return (quest, Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Last());
        }

        private static QuestPart_Tribute DemandOf(Quest quest) => quest.PartsListForReading.OfType<QuestPart_Tribute>().Single();

        private static int Drop(QuestPart_Tribute demand) => -(int)Math.Round(demand.goodwillOnRefusal, MidpointRounding.AwayFromZero);

        private static string IfRefused(ChoiceLetter letter) =>
            GodViewSnapshot.Capture().PendingLetters.Single(p => p.LetterID == letter.letterID).Quest!.IfRefused;

        private static void Refuse(ChoiceLetter letter) =>
            Assert.Equal(GodCommandOutcome.Done, GodCommands.ResolveLetterChoice(letter.letterID, 1).Outcome);

        /// <summary>Accepts and runs the quest to the moment the demand falls due.</summary>
        private static void AcceptAndRunToTheDueDay(Quest quest)
        {
            int due = QuestOfferTerms.TicksAfterAcceptance(quest, DemandOf(quest));
            quest.Accept();
            for (int i = 0; i < due; i++)
            {
                Find.TickManager.DoSingleTick();
                quest.QuestTick();
            }
            Assert.NotNull(DemandOf(quest).Outcome);
        }

        // ---- what it is priced from ----

        [Fact]
        public void An_offer_that_carries_no_points_prices_the_demand_from_the_civilizations_threat_now()
        {
            TwoFactions();
            (CivilizationTarget target, _) = CivilizationHolding(500);
            float threat = StorytellerUtility.DefaultThreatPointsNow(target);
            Assert.True(threat > 0f);

            Quest quest = Generate(0f);
            int silver = QuestOfferTerms.SilverDemanded(quest);
            float factor = TributeDemanders.DemandFactor(TributeStrength.RivalPeople / (float)TributeStrength.PlayerPeople);
            Assert.True(silver > 0, "a quest offer's own points are 0; the demand must not be for nothing");
            // The threat now sizes what a refusal brings; the demand itself is held to what 500 silver can bear.
            Assert.Equal(TributeDemanders.Rounded(threat * factor), DemandOf(quest).ReprisalPoints);
            Assert.Equal(TributeDemanders.Rounded(TributeBurden.Demand(threat, factor, 500f)), silver);
        }

        // ---- the demander gone ----

        [Fact]
        public void A_demand_whose_demander_is_gone_by_the_due_day_lapses_with_nothing_paid_or_punished()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, -80);
            PastEarliestRaidDay(rival);
            (_, Settlement seat) = CivilizationHolding(500);
            Quest quest = Generate();
            int goodwill = player.GoodwillWith(rival);

            int due = QuestOfferTerms.TicksAfterAcceptance(quest, DemandOf(quest));
            quest.Accept();
            rival.defeated = true; // conquered or collapsed while the demand was still running
            for (int i = 0; i < due; i++)
            {
                Find.TickManager.DoSingleTick();
                quest.QuestTick();
            }

            TributeOutcome outcome = DemandOf(quest).Outcome!.Value;
            Assert.True(outcome.Lapsed);
            Assert.False(outcome.Paid);
            Assert.False(outcome.Declined);
            Assert.Equal(500, seat.StoreCountOf(Silver));
            Assert.Equal(goodwill, player.GoodwillWith(rival));
            Assert.Empty(Find.Storyteller.incidentQueue.Queued);
            Assert.Equal(QuestState.EndedInvalid, quest.State);
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Tribute lapsed" && l.text.StartsWith(RivalName, System.StringComparison.Ordinal));
        }

        // ---- the raid ----

        [Fact]
        public void Refusing_a_hostile_rival_brings_its_raid_later_sized_to_the_demand()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, -80);
            PastEarliestRaidDay(rival);
            (CivilizationTarget target, Settlement seat) = CivilizationHolding(500);
            (Quest quest, ChoiceLetter letter) = Offer(target);
            QuestPart_Tribute demand = DemandOf(quest);

            string words = IfRefused(letter);
            output.WriteLine(words);
            Assert.StartsWith("goodwill with " + RivalName + " falls by " + Drop(demand) + ", and being hostile they raid you "
                + GenDate.ToStringTicksToPeriod(QuestPart_Tribute.ReprisalRaidDelayTicks) + " later", words);

            int now = Find.TickManager.TicksGame;
            Refuse(letter);

            QueuedIncident raid = Assert.Single(Find.Storyteller.incidentQueue.Queued);
            Assert.Same(IncidentDefOf.RaidEnemy, raid.def);
            Assert.Same(rival, raid.faction);
            // Sized to what the demander could field (the demand before it was held to what the stores bear,
            // backlog 16), and no more than a little past an ordinary raid on the town now (backlog 69).
            Assert.Equal(ReprisalSize.Points(demand.ReprisalPoints, target), (int)raid.points);
            Assert.True(raid.points > 0f);
            Assert.Same(target, raid.target);
            Assert.True(raid.fireTick > now, "the raid comes later, with time to see it coming");
            Assert.Equal(now + QuestPart_Tribute.ReprisalRaidDelayTicks, raid.fireTick);

            TributeOutcome outcome = demand.Outcome!.Value;
            Assert.True(outcome.Declined);
            Assert.False(outcome.Paid);
            Assert.Equal(raid.fireTick, outcome.RaidArrivalTick);
            Assert.Equal(500, seat.StoreCountOf(Silver));
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Reprisal coming" && l.text.StartsWith(RivalName, StringComparison.Ordinal));
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Tribute refused:", StringComparison.Ordinal)
                && e.incidentDefName.Contains("reprisal raid"));
        }

        [Fact]
        public void The_reprisal_raid_arrives_and_it_is_the_refused_rivals()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, -90);
            PastEarliestRaidDay(rival);
            (CivilizationTarget target, _) = CivilizationHolding(500);
            (_, ChoiceLetter letter) = Offer(target);
            Refuse(letter);
            int fireTick = Assert.Single(Find.Storyteller.incidentQueue.Queued).fireTick;

            var fired = new List<FiringIncident>();
            Find.Storyteller.IncidentFired += fired.Add;
            Find.TickManager.DebugSetTicksGame(fireTick);
            Find.Storyteller.incidentQueue.IncidentQueueTick();

            FiringIncident raid = Assert.Single(fired);
            Assert.Same(IncidentDefOf.RaidEnemy, raid.def);
            Assert.Same(rival, raid.parms.faction);
            Assert.Empty(Find.Storyteller.incidentQueue.Queued);
        }

        [Fact]
        public void A_larger_demand_brings_a_larger_raid()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, -100);
            PastEarliestRaidDay(rival);
            CivilizationHolding(1_000_000);

            Quest small = Generate(100f);
            Quest large = Generate(400f);
            small.Reject();
            large.Reject();

            IReadOnlyList<QueuedIncident> raids = Find.Storyteller.incidentQueue.Queued;
            Assert.Equal(2, raids.Count);
            Assert.Equal(DemandOf(small).ReprisalPoints, (int)raids[0].points);
            Assert.Equal(DemandOf(large).ReprisalPoints, (int)raids[1].points);
            Assert.True(raids[1].points > raids[0].points);
        }

        // ---- in proportion to the standing ----

        [Fact]
        public void A_rival_on_middling_terms_only_loses_goodwill()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, 20);
            PastEarliestRaidDay(rival);
            (CivilizationTarget target, _) = CivilizationHolding(500);
            (Quest quest, ChoiceLetter letter) = Offer(target);
            int drop = Drop(DemandOf(quest));

            Assert.StartsWith("goodwill with " + RivalName + " falls by " + drop + "; they are not hostile, so no raid", IfRefused(letter));
            Refuse(letter);

            Assert.Equal(20 - drop, player.GoodwillWith(rival));
            Assert.Equal(FactionRelationKind.Neutral, player.RelationKindWith(rival));
            Assert.Empty(Find.Storyteller.incidentQueue.Queued);
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "Reprisal coming");
        }

        [Fact]
        public void A_refusal_that_tips_the_rival_into_hostility_brings_the_raid_and_says_so()
        {
            (Faction player, Faction rival) = TwoFactions();
            PastEarliestRaidDay(rival);
            (CivilizationTarget target, _) = CivilizationHolding(500);
            (Quest quest, ChoiceLetter letter) = Offer(target);
            int drop = Drop(DemandOf(quest));
            // One refusal short of war: neutral now, hostile once the refusal lands.
            int edge = -75 + drop - 1;
            Standing(player, rival, edge);
            Assert.Equal(FactionRelationKind.Neutral, player.RelationKindWith(rival));

            Assert.Contains(", which leaves them hostile, so they raid you", IfRefused(letter));
            Refuse(letter);

            Assert.Equal(FactionRelationKind.Hostile, player.RelationKindWith(rival));
            Assert.Same(rival, Assert.Single(Find.Storyteller.incidentQueue.Queued).faction);
        }

        [Fact]
        public void A_hostile_rival_that_cannot_raid_yet_only_loses_goodwill()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, -80);
            Assert.False(FactionRaidRules.CanRaidYet(rival), "precondition: day 0 is before the rival's first raid day");
            (CivilizationTarget target, _) = CivilizationHolding(500);
            (Quest quest, ChoiceLetter letter) = Offer(target);

            Assert.Contains("it is too early for them to raid", IfRefused(letter));
            Refuse(letter);

            Assert.Equal(-80 - Drop(DemandOf(quest)), player.GoodwillWith(rival));
            Assert.Empty(Find.Storyteller.incidentQueue.Queued);
        }

        /// <summary>
        /// A demand needs a demander. With no rival of the demanding kind in the world — the shipped solo start,
        /// until one emerges — the tribute used to be offered anyway: "a rival civilization demands tribute or
        /// threatens reprisal" from nobody, with an "If you refuse" line of "nothing happens" under it, true and
        /// contradicting the sentence above it. Now the script is not offered until a rival exists to enforce it,
        /// and once one does, the offer's refusal line is the reprisal.
        /// </summary>
        [Fact]
        public void With_no_rival_in_the_world_no_tribute_is_demanded_until_one_exists()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            Find.FactionManager.Add(player);
            (CivilizationTarget target, _) = CivilizationHolding(500);
            QuestScriptDef tribute = DefDatabase<QuestScriptDef>.GetNamed("Quest_Tribute");
            foreach (QuestScriptDef other in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                if (other != tribute) Find.QuestManager.Notify_QuestScriptFired(other, Find.TickManager.TicksGame);
            }
            IncidentDef give = DefDatabase<IncidentDef>.GetNamed("GiveQuest_Random");
            var parms = new IncidentParms { target = target, points = 140f, forced = true };

            Assert.False(tribute.CanRun(140f));
            Assert.False(give.Worker.TryExecute(parms), "Nothing to offer: the tribute has nobody to make it.");
            Assert.Empty(Find.QuestManager.QuestsListForReading);
            Assert.Empty(Find.LetterStack.LettersListForReading);

            // A rival of that kind appears (as one emerges in a solo game): now the demand can be made, and its
            // refusal line says what refusing costs.
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed(Rival), RivalName, "F_Varn");
            Find.FactionManager.Add(rival);
            TributeStrength.Pose(player, rival);
            Assert.True(tribute.CanRun(140f));
            Assert.True(give.Worker.TryExecute(parms));
            ChoiceLetter letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Last();
            Assert.Same(tribute, letter.quest!.root);
            Assert.StartsWith("goodwill with " + RivalName + " falls by " + Drop(DemandOf(letter.quest!)), IfRefused(letter));
        }

        /// <summary>The gate asks only of the tribute: an offer that needs no rival is still made in a world
        /// with none.</summary>
        [Fact]
        public void An_offer_that_needs_no_rival_is_still_made_in_a_world_with_none()
        {
            Find.FactionManager.Add(new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us"));
            foreach (QuestScriptDef script in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                // A tribute needs a rival to demand it, a search party a people to have lost a caravan, a ransom a captive,
                // paying for the harm a neighbour to pay, a hungry neighbour a neighbour to be hungry, and a posse
                // outlaws who robbed the roads (only a robbery offers it).
                bool needsAnotherPeople = script.defName is "Quest_Tribute" or "Quest_SearchParty" or "Quest_Ransom" or "Quest_BorderCompensation" or "Quest_GrainPlea" or "Quest_OutlawPosse";
                Assert.Equal(!needsAnotherPeople, script.CanRun(140f));
            }
        }

        // ---- every way a demand goes unmet ----

        [Fact]
        public void Ignoring_the_offer_until_it_lapses_is_refusing_it()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, -80);
            PastEarliestRaidDay(rival);
            (CivilizationTarget target, _) = CivilizationHolding(500);
            (Quest quest, _) = Offer(target);
            int drop = Drop(DemandOf(quest));

            Find.TickManager.DebugSetTicksGame(quest.appearanceTick + quest.ticksUntilAcceptanceExpiry);
            quest.QuestTick();

            Assert.Equal(QuestState.EndedOfferExpired, quest.State);
            Assert.Equal(-80 - drop, player.GoodwillWith(rival));
            Assert.Same(rival, Assert.Single(Find.Storyteller.incidentQueue.Queued).faction);
        }

        [Fact]
        public void Accepting_with_a_treasury_too_short_brings_the_same_reprisal_as_refusing()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, -80);
            PastEarliestRaidDay(rival);
            (_, Settlement seat) = CivilizationHolding(500);
            Quest quest = Generate();
            seat.SetStoreCount(Silver, 0); // spent between the offer and the due day

            AcceptAndRunToTheDueDay(quest);

            TributeOutcome outcome = DemandOf(quest).Outcome!.Value;
            Assert.False(outcome.Paid);
            Assert.False(outcome.Declined);
            QueuedIncident raid = Assert.Single(Find.Storyteller.incidentQueue.Queued);
            Assert.Same(rival, raid.faction);
            Assert.Equal(outcome.RaidArrivalTick, raid.fireTick);
        }

        [Fact]
        public void Paying_brings_no_raid_even_from_an_enemy()
        {
            (Faction player, Faction rival) = TwoFactions();
            Standing(player, rival, -80);
            PastEarliestRaidDay(rival);
            (_, Settlement seat) = CivilizationHolding(5000);
            Quest quest = Generate();

            AcceptAndRunToTheDueDay(quest);

            Assert.True(DemandOf(quest).Outcome!.Value.Paid);
            Assert.Equal(-1, DemandOf(quest).Outcome!.Value.RaidArrivalTick);
            Assert.Equal(-80, player.GoodwillWith(rival));
            Assert.Empty(Find.Storyteller.incidentQueue.Queued);
            Assert.Equal(5000 - QuestOfferTerms.SilverDemanded(quest), seat.StoreCountOf(Silver));
        }

        // ---- save and load ----

        private sealed class QueueRoot : IExposable
        {
            public Faction rival = null!;
            public CivilizationTarget target = null!;
            public IncidentQueue queue = null!;

            public void ExposeData()
            {
                Faction? f = rival;
                Scribe_Deep.Look(ref f, "rival");
                rival = f!;
                CivilizationTarget? t = target;
                Scribe_Deep.Look(ref t, "target");
                target = t!;
                IncidentQueue? q = queue;
                Scribe_Deep.Look(ref q, "queue");
                queue = q!;
            }
        }

        [Fact]
        public void A_queued_reprisal_raid_keeps_its_rival_across_a_save()
        {
            var rival = new Faction(DefDatabase<FactionDef>.GetNamed(Rival), RivalName, "F_Varn");
            var target = new CivilizationTarget();
            var root = new QueueRoot { rival = rival, target = target, queue = new IncidentQueue() };
            root.queue.Add(new FiringIncident(IncidentDefOf.RaidEnemy, null,
                new IncidentParms { target = target, points = 140f, forced = true, faction = rival }), fireTick: 9999);

            string xml = Scribe.SaveToString(root, "root");
            QueueRoot loaded = Scribe.Load<QueueRoot>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            QueuedIncident q = Assert.Single(loaded.queue.Queued);
            Assert.Same(loaded.rival, q.faction);
            Assert.Same(loaded.rival, q.ToFiringIncident().parms.faction);
            Assert.Equal(9999, q.fireTick);
        }
    }
}
