using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchProjectDefOf = global::SimWorld.Research.ResearchProjectDefOf;
using ScholarInitiative = global::SimWorld.Research.ScholarInitiative;
using ScholarTuning = global::SimWorld.Research.ScholarTuning;
using WorksInitiativeTuning = global::SimWorld.Building.WorksInitiativeTuning;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// A research focus the player names pushes harder, at a price in hands (pacing P4, backlog 87): while the
    /// player's pick is current the town seats one more bench's worth of scholars at once, out of its ordinary
    /// workforce, and wants one more bench built. Before, the focus only reordered the queue and cost nothing.
    /// Analogue: Henry the Navigator's pilots at Sagres, the Manhattan Project.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ResearchFocusTests : ContentTestBase
    {
        public ResearchFocusTests(CoreContentFixture content) : base(content)
        {
            Find.ResearchManager = new ResearchManager { CurrentProj = ResearchProjectDefOf.Agriculture };
        }

        private static RoleDef Scholar => ScholarInitiative.ScholarRole;

        private (Settlement town, CoreMap map, List<Pawn> people) Town(int people, int benches)
        {
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            var town = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Focustown", 0);
            var list = new List<Pawn>();
            for (int i = 0; i < people; i++)
            {
                Pawn p = NewHuman("Citizen" + i);
                GenSpawn.Spawn(p, new IntVec3(1 + i % 20, 0, 1 + i / 20), map);
                town.AddCitizen(p);
                list.Add(p);
            }
            for (int b = 0; b < benches; b++)
            {
                Thing bench = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("ResearchBench"));
                GenSpawn.Spawn(bench, new IntVec3(4 + 4 * b, 0, 18), map);
            }
            return (town, map, list);
        }

        private static int Scholars(IEnumerable<Pawn> people) => people.Count(p => ReferenceEquals(p.workSettings.Role, Scholar));

        private static int Unassigned(IEnumerable<Pawn> people) => people.Count(p => p.workSettings.Role == null);

        private static void PlayerPushes() => Find.ResearchManager.SetProjectByPlayer(ResearchProjectDefOf.Agriculture);

        [Fact]
        public void A_focus_seats_one_more_bench_of_scholars_taken_from_the_workforce()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(20, benches: 1);
            ScholarInitiative.Tick(town, map);
            int scholarsBefore = Scholars(people);
            int freeBefore = Unassigned(people);

            PlayerPushes();
            ScholarInitiative.Tick(town, map);

            Assert.Equal(scholarsBefore + ScholarTuning.FocusBenches * ScholarTuning.ScholarsPerBench, Scholars(people));
            Assert.True(Unassigned(people) < freeBefore, "the focus's scholars must come out of the ordinary workforce");
            Assert.True(Scholars(people) * 3 <= people.Count, "a focus is a push, not the whole town at study");
        }

        [Fact]
        public void The_extra_scholars_go_back_to_work_when_the_focus_ends()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(20, benches: 1);
            PlayerPushes();
            ScholarInitiative.Tick(town, map);
            Assert.True(Scholars(people) > ScholarTuning.ScholarsPerBench);

            // The agenda's own pick is not a focus: the player has stopped pushing.
            Find.ResearchManager.CurrentProj = ResearchProjectDefOf.Agriculture;
            Assert.False(Find.ResearchManager.CurrentChosenByPlayer);
            ScholarInitiative.Tick(town, map);

            Assert.Equal(ScholarTuning.ScholarsPerBench, Scholars(people));
        }

        [Fact]
        public void A_focus_asks_for_one_more_bench_and_nothing_without_one()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(20, benches: 0);
            int before = WorksInitiativeTuning.ResearchBenchesWanted(town);

            PlayerPushes();

            Assert.Equal(before + ScholarTuning.FocusBenches, WorksInitiativeTuning.ResearchBenchesWanted(town));
            Assert.Equal(0, ScholarInitiative.Tick(town, map));
            Assert.Equal(0, Scholars(people));
        }

        [Fact]
        public void Seats_rise_with_benches_and_the_focus_and_are_none_without_a_bench()
        {
            Assert.Equal(0, ScholarInitiative.Seats(0, focused: true));
            Assert.True(ScholarInitiative.Seats(1, focused: true) > ScholarInitiative.Seats(1, focused: false));
            Assert.True(ScholarInitiative.Seats(2, focused: false) > ScholarInitiative.Seats(1, focused: false));
            Assert.Equal(0, ScholarTuning.BenchesWanted(0));
        }
    }
}
