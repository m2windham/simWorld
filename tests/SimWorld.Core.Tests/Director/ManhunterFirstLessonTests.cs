using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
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
    /// Backlog 86: the first 20 days teach before they punish. Every game meets a maddened pack on day 4 as its
    /// first lesson, and the letter used to be one line naming the animals. The first one now says what is
    /// happening, what the people will do, what the player can do and that it passes; later ones stay short.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ManhunterFirstLessonTests : ContentTestBase
    {
        public ManhunterFirstLessonTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
        }

        private static IncidentDef Manhunter => DefDatabase<IncidentDef>.GetNamed("ManhunterPack");

        private Settlement Peopled(CoreMap? map, int citizens = 6)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Packhome", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = NewHuman("Villager" + i);
                settlement.AddCitizen(p);
                if (map != null) GenSpawn.Spawn(p, new IntVec3(10 + (i % 4), 0, 10 + (i / 4)), map);
            }
            return settlement;
        }

        private static Letter[] PackLetters() =>
            Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith("Maddened beasts", System.StringComparison.Ordinal)).ToArray();

        [Fact]
        public void The_first_pack_teaches_what_it_is_what_the_people_do_and_that_it_passes_and_the_second_does_not()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Settlement settlement = Peopled(map);
            Find.God.Attention.Focus(settlement);
            var civ = new CivilizationTarget { Map = map };

            Assert.True(Manhunter.Worker.TryExecute(new IncidentParms { target = civ, points = 400f }));
            Letter first = Assert.Single(PackLetters());
            Assert.Contains("driven mad", first.text);
            Assert.Contains("What this is", first.text);
            Assert.Contains("rabid", first.text);
            Assert.Contains("What the people will do", first.text);
            Assert.Contains("passes within about a day", first.text);
            // A watched settlement needs no word about watching.
            Assert.DoesNotContain("not watching", first.text);

            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay * 30);
            Assert.True(Manhunter.Worker.TryExecute(new IncidentParms { target = civ, points = 400f }));
            Letter second = PackLetters().Last();
            Assert.NotSame(first, second);
            Assert.Contains("driven mad", second.text);
            Assert.DoesNotContain("What this is", second.text);
        }

        [Fact]
        public void The_first_unwatched_pack_also_says_what_watching_would_have_changed()
        {
            Settlement settlement = Peopled(null);
            var civ = new CivilizationTarget();
            civ.SetSettlements(new[] { settlement });

            Assert.True(Manhunter.Worker.TryExecute(new IncidentParms { target = civ, points = 400f }));
            Letter letter = Assert.Single(PackLetters());
            Assert.Contains("Word reaches you late", letter.text);
            Assert.Contains("What this is", letter.text);
            Assert.Contains("not watching", letter.text);
        }

        [Fact]
        public void The_lesson_counts_who_is_armed_and_names_the_edict_only_when_it_can_be_issued()
        {
            Settlement settlement = Peopled(null, citizens: 3);
            string text = IncidentWorker_ManhunterPack.FirstLesson(settlement, "Packhome", watched: true);

            // Nobody in a generated band carries a weapon (CombatPostureUtility's own note), so the lesson says so.
            Assert.Contains("nobody at Packhome carries a weapon", text);

            var takeUpArms = global::SimWorld.AI.CombatAIDefOf.TakeUpArms;
            Assert.Equal(Find.God.CanActivate(takeUpArms), text.Contains(takeUpArms.label!));
        }
    }
}
