using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// An accident at the works, the Industrial age's own danger (<see cref="IncidentWorker_WorksAccident"/>; round 6
    /// blind review, Boredom C4). The mill towns paid for the machines in hands, most of all late in a long shift; the
    /// ten-hour day cut the toll. Expectations read the constants the code uses.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WorksAccidentTests : ContentTestBase
    {
        public WorksAccidentTests(CoreContentFixture content) : base(content)
        {
        }

        private static IncidentDef Def => WorksAccidentDefOf.WorksAccident;

        private static IncidentWorker_WorksAccident Worker => (IncidentWorker_WorksAccident)Def.Worker;

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static void PlayerIn(string era)
        {
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (p.era != null && p.era.order < Era(era).order) Find.ResearchManager.SetProjectFinishedForSetup(p);
            }
            Assert.Same(Era(era), Find.ResearchManager.CurrentEra);
        }

        private static ChoicePose Industrial()
        {
            ChoicePose pose = ChoicePose.New();
            PlayerIn("Industrial");
            Find.LetterStack = new LetterStack();
            return pose;
        }

        [Fact]
        public void The_accident_belongs_to_the_industrial_age_alone()
        {
            Assert.Same(Era("Industrial"), Def.minEra);
            Assert.Same(Era("Industrial"), Def.maxEra);
            Assert.IsType<IncidentWorker_WorksAccident>(Def.Worker);
            Assert.Equal("FactoryActs", WorksAccidentDefOf.FactoryActs.defName);

            ChoicePose pose = ChoicePose.New();
            Assert.False(Def.Worker.CanFireNow(new IncidentParms { target = pose.Civ }), "a band before the machines has no works");
            PlayerIn("Industrial");
            Assert.True(Def.Worker.CanFireNow(new IncidentParms { target = pose.Civ }));
        }

        [Fact]
        public void A_bigger_town_has_more_hands_at_the_machines_to_lose()
        {
            Assert.Equal(1, IncidentWorker_WorksAccident.Victims(IncidentWorker_WorksAccident.MinWorkers));
            Assert.Equal(2, IncidentWorker_WorksAccident.Victims(40));
            Assert.Equal(3, IncidentWorker_WorksAccident.Victims(200));
        }

        [Fact]
        public void Children_are_not_at_the_machines()
        {
            ChoicePose pose = ChoicePose.New();
            Pawn child = NewHuman("Pip");
            child.ageTracker.ageBiologicalTicks = (long)(IncidentWorker_WorksAccident.WorkingAge - 4) * GenDate.TicksPerYear;
            pose.Home.AddCitizen(child);
            Assert.DoesNotContain(child, IncidentWorker_WorksAccident.Workers(pose.Civ));
            Assert.True(IncidentWorker_WorksAccident.Workers(pose.Civ).All(p => p.ageTracker.AgeBiologicalYears >= IncidentWorker_WorksAccident.WorkingAge));
        }

        [Fact]
        public void Without_the_ten_hour_day_an_accident_hurts_workers_and_names_the_lever()
        {
            ChoicePose pose = Industrial();
            Assert.False(IncidentWorker_WorksAccident.TenHourDay());

            Assert.True(Worker.TryExecute(new IncidentParms { target = pose.Civ }));
            Assert.False(Worker.LastNearMiss);
            Assert.NotEmpty(Worker.LastHurt);
            Assert.All(Worker.LastHurt, p => Assert.True(p.health.hediffSet.hediffs.Any(h => h is Hediff_Injury), p.Label + " has no wound"));

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == IncidentWorker_WorksAccident.Label);
            Assert.All(Worker.LastHurt, p => Assert.Contains(p.Label, letter.text));
            Assert.Contains("by law would mean fewer tired hands", letter.text);
            Assert.Contains(WorksAccidentDefOf.FactoryActs.label!, letter.text);
            Assert.Contains(Find.Storyteller.Chronicle, e => (e.incidentDefName ?? "").StartsWith(IncidentWorker_WorksAccident.Label + ": "));
        }

        [Fact]
        public void Under_the_ten_hour_day_some_accidents_are_near_misses_that_hurt_nobody()
        {
            ChoicePose pose = Industrial();
            Assert.True(Find.God.Activate(WorksAccidentDefOf.FactoryActs));
            Assert.True(IncidentWorker_WorksAccident.TenHourDay());

            int nearMisses = 0, rested = 0, hurt = 0;
            for (int i = 0; i < 40; i++)
            {
                Find.LetterStack = new LetterStack();
                Assert.True(Worker.TryExecute(new IncidentParms { target = pose.Civ }));
                Letter letter = Find.LetterStack.LettersListForReading.Single();
                if (Worker.LastNearMiss)
                {
                    nearMisses++;
                    Assert.Empty(Worker.LastHurt);
                    Assert.Equal(IncidentWorker_WorksAccident.NearMissLabel, letter.label);
                    Assert.Contains("obody was hurt", letter.text);
                    if (letter.text.Contains("Rested hands")) rested++;
                }
                else
                {
                    hurt++;
                    Assert.DoesNotContain("by law would mean", letter.text);
                }
                // Heal the town between firings, so nobody is laid up out of the next one.
                foreach (Pawn p in IncidentWorker_WorksAccident.Workers(pose.Civ).Concat(Worker.LastHurt).ToList())
                {
                    foreach (var h in p.health.hediffSet.hediffs.OfType<Hediff_Injury>().ToList()) p.health.RemoveHediff(h);
                }
            }
            Assert.True(rested > 0, "no near miss credited to the ten-hour day in 40 accidents (" + nearMisses + " near misses)");
            Assert.True(hurt > 0, "the ten-hour day made the works perfectly safe");
        }

        [Fact]
        public void Each_mishap_reads_whole_in_both_letters()
        {
            foreach (IncidentWorker_WorksAccident.Mishap m in IncidentWorker_WorksAccident.Mishaps)
            {
                Assert.NotNull(m.Damage);
                string one = IncidentWorker_WorksAccident.Text(m, "Windcombe", new[] { "Gideon" }, tenHourDay: true);
                string two = IncidentWorker_WorksAccident.Text(m, "Windcombe", new[] { "Gideon", "Fenna" }, tenHourDay: true);
                Assert.Contains("Gideon was " + m.Hurt, one);
                Assert.Contains("Gideon and Fenna were " + m.Hurt, two);
                Assert.Contains("at the works in Windcombe", IncidentWorker_WorksAccident.NearMissText(m, "Windcombe", tenHourDay: true));
                Assert.Contains("this time", IncidentWorker_WorksAccident.NearMissText(m, "Windcombe", tenHourDay: false));
            }
        }
    }
}
