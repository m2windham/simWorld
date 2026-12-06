using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.MindState;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// The seam fields the host's UI rebuild asked for (host REQ_009 and the ux-plan's decision card, "Needs you"
    /// list and C5/C9): the era's place on the ladder, one list of waiting decisions, the citizens who need the
    /// player, the sky over a settlement, and a place on break and disease letters.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HostSeamRequestsTests : ContentTestBase
    {
        public HostSeamRequestsTests(CoreContentFixture content) : base(content)
        {
        }

        private static Game NewGame(string seed) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true);

        // ---- REQ_009: era order ----

        [Fact]
        public void The_era_outlook_says_where_the_current_and_next_era_stand_on_the_ladder()
        {
            NewGame("seam-era-order");
            EraOutlook era = GodViewSnapshot.Capture().Era;

            List<EraDef> ladder = DefDatabase<EraDef>.AllDefsListForReading.OrderBy(e => e.order).ToList();
            Assert.Equal(ladder.Count, era.EraCount);
            Assert.Equal(ladder.FindIndex(e => e.defName == era.CurrentEraDefName), era.CurrentEraOrder);
            Assert.InRange(era.CurrentEraOrder, 0, era.EraCount - 1);
            Assert.NotNull(era.NextEraDefName);
            Assert.Equal(era.CurrentEraOrder + 1, era.NextEraOrder);
            Assert.Equal(ladder[era.NextEraOrder!.Value].defName, era.NextEraDefName);
        }

        // ---- the decision card ----

        [Fact]
        public void Pending_decisions_list_choice_letters_soonest_first_and_the_never_lapsing_last()
        {
            NewGame("seam-decisions");
            var forever = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Forever", text = "Decide. Or not." };
            var later = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Later", text = "Decide later." };
            var soon = new ChoiceLetter { def = LetterDefOf.AcceptQuest, label = "Soon", text = "Decide soon.\nMore." };
            later.SetTimeout(5 * GenDate.TicksPerDay, null);
            soon.SetTimeout(GenDate.TicksPerDay, null);
            Find.LetterStack.ReceiveLetter(forever);
            Find.LetterStack.ReceiveLetter(later);
            Find.LetterStack.ReceiveLetter(soon);

            List<PendingDecisionView> rows = GodViewSnapshot.Capture().PendingDecisions
                .Where(d => d.Kind == DecisionKind.Letter).ToList();

            Assert.Equal(new[] { "Soon", "Later", "Forever" }, rows.Select(r => r.Title));
            Assert.Equal(soon.letterID, rows[0].LetterID);
            Assert.Equal(GenDate.TicksPerDay, rows[0].TicksLeft);
            Assert.Equal(1f, rows[0].DaysLeft);
            Assert.Equal("Decide soon.", rows[0].Summary);
            Assert.Null(rows[2].TicksLeft);
            Assert.Null(rows[2].TimeLeftText);
            Assert.Equal("Decide.", rows[2].Summary);
        }

        [Fact]
        public void A_treaty_is_a_decision_only_once_it_is_about_to_lapse_and_not_once_renewed()
        {
            NewGame("seam-treaty");
            Faction player = Find.FactionManager.OfPlayer!;
            var other = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Riverfolk", "F_Riverfolk");
            Find.FactionManager.Add(other);
            player.SetRelationDirect(other, FactionRelationKind.Neutral, 0);
            TreatyDef trade = DefDatabase<TreatyDef>.GetNamed("TradeAgreement");
            int start = Find.TickManager.TicksGame;
            Assert.True(player.SignTreaty(other, trade));
            int expires = start + trade.durationDays * GenDate.TicksPerDay;

            Find.TickManager.DebugSetTicksGame(expires - PendingDecisionView.TreatyWarningTicks - GenDate.TicksPerDay);
            Assert.DoesNotContain(GodViewSnapshot.Capture().PendingDecisions, d => d.Kind == DecisionKind.TreatyLapsing);

            Find.TickManager.DebugSetTicksGame(expires - GenDate.TicksPerDay);
            PendingDecisionView row = Assert.Single(GodViewSnapshot.Capture().PendingDecisions,
                d => d.Kind == DecisionKind.TreatyLapsing);
            Assert.Equal(other.loadID, row.CivilizationId);
            Assert.Equal("TradeAgreement", row.TreatyDefName);
            Assert.Equal(GenDate.TicksPerDay, row.TicksLeft);

            Assert.True(player.SignTreaty(other, trade));
            Assert.DoesNotContain(GodViewSnapshot.Capture().PendingDecisions, d => d.Kind == DecisionKind.TreatyLapsing);
        }

        // ---- "Needs you" ----

        private Pawn SpawnedCitizen(string name)
        {
            Find.FactionManager = new FactionManager();
            Find.God = new global::SimWorld.God.GodManager();
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Find.FactionManager.Add(ours);
            var map = new CoreMap(14, 14, SimWorld.Map.TerrainDefOf.Soil);
            Pawn p = NewHuman(name);
            p.faction = ours;
            GenSpawn.Spawn(p, new IntVec3(1, 0, 1), map);
            return p;
        }

        [Fact]
        public void Someone_down_needs_you_urgently_and_says_why()
        {
            Pawn tam = SpawnedCitizen("Tam");
            tam.health.ForceDowned = true;

            AttentionLine? line = AttentionLine.Of(tam);
            Assert.NotNull(line);
            Assert.Equal(AttentionReason.Downed, line!.Reason);
            Assert.Equal(AttentionSeverity.High, line.Severity);
            Assert.Contains(tam.Label, line.Text);
        }

        [Fact]
        public void Someone_starving_outranks_their_other_reasons()
        {
            Pawn tam = SpawnedCitizen("Tam");
            tam.needs.food!.CurLevel = 0f;
            Assert.Equal(HungerCategory.Starving, tam.needs.food.CurCategory);
            tam.workSettings.DisableAll();

            AttentionLine? line = AttentionLine.Of(tam);
            Assert.NotNull(line);
            Assert.Equal(AttentionReason.Starving, line!.Reason);
            Assert.Equal(AttentionSeverity.High, line.Severity);
            Assert.Contains(AttentionReason.NoWorkAllowed, line.Reasons);
        }

        [Fact]
        public void Someone_idle_with_all_work_switched_off_needs_you_and_someone_fine_does_not()
        {
            Pawn tam = SpawnedCitizen("Tam");
            Assert.Null(AttentionLine.Of(tam));

            tam.workSettings.DisableAll();
            AttentionLine? line = AttentionLine.Of(tam);
            Assert.NotNull(line);
            Assert.Equal(AttentionReason.NoWorkAllowed, line!.Reason);
            Assert.Equal(AttentionSeverity.Medium, line.Severity);
        }

        [Fact]
        public void Needs_you_answers_null_for_a_tile_with_no_settlement_and_a_list_for_one_that_has()
        {
            Game game = NewGame("seam-needs-you");
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();

            Assert.Null(GodViewSnapshot.NeedsYou(-1));
            IReadOnlyList<AttentionLine>? lines = GodViewSnapshot.NeedsYou(settlement.tile);
            Assert.NotNull(lines);
            for (int i = 1; i < lines!.Count; i++) Assert.True(lines[i - 1].Severity >= lines[i].Severity);
        }

        // ---- C9: the sky ----

        [Fact]
        public void The_sky_over_a_settlement_has_a_season_and_on_a_map_a_weather()
        {
            Game game = NewGame("seam-ambience");
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.ClearSettlementFocus();
            Assert.Null(settlement.InteriorMap);

            Assert.Null(GodViewSnapshot.AmbienceAt(-1));
            AmbienceView? unseen = GodViewSnapshot.AmbienceAt(settlement.tile);
            Assert.NotNull(unseen);
            Assert.False(unseen!.HasMap);
            Assert.Null(unseen.WeatherDefName);
            Assert.NotEqual("Undefined", unseen.SeasonLabel);

            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            AmbienceView? sky = GodViewSnapshot.AmbienceAt(settlement.tile);
            Assert.NotNull(sky);
            Assert.Equal(settlement.tile, sky!.SettlementTile);
            Assert.NotEqual("Undefined", sky.SeasonLabel);
            Assert.NotEqual("Undefined", sky.QuadrumLabel);
            Assert.True(sky.HasMap);
            Assert.False(string.IsNullOrEmpty(sky.WeatherDefName));
            Assert.Equal(settlement.InteriorMap!.outdoorTemperature, sky.OutdoorTemperature);
        }

        // ---- C5: a place on break and disease letters ----

        [Fact]
        public void A_break_letter_says_where_it_began()
        {
            Pawn tam = SpawnedCitizen("Tam");
            Find.LetterStack = new LetterStack();
            Assert.True(tam.mindState.mentalStateHandler.TryStartMentalState(DefDatabase<MentalStateDef>.GetNamed("Wander_Sad")));

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading);
            Assert.NotNull(letter.location);
            Assert.Equal(tam.Map!.tile, letter.location!.tile);
            Assert.Equal(new IntVec3(1, 0, 1), letter.location.cell);
        }
    }
}
