using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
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

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// A town keeps a few dedicated scholars at its research benches, not everyone (backlog 43,
    /// <see cref="ScholarInitiative"/>). Before, 18 to 20 people took turns at one bench and the town's mean
    /// Intellectual stood at 18 by day 90; real towns kept a small learned class while the rest farmed and built.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ScholarTests : ContentTestBase
    {
        public ScholarTests(CoreContentFixture content) : base(content)
        {
            Find.ResearchManager = new ResearchManager { CurrentProj = ResearchProjectDefOf.Agriculture };
        }

        private static WorkGiverDef ResearchGiver => DefDatabase<WorkGiverDef>.GetNamed("Research");

        private static RoleDef Scholar => ScholarInitiative.ScholarRole;

        private static Job? Scan(Pawn pawn) =>
            WorkGiverScanUtility.TryGiveJobInGivers(pawn, new List<WorkGiverDef> { ResearchGiver });

        private static Thing SpawnBench(CoreMap map, IntVec3 cell)
        {
            Thing bench = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("ResearchBench"));
            GenSpawn.Spawn(bench, cell, map);
            return bench;
        }

        /// <summary>A town of <paramref name="people"/> on a fresh map, every one of them spawned.</summary>
        private (Settlement town, CoreMap map, List<Pawn> people) Town(int people, int benches)
        {
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            var town = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Scholartown", 0);
            var list = new List<Pawn>();
            for (int i = 0; i < people; i++)
            {
                Pawn p = NewHuman("Citizen" + i);
                GenSpawn.Spawn(p, new IntVec3(1 + i % 20, 0, 1 + i / 20), map);
                town.AddCitizen(p);
                list.Add(p);
            }
            for (int b = 0; b < benches; b++) SpawnBench(map, new IntVec3(4 + 4 * b, 0, 18));
            return (town, map, list);
        }

        private static void Learned(Pawn p, int level, Passion passion)
        {
            SkillRecord s = p.skills.GetSkill(SkillDefOf.Intellectual)!;
            s.Level = level;
            s.passion = passion;
        }

        private static int Scholars(IEnumerable<Pawn> people) => people.Count(p => ReferenceEquals(p.workSettings.Role, Scholar));

        [Fact]
        public void A_town_keeps_a_few_scholars_per_bench_and_far_fewer_than_its_people()
        {
            Assert.InRange(ScholarTuning.ScholarsPerBench, 1, 3);
            (Settlement town, CoreMap map, List<Pawn> people) = Town(20, benches: 1);

            int seated = ScholarInitiative.Tick(town, map);

            Assert.Equal(ScholarTuning.ScholarsPerBench, seated);
            Assert.Equal(seated, Scholars(people));
            Assert.True(seated * 4 <= people.Count, "most of the town should be free for other work");
        }

        [Fact]
        public void A_town_with_no_bench_keeps_no_scholars()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(10, benches: 0);

            Assert.Equal(0, ScholarInitiative.Tick(town, map));
            Assert.Equal(0, Scholars(people));
        }

        [Fact]
        public void The_town_chooses_those_with_a_passion_for_study_then_the_most_learned()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(8, benches: 1);
            foreach (Pawn p in people) Learned(p, 3, Passion.None);
            Learned(people[5], 2, Passion.Major);
            Learned(people[6], 12, Passion.None);

            ScholarInitiative.Tick(town, map);

            Assert.Same(Scholar, people[5].workSettings.Role);
            Assert.Same(Scholar, people[6].workSettings.Role);
        }

        [Fact]
        public void Seated_scholars_keep_their_seats_and_a_lost_bench_releases_the_extra()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(10, benches: 2);
            ScholarInitiative.Tick(town, map);
            List<Pawn> first = people.Where(p => ReferenceEquals(p.workSettings.Role, Scholar)).ToList();
            Assert.Equal(2 * ScholarTuning.ScholarsPerBench, first.Count);

            // Someone cleverer arrives: nobody is unseated for it.
            Learned(people[9], 20, Passion.Major);
            ScholarInitiative.Tick(town, map);
            Assert.Equal(first, people.Where(p => ReferenceEquals(p.workSettings.Role, Scholar)).ToList());

            map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("ResearchBench")).First().Destroy();
            ScholarInitiative.Tick(town, map);
            Assert.Equal(ScholarTuning.ScholarsPerBench, Scholars(people));
        }

        [Fact]
        public void A_citizen_with_another_role_is_never_made_a_scholar()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(3, benches: 1);
            RoleDef farmer = DefDatabase<RoleDef>.GetNamed("Farmer");
            foreach (Pawn p in people) p.workSettings.SetRole(farmer);

            Assert.Equal(0, ScholarInitiative.Tick(town, map));
            Assert.All(people, p => Assert.Same(farmer, p.workSettings.Role));
        }

        [Fact]
        public void Once_a_town_has_scholars_nobody_else_sits_down_at_the_bench()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(6, benches: 1);
            Pawn other = people[0];
            Assert.NotNull(Scan(other)); // no scholar yet: anyone studies, as before

            ScholarInitiative.Tick(town, map);
            Pawn scholar = people.First(p => ReferenceEquals(p.workSettings.Role, Scholar));
            if (ReferenceEquals(scholar, other)) other = people.First(p => p.workSettings.Role == null);

            Assert.Null(Scan(other));
            Assert.NotNull(Scan(scholar));
        }

        [Fact]
        public void A_town_whose_scholars_are_gone_is_not_cut_off_from_its_bench()
        {
            (Settlement town, CoreMap map, List<Pawn> people) = Town(4, benches: 1);
            ScholarInitiative.Tick(town, map);
            Pawn other = people.First(p => p.workSettings.Role == null);
            Assert.Null(Scan(other));

            foreach (Pawn p in people.Where(p => ReferenceEquals(p.workSettings.Role, Scholar)).ToList()) p.DeSpawn();

            Assert.NotNull(Scan(other));
            ScholarInitiative.Tick(town, map);
            Assert.True(Scholars(people.Where(p => !p.Spawned)) == 0, "a scholar who left the map gives up the seat");
        }

        [Fact]
        public void A_decree_adds_some_desks_but_never_doubles_a_town_of_learning()
        {
            // A patron paid for more desks, not for a second academy: every town gains at least one under the
            // decree, and from a few benches up it gains fewer than it already had (backlog 43).
            Assert.Equal(0, ScholarTuning.DecreedBenches(0));
            for (int ordinary = 1; ordinary <= 30; ordinary++)
            {
                int decreed = ScholarTuning.DecreedBenches(ordinary);
                Assert.True(decreed > ordinary, $"{decreed} benches under the decree for {ordinary} ordinary");
                if (ordinary >= 3) Assert.True(decreed < 2 * ordinary, $"{decreed} benches under the decree for {ordinary} ordinary");
            }
        }
    }
}
