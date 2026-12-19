using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Thoughts;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// Backlog 108: "An omen letters say nothing." The omen used to read "The chronicle records a strange omen."
    /// These pin that it names a real sign, that the people read it by their fortunes (a grieving or hungry town an
    /// ill omen, a thriving one a good omen) with a mood memory that follows the reading, that astronomy takes the
    /// blood moon out of the signs, that the scientific method ends omens, and that the part survives a save.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OmenTests : ContentTestBase
    {
        public OmenTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.ResearchManager = new ResearchManager();
            NameUseChecker.Clear();
        }

        private static QuestScriptDef Omen => DefDatabase<QuestScriptDef>.GetNamed("Quest_Omen");

        private Settlement Town(int citizens = 4)
        {
            var home = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Home", "F_Home");
            Find.FactionManager.Add(home);
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, home, "Hearth", 0);
            for (int i = 0; i < citizens; i++) settlement.AddCitizen(NewHuman("Resident" + i));
            var civ = new CivilizationTarget();
            civ.SetSettlements(new[] { settlement });
            Find.Storyteller.RegisterTarget(civ);
            return settlement;
        }

        private static Letter SendOmen()
        {
            Quest quest = QuestGen.Generate(Omen, new Slate());
            Find.QuestManager.Add(quest);
            quest.Accept();
            return Assert.Single(Find.LetterStack.LettersListForReading);
        }

        private static bool Carries(Pawn pawn, ThoughtDef def) =>
            pawn.needs!.mood!.thoughts.memories.Memories.Any(m => m.def == def);

        [Fact]
        public void The_omen_names_a_real_sign_instead_of_a_strange_omen()
        {
            Town();
            Letter letter = SendOmen();

            Assert.DoesNotContain("strange omen", letter.text);
            Assert.Contains(QuestPart_Omen.Signs, s => letter.text.StartsWith(s.Seen, System.StringComparison.Ordinal)
                && letter.label.EndsWith(s.Label, System.StringComparison.Ordinal));
        }

        [Fact]
        public void A_thriving_town_reads_a_good_omen_and_is_lifted_by_it()
        {
            Settlement town = Town();
            Assert.Null(QuestPart_Omen.IllFortune(town.Citizens, Find.TickManager.TicksGame));

            Letter letter = SendOmen();

            Assert.Same(LetterDefOf.PositiveEvent, letter.def);
            Assert.All(town.Citizens, p => Assert.True(Carries(p, SignsDefOf.OmenGood)));
            Assert.True(SignsDefOf.OmenGood.stages[0].baseMoodEffect > 0f);
        }

        [Fact]
        public void A_grieving_town_reads_the_same_kind_of_sign_as_ill()
        {
            Settlement town = Town();
            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay * 30);
            Find.Storyteller.RecordDeath(NewHuman("Lost"), DeathCause.Injury);
            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay * 33);

            Letter letter = SendOmen();

            Assert.Same(LetterDefOf.NegativeEvent, letter.def);
            Assert.Contains("death", letter.text);
            Assert.All(town.Citizens, p =>
            {
                Assert.True(Carries(p, SignsDefOf.OmenIll));
                Assert.False(Carries(p, SignsDefOf.OmenGood));
            });
            Assert.True(SignsDefOf.OmenIll.stages[0].baseMoodEffect < 0f);
        }

        [Fact]
        public void Grief_fades_from_the_reading_after_a_fortnight()
        {
            Settlement town = Town();
            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay * 30);
            Find.Storyteller.RecordDeath(NewHuman("Lost"), DeathCause.Injury);

            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay * (30 + QuestPart_Omen.GriefDays + 1));
            Assert.Null(QuestPart_Omen.IllFortune(town.Citizens, Find.TickManager.TicksGame));
        }

        [Fact]
        public void A_hungry_town_reads_an_ill_omen()
        {
            Settlement town = Town();
            town.Citizens[0].needs!.food!.CurLevel = 0f;

            Assert.Contains("hunger", QuestPart_Omen.IllFortune(town.Citizens, Find.TickManager.TicksGame));
        }

        [Fact]
        public void Astronomy_takes_the_blood_moon_out_of_the_signs()
        {
            Assert.Contains(QuestPart_Omen.SignsNow(), s => s.InTheSky);
            Find.ResearchManager.SetProjectFinishedForSetup(SignsDefOf.Astronomy);
            Assert.DoesNotContain(QuestPart_Omen.SignsNow(), s => s.InTheSky);
            Assert.NotEmpty(QuestPart_Omen.SignsNow());
        }

        [Fact]
        public void The_scientific_method_ends_omens()
        {
            Assert.True(Omen.CanRun(10f));
            Find.ResearchManager.SetProjectFinishedForSetup(SignsDefOf.ScientificMethod);
            Assert.False(Omen.CanRun(10f));
        }

        [Fact]
        public void The_omen_draws_nothing_from_the_ambient_stream()
        {
            Town();
            Quest quest = QuestGen.Generate(Omen, new Slate());
            Find.QuestManager.Add(quest);
            int expected = new RandomStream(777).Int;
            Rand.Current = new RandomStream(777);

            quest.Accept();

            Assert.Equal(expected, Rand.Current.Int);
        }

        [Fact]
        public void The_omen_part_survives_a_save()
        {
            Town();
            Quest quest = QuestGen.Generate(Omen, new Slate());
            Find.QuestManager.Add(quest);
            quest.Accept();
            QuestPart_Omen part = quest.PartsListForReading.OfType<QuestPart_Omen>().Single();
            Assert.NotEqual("", part.sign);

            string xml = Scribe.SaveToString(Find.QuestManager, "questManager");
            QuestManager loaded = Scribe.Load<QuestManager>(xml, "questManager", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            QuestPart_Omen loadedPart = loaded.QuestsListForReading.Single().PartsListForReading.OfType<QuestPart_Omen>().Single();
            Assert.Equal(part.sign, loadedPart.sign);
            Assert.Equal(part.ill, loadedPart.ill);
            Assert.Equal(part.State, loadedPart.State);
        }
    }
}
