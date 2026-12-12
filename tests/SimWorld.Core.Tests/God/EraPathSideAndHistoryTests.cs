using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// Host request REQ 010: each line of what an era path does says which way it cuts for the player
    /// (<see cref="EraPathOption.EffectLines"/>), and the run's path history carries labels and who chose
    /// (<see cref="EraOutlook.PathHistory"/>).
    /// </summary>
    public class EraPathSideAndHistoryTests : ContentTestBase
    {
        public EraPathSideAndHistoryTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.ResearchManager = new ResearchManager();
            Find.God = new GodManager();
        }

        private static EraPathDef Path(string name) => DefDatabase<EraPathDef>.GetNamed(name);

        private static void FinishCurrentEra()
        {
            foreach (ResearchProjectDef p in Find.ResearchManager.CurrentEra!.Projects)
            {
                if (!p.IsFinished) Find.ResearchManager.FinishProject(p);
            }
        }

        // ---- sides ----

        /// <summary>
        /// The side of every line of every shipped path, in line order (stat factors, stat offsets, edict slots,
        /// fields, raid quiet, research cost, ore price, mood): '+' a gain, '-' a cost, '0' neutral. A lever change
        /// that flips a line's side fails here, and so does a path added without a row.
        /// </summary>
        private static readonly Dictionary<string, string> Sides = new Dictionary<string, string>
        {
            ["EraPath_Tillage"] = "-+",              // immunity -10%; fields larger
            ["EraPath_Herding"] = "+-+",             // pain shock threshold up; fields smaller; raiders stay away longer
            ["EraPath_PalaceEconomy"] = "+-",        // one more edict; corvee mood
            ["EraPath_WarriorAristocracy"] = "-++",  // research speed down; pain shock threshold up; raid quiet longer
            ["EraPath_Law"] = "++--",                // breakdown threshold down; one more edict; research dearer; magistrates mood
            ["EraPath_Letters"] = "+-+",             // learning up; raid quiet shorter; research cheaper
            ["EraPath_Legions"] = "-++-",            // research speed down; pain shock up; raid quiet longer; levy mood
            ["EraPath_Guilds"] = "++--",             // learning up; mining speed up; ore dearer; dues mood
            ["EraPath_Church"] = "+--+",             // tend quality up; research speed down; learning down; parish mood
            ["EraPath_CoalAndSteam"] = "++-",        // mining speed up; mining yield up; immunity down
            ["EraPath_CanalsAndTrade"] = "--++",     // mining speed down; mining yield down; ore cheaper; full shops mood
            ["EraPath_PlannedState"] = "+++--",      // tend quality up; immunity up; one more edict; ore dearer; queues mood
            ["EraPath_OpenNetworks"] = "++-",        // research speed up; learning up; breakdown threshold up
            ["EraPath_Garden"] = "+-+",              // immunity up; research speed down; garden mood
            ["EraPath_Frontier"] = "++-",            // research speed up; research cheaper; restless mood
        };

        private static char Mark(EffectSide side) => side switch
        {
            EffectSide.Gain => '+',
            EffectSide.Cost => '-',
            _ => '0',
        };

        [Fact]
        public void Every_shipped_path_has_its_sides_pinned()
        {
            Assert.Equal(
                Sides.Keys.OrderBy(n => n),
                DefDatabase<EraPathDef>.AllDefsListForReading.Select(p => p.defName).OrderBy(n => n));
        }

        public static IEnumerable<object[]> EveryPath() => Sides.Keys.Select(p => new object[] { p });

        [Theory]
        [MemberData(nameof(EveryPath))]
        public void Every_effect_of_every_path_falls_on_its_pinned_side(string defName)
        {
            List<EraPathEffect> lines = EraPathOption.EffectsOf(Path(defName));
            string sides = new string(lines.Select(l => Mark(l.Side)).ToArray());
            Assert.True(Sides[defName] == sides,
                defName + " reads " + sides + ", pinned " + Sides[defName] + ": "
                + string.Join(" | ", lines.Select(l => Mark(l.Side) + " " + l.Text)));
        }

        [Fact]
        public void The_view_carries_the_sides_line_for_line_with_the_plain_strings()
        {
            FinishCurrentEra();
            EraPathView view = GodViewSnapshot.Capture().Era.Path!;
            Assert.NotEmpty(view.Options);
            foreach (EraPathOption option in view.Options)
            {
                Assert.Equal(option.Effects, option.EffectLines.Select(l => l.Text));
            }
        }

        [Fact]
        public void A_stat_where_lower_is_better_flips_the_side()
        {
            StatDef breakdown = DefDatabase<StatDef>.GetNamed("MentalBreakThreshold");
            Assert.False(breakdown.higherIsBetter);
            Assert.True(DefDatabase<StatDef>.GetNamed("PainShockThreshold").higherIsBetter);

            EraPathEffect law = EraPathOption.EffectsOf(Path("EraPath_Law"))[0];
            EraPathEffect networks = EraPathOption.EffectsOf(Path("EraPath_OpenNetworks"))[2];
            Assert.StartsWith("Breakdown threshold -", law.Text);
            Assert.Equal(EffectSide.Gain, law.Side);
            Assert.StartsWith("Breakdown threshold +", networks.Text);
            Assert.Equal(EffectSide.Cost, networks.Side);
        }

        // ---- history ----

        /// <summary>Agrarian: the player picks herding. Bronze: the choice lapses to the palace. Classical: the
        /// player picks letters, still inside the window.</summary>
        private static void ThreeEras()
        {
            FinishCurrentEra();
            GodCommands.ChooseEraPath("EraPath_Herding");
            FinishCurrentEra();
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + EraPathTuning.WindowTicks);
            FinishCurrentEra();
            GodCommands.ChooseEraPath("EraPath_Letters");
        }

        private static void AssertThreeEraHistory(IReadOnlyList<EraPathTaken> history)
        {
            Assert.Equal(3, history.Count);
            Assert.Equal(new[] { "Agrarian", "Bronze", "Classical" }, history.Select(h => h.EraDefName));
            Assert.Equal(
                new[] { "EraPath_Herding", "EraPath_PalaceEconomy", "EraPath_Letters" }, history.Select(h => h.PathDefName));
            Assert.Equal(new[] { true, false, true }, history.Select(h => h.ChosenByPlayer));
            for (int i = 0; i < history.Count; i++)
            {
                Assert.Equal(DefDatabase<EraDef>.GetNamed(history[i].EraDefName).LabelCap, history[i].EraLabel);
                Assert.Equal(Path(history[i].PathDefName).LabelCap, history[i].PathLabel);
            }
        }

        [Fact]
        public void The_history_names_each_era_and_path_and_who_chose_oldest_first()
        {
            Assert.Empty(GodViewSnapshot.Capture().Era.PathHistory);
            ThreeEras();

            EraOutlook era = GodViewSnapshot.Capture().Era;
            AssertThreeEraHistory(era.PathHistory);
            Assert.Equal(era.PathsTaken, era.PathHistory.Select(h => h.PathDefName));
        }

        [Fact]
        public void The_history_survives_a_save()
        {
            ThreeEras();

            string xml = Scribe.SaveToString(Find.God, "god");
            GodManager loaded = Scribe.Load<GodManager>(xml, "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Find.God = loaded;

            AssertThreeEraHistory(GodViewSnapshot.Capture().Era.PathHistory);
        }

        [Fact]
        public void A_save_from_before_the_history_kept_who_chose_loads_with_the_current_pick_only()
        {
            ThreeEras();
            string xml = Scribe.SaveToString(Find.God, "god");
            int start = xml.IndexOf("<takenByPlayer>", System.StringComparison.Ordinal);
            int end = xml.IndexOf("</takenByPlayer>", System.StringComparison.Ordinal) + "</takenByPlayer>".Length;
            Assert.True(start >= 0 && end > start, "the save carries no takenByPlayer node to strip");

            GodManager loaded = Scribe.Load<GodManager>(xml.Remove(start, end - start), "god", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Find.God = loaded;

            IReadOnlyList<EraPathTaken> history = GodViewSnapshot.Capture().Era.PathHistory;
            Assert.Equal(new[] { false, false, true }, history.Select(h => h.ChosenByPlayer));
        }
    }
}
