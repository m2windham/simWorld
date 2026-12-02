using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// The later ages' edicts (backlog item 9, <c>docs/design/era-progression.md</c> section 5): each age from the
    /// Medieval on brings institutions of its own, each with a real trade-off the simulation shows; edict slots grow
    /// with the era; and a town's own era turn does not arm its rivals with the new age overnight.
    /// </summary>
    public class LateAgeEdictTests : ContentTestBase
    {
        public LateAgeEdictTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.ResearchManager = new ResearchManager();
            // A fresh god subscribed to the fresh research manager, so era turns reach it.
            Find.God = new GodManager();
        }

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static EdictDef Edict(string name) => DefDatabase<EdictDef>.GetNamed(name);

        private static StatDef Stat(string name) => DefDatabase<StatDef>.GetNamed(name);

        private static readonly string[] LateAges = { "Medieval", "Industrial", "Information", "Exotic" };

        /// <summary>The stats something in the simulation reads (research, skill learning, the disease race,
        /// tending, rest, mental breaks, pathing). An edict that moved any other stat would promise an effect
        /// nobody could ever see.</summary>
        private static readonly HashSet<string> ConsumedStats = new HashSet<string>
        {
            "ResearchSpeed", "GlobalLearningFactor", "ImmunityGainSpeed", "MedicalTendQuality",
            "RestRateMultiplier", "MentalBreakThreshold", "MoveSpeed",
        };

        /// <summary>The player's civilization is in <paramref name="era"/>, every era before it learned, as a
        /// scenario seeds it (no era-turn event).</summary>
        private static void PlayerIn(string era)
        {
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (p.era != null && p.era.order < Era(era).order) Find.ResearchManager.SetProjectFinishedForSetup(p);
            }
            Assert.Same(Era(era), Find.ResearchManager.CurrentEra);
        }

        private static Pawn Citizen()
        {
            Pawn p = NewHuman("Citizen");
            p.SetFaction(new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Home", "F_Home"));
            return p;
        }

        private static float Mood(EdictDef e) =>
            e.moodThought?.stages == null || e.moodThought.stages.Count == 0 ? 0f : e.moodThought.stages[0]!.baseMoodEffect;

        // ---- content ----

        [Theory]
        [InlineData("Medieval")]
        [InlineData("Industrial")]
        [InlineData("Information")]
        [InlineData("Exotic")]
        public void Every_later_age_brings_edicts_of_its_own(string era)
        {
            List<EdictDef> own = DefDatabase<EdictDef>.AllDefsListForReading.Where(e => e.requiredEra == Era(era)).ToList();
            Assert.True(own.Count >= 2, era + " brings " + own.Count + " edicts of its own.");
        }

        [Fact]
        public void A_later_ages_edict_moves_only_stats_the_simulation_reads()
        {
            foreach (EdictDef e in DefDatabase<EdictDef>.AllDefsListForReading)
            {
                foreach (StatModifier m in e.statFactors.Concat(e.statOffsets))
                {
                    Assert.True(ConsumedStats.Contains(m.stat!.defName), e.defName + " moves " + m.stat.defName + ", which nothing reads.");
                }
            }
        }

        [Fact]
        public void Every_later_ages_edict_is_a_trade_off_not_a_free_gain()
        {
            foreach (EdictDef e in DefDatabase<EdictDef>.AllDefsListForReading.Where(e => e.requiredEra != null && LateAges.Contains(e.requiredEra.defName)))
            {
                // A cost: mood while it stands, a stat it lowers, or hands it takes from other work.
                bool cost = Mood(e) < 0f || e.statFactors.Any(m => m.value < 1f) || e.prioritizedWork.Count > 0
                    || e.statOffsets.Any(m => m.stat!.defName != "MentalBreakThreshold" && m.value < 0f);
                // A gain: mood, a stat it raises, a breakdown threshold it lowers, or the work it puts first.
                bool gain = Mood(e) > 0f || e.statFactors.Any(m => m.value > 1f) || e.prioritizedWork.Count > 0
                    || e.statOffsets.Any(m => m.stat!.defName == "MentalBreakThreshold" && m.value < 0f);
                Assert.True(cost, e.defName + " costs nothing.");
                Assert.True(gain, e.defName + " gains nothing.");
            }
        }

        [Fact]
        public void The_ten_hour_day_is_outgrown_by_the_four_day_week()
        {
            Assert.Same(Edict("FourDayWeek").requiredEra, Edict("FactoryActs").obsoleteEra);
        }

        // ---- stats ----

        [Fact]
        public void A_chartered_university_speeds_a_citizens_research_while_it_stands_and_not_after()
        {
            PlayerIn("Medieval");
            Pawn p = Citizen();
            StatDef research = Stat("ResearchSpeed");
            float before = p.GetStatValue(research);

            Assert.True(Find.God.Activate(Edict("UniversityCharter")));
            float during = p.GetStatValue(research);
            Assert.InRange(during / before, 1.2f, 1.3f);

            Assert.True(Find.God.Deactivate(Edict("UniversityCharter")));
            Assert.Equal(before, p.GetStatValue(research), 4);
        }

        [Fact]
        public void An_edict_does_not_reach_a_stranger()
        {
            PlayerIn("Medieval");
            Pawn stranger = NewHuman("Raider");
            StatDef learning = Stat("GlobalLearningFactor");
            float before = stranger.GetStatValue(learning);
            Assert.True(Find.God.Activate(Edict("GuildApprenticeship")));
            Assert.Equal(before, stranger.GetStatValue(learning), 4);
            Assert.True(Citizen().GetStatValue(learning) > before);
        }

        [Fact]
        public void Propaganda_lifts_mood_and_slows_learning()
        {
            PlayerIn("Information");
            EdictDef propaganda = Edict("BroadcastPropaganda");
            Assert.True(Mood(propaganda) > 0f);
            Pawn p = Citizen();
            float before = p.GetStatValue(Stat("GlobalLearningFactor"));
            Assert.True(Find.God.Activate(propaganda));
            Assert.True(p.GetStatValue(Stat("GlobalLearningFactor")) < before);
        }

        [Fact]
        public void A_shorter_working_day_is_a_slower_rest_and_a_lower_breakdown_threshold()
        {
            PlayerIn("Industrial");
            Pawn p = Citizen();
            float rest = p.GetStatValue(Stat("RestRateMultiplier"));
            float threshold = p.GetStatValue(Stat("MentalBreakThreshold"));
            Assert.True(Find.God.Activate(Edict("FactoryActs")));
            Assert.True(p.GetStatValue(Stat("RestRateMultiplier")) < rest);
            Assert.True(p.GetStatValue(Stat("MentalBreakThreshold")) < threshold);
        }

        [Fact]
        public void The_edict_drawer_names_each_stat_an_edict_moves()
        {
            List<string> lines = EdictOption.EffectsOf(Edict("UniversityCharter"));
            Assert.Contains("Research speed +25%.", lines);
            Assert.Contains(EdictOption.EffectsOf(Edict("FactoryActs")), l => l.StartsWith("Breakdown threshold -3%"));
        }

        // ---- slots ----

        [Fact]
        public void Edict_slots_never_shrink_with_a_later_era_and_the_last_age_holds_more_than_the_first()
        {
            List<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading.OrderBy(e => e.order).ToList();
            for (int i = 1; i < eras.Count; i++)
            {
                Assert.True(GodTuning.EdictSlotsIn(eras[i]) >= GodTuning.EdictSlotsIn(eras[i - 1]), eras[i].defName);
            }
            Assert.Equal(GodTuning.MaxActiveEdicts, GodTuning.EdictSlotsIn(eras[0]));
            Assert.True(GodTuning.EdictSlotsIn(eras[^1]) > GodTuning.EdictSlotsIn(eras[0]));
            Assert.True(GodTuning.EdictSlotsIn(Era("Industrial")) > GodTuning.EdictSlotsIn(Era("Medieval")));
        }

        [Fact]
        public void A_later_age_lets_more_edicts_stand_at_once_and_the_view_says_so()
        {
            PlayerIn("Information");
            int slots = Find.God.EdictSlots;
            Assert.True(slots > GodTuning.MaxActiveEdicts);

            List<EdictDef> standing = DefDatabase<EdictDef>.AllDefsListForReading
                .Where(e => e.requiredEra != null && e.durationDays <= 0f && !e.exclusiveWork && e.requiredOffice == null
                    && (e.obsoleteEra == null || e.obsoleteEra.order > Era("Information").order))
                .Take(slots + 1).ToList();
            Assert.Equal(slots + 1, standing.Count);
            for (int i = 0; i < slots; i++) Assert.True(Find.God.Activate(standing[i]), standing[i].defName);
            Assert.False(Find.God.CanActivate(standing[slots]));
            Assert.Equal(slots, GodViewSnapshot.Capture().EdictSlotLimit);
        }

        // ---- the rivals' arms after an era turn ----

        [Fact]
        public void An_era_turn_does_not_arm_the_rivals_with_the_age_past_it_for_a_season()
        {
            // The clock says Classical; the town is in Sticks and stones, so its rivals are one age ahead.
            Find.TickManager.DebugSetTicksGame((int)(FactionAdvancement.DayReached(Era("Classical")) * GenDate.TicksPerDay) + GenDate.TicksPerDay);
            Assert.Same(Era("Agrarian"), FactionAdvancement.RivalEra());
            Assert.False(FactionAdvancement.InArmsLag(Find.TickManager.TicksGame));

            foreach (ResearchProjectDef p in Era("SticksAndStones").Projects) Find.ResearchManager.FinishProject(p);
            Assert.Same(Era("Agrarian"), Find.ResearchManager.CurrentEra);

            // The day of the turn the rivals are where they stood: the age the town has just entered.
            Assert.Same(Era("Agrarian"), FactionAdvancement.RivalEra());

            // A season on, they have it.
            Find.TickManager.DebugSetTicksGame(Find.God.LastEraTurnTick + FactionAdvancement.ArmsLagTicks);
            Assert.Same(Era("Bronze"), FactionAdvancement.RivalEra());
        }

        [Fact]
        public void The_last_era_turn_round_trips_through_Scribe()
        {
            Find.TickManager.DebugSetTicksGame(1234);
            foreach (ResearchProjectDef p in Era("SticksAndStones").Projects) Find.ResearchManager.FinishProject(p);
            Assert.Equal(1234, Find.God.LastEraTurnTick);

            string xml = Scribe.SaveToString(Find.God, "god");
            GodManager loaded = Scribe.Load<GodManager>(xml, "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(1234, loaded.LastEraTurnTick);
        }
    }
}
