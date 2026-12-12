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
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// A raiding band within reach asks for tribute before it raids (backlog 74, <see cref="BandTribute"/>). Before,
    /// a demand came only as one of the storyteller's random quest offers, so on solo seed 2025 a reaver band camped
    /// next door raided eleven times and broke camp without once asking, and a town willing to pay never could.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BandTributeTests : ContentTestBase
    {
        /// <summary>A band a little over half the town's strength: able to hurt it, not to take it.</summary>
        private const int BandPeople = 6;

        public BandTributeTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static (Faction player, Faction raider, CivilizationTarget civ) Pose(string def = "RoughOutlanders",
            int raiderPeople = BandPeople, int silver = 500)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            var raider = new Faction(DefDatabase<FactionDef>.GetNamed(def), "Grey Wolves", "F_Raider");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(raider);
            TributeStrength.Pose(player, raider, rivalPeople: raiderPeople);
            player.SetRelationDirect(raider, FactionRelationKind.Hostile, -100);
            Find.TickManager.DebugSetTicksGame((int)((raider.def.earliestRaidDays + 1f) * GenDate.TicksPerDay));

            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Seat", 0);
            seat.AddStore(Silver, silver);
            var civ = new CivilizationTarget();
            civ.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(civ);
            return (player, raider, civ);
        }

        private static List<QuestPart_Tribute> DemandsFrom(Faction faction) =>
            Find.QuestManager.QuestsListForReading
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_Tribute>())
                .Where(t => t.factionLoadId == faction.loadID)
                .ToList();

        private static bool Fire(CivilizationTarget civ, float points = 140f) =>
            Worker.TryExecute(new IncidentParms { target = civ, points = points });

        [Fact]
        public void A_raiding_band_sends_its_demand_in_place_of_its_first_raid()
        {
            (_, Faction band, CivilizationTarget civ) = Pose();
            Assert.True(BandTribute.AsksFirst(band, 140f));

            Assert.False(Fire(civ), "the band's first firing was a raid, not a demand");
            Assert.Same(band, Worker.LastDemanded);
            Assert.Single(DemandsFrom(band));
            Assert.Contains(Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>(),
                l => l.quest != null && DemandsFrom(band).Contains(l.quest.PartsListForReading.OfType<QuestPart_Tribute>().Single()));
        }

        [Fact]
        public void A_band_asks_once_a_year_and_raids_in_between()
        {
            (_, Faction band, CivilizationTarget civ) = Pose();
            Assert.True(BandTribute.TryDemand(band, 140f, out _));

            Assert.False(BandTribute.AsksFirst(band, 140f), "a band asked again the day after its demand");
            Fire(civ);
            Assert.Null(Worker.LastDemanded);
            Assert.Single(DemandsFrom(band));

            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + BandTribute.DemandIntervalTicks);
            Assert.True(BandTribute.AsksFirst(band, 140f), "a band never asked again once the year was out");
        }

        [Fact]
        public void Refusing_the_demand_brings_the_bands_raid_and_the_raid_is_not_a_second_demand()
        {
            (Faction player, Faction band, CivilizationTarget civ) = Pose();
            Assert.True(BandTribute.TryDemand(band, 140f, out Quest? quest));

            quest!.Reject();
            QueuedIncident reprisal = Find.Storyteller.incidentQueue.Queued.Single();
            Assert.Same(IncidentDefOf.RaidEnemy, reprisal.def);
            Assert.Same(band, reprisal.faction);
            Assert.True(reprisal.forced);

            // Once the year is out the band would ask again, but a raid already aimed at the town is carried out.
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + BandTribute.DemandIntervalTicks);
            Assert.True(BandTribute.AsksFirst(band, 140f));
            Worker.TryExecute(new IncidentParms { target = civ, points = 140f, faction = band, forced = true });
            Assert.Null(Worker.LastDemanded);
            Assert.Single(DemandsFrom(band));
            Assert.True(player.HostileTo(band));
        }

        [Fact]
        public void While_its_demand_waits_on_an_answer_the_band_stays_home()
        {
            (_, Faction band, CivilizationTarget civ) = Pose();
            Assert.True(BandTribute.TryDemand(band, 140f, out Quest? quest));
            Assert.True(BandTribute.AwaitingAnswer(band));

            Assert.False(Fire(civ));
            Assert.Same(band, Worker.LastKeptHome);
            Assert.Single(DemandsFrom(band));

            quest!.Reject();
            Assert.False(BandTribute.AwaitingAnswer(band), "a refused demand still held the band's raids back");
        }

        /// <summary>
        /// Handsoff-99 day 553: the band was refused, its reprisal was queued for two days on, and the storyteller drew
        /// the same band for a raid of its own the next day, so two war parties of one people fell on the town together.
        /// A people answering an insult sends the one war party; the storyteller's raids wait until it has landed.
        /// </summary>
        [Fact]
        public void While_a_refused_bands_reprisal_is_on_its_way_no_other_raid_is_sent()
        {
            (_, Faction band, CivilizationTarget civ) = Pose();
            Assert.True(BandTribute.TryDemand(band, 140f, out Quest? quest));
            quest!.Reject();
            Assert.True(Find.Storyteller.incidentQueue.AnyRaidQueued());

            Assert.False(Fire(civ), "a second raid was mustered while the reprisal was on its way");
            Assert.Same(band, Worker.LastKeptHome);
            Assert.Null(Worker.LastWarned);
        }

        [Fact]
        public void The_bands_demand_is_priced_as_any_demand_from_it()
        {
            (_, Faction band, _) = Pose();
            Assert.True(BandTribute.TryDemand(band, 140f, out Quest? asked));

            var slate = new Slate();
            slate.Set("points", 140f);
            Quest offered = QuestGen.Generate(TributeQuestDefOf.Quest_Tribute, slate);
            QuestPart_Tribute drawn = offered.PartsListForReading.OfType<QuestPart_Tribute>().Single();
            QuestPart_Tribute forced = asked!.PartsListForReading.OfType<QuestPart_Tribute>().Single();

            Assert.Equal(band.loadID, drawn.factionLoadId); // the only one who could demand
            Assert.True(forced.silverDemanded > 0f);
            Assert.Equal(drawn.silverDemanded, forced.silverDemanded);
            Assert.Equal(drawn.reprisalPoints, forced.reprisalPoints);
        }

        [Fact]
        public void A_demand_the_storyteller_offered_counts_toward_the_bands_year()
        {
            (_, Faction band, _) = Pose();
            var slate = new Slate();
            slate.Set("points", 140f);
            Find.QuestManager.Add(QuestGen.Generate(TributeQuestDefOf.Quest_Tribute, slate));

            Assert.Single(DemandsFrom(band));
            Assert.False(BandTribute.AsksFirst(band, 140f));
        }

        [Fact]
        public void A_horde_strong_enough_to_take_the_town_is_a_power_and_does_not_ask_first()
        {
            (_, Faction horde, CivilizationTarget civ) = Pose(raiderPeople: TributeStrength.PlayerPeople * 4);
            Assert.Contains(TributeDemanders.Candidates(), c => ReferenceEquals(c.Faction, horde));
            Assert.False(BandTribute.AsksFirst(horde, 140f));
            Fire(civ);
            Assert.Null(Worker.LastDemanded);
        }

        [Fact]
        public void A_people_at_war_raids_to_hurt_you_and_does_not_ask_first()
        {
            (_, Faction enemy, _) = Pose("OutlanderCivilization");
            Assert.Contains(TributeDemanders.Candidates(), c => ReferenceEquals(c.Faction, enemy));
            Assert.False(BandTribute.AsksFirst(enemy, 140f));
        }

        [Fact]
        public void A_band_with_nothing_to_ask_for_raids()
        {
            (_, Faction band, _) = Pose(silver: 0);
            Assert.False(BandTribute.AsksFirst(band, 140f));
            Assert.False(BandTribute.TryDemand(band, 140f, out Quest? quest));
            Assert.Null(quest);
            Assert.Empty(Find.QuestManager.QuestsListForReading);
        }

        [Fact]
        public void A_bands_last_demand_survives_a_save_and_load()
        {
            (_, Faction band, _) = Pose();
            Assert.True(BandTribute.TryDemand(band, 140f, out _));
            int asked = BandTribute.LastDemandTick(band);
            Assert.True(asked >= 0);

            string xml = Scribe.SaveToString(Find.QuestManager, "questManager");
            QuestManager loaded = Scribe.Load<QuestManager>(xml, "questManager", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.QuestManager = loaded;

            Assert.Equal(asked, BandTribute.LastDemandTick(band));
            Assert.False(BandTribute.AsksFirst(band, 140f));
        }
    }
}
