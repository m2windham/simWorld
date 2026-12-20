using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// The illnesses that took small children (<see cref="ChildhoodRisk"/>; round 6 blind review, builder seed 99:
    /// 53 births and no death in ten years). Pinned as shape, not literals: most deaths in the first year, each
    /// advance safer, never safe, hunger worse, and the death says what took the child.
    /// </summary>
    public class ChildhoodRiskTests : ContentTestBase
    {
        public ChildhoodRiskTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
            Find.FamilyManager = new FamilyManager();
        }

        private static void Learn(params string[] names)
        {
            foreach (string n in names)
            {
                Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(n));
            }
        }

        private static Pawn ChildAged(float years)
        {
            Pawn child = PawnGenerator.GenerateNewborn(PawnKindDefOf.Colonist);
            child.ageTracker.DebugSetAge(years);
            return child;
        }

        private static Pawn Adult() =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedBiologicalAge: 25f));

        [Fact]
        public void Every_advance_named_is_real_research()
        {
            foreach ((string research, float factor) in ChildhoodRisk.Advances)
            {
                Assert.NotNull(DefDatabase<ResearchProjectDef>.GetNamedSilentFail(research));
                Assert.InRange(factor, 0.01f, 0.99f);
            }
        }

        /// <summary>The first year is the dangerous one, the next four much less so, and from five a child is past it.
        /// Knowing nothing, about a quarter to a third of children die before five, as before clean water.</summary>
        [Fact]
        public void Knowing_nothing_most_childhood_deaths_come_in_the_first_year_and_none_past_five()
        {
            float baby = ChildhoodRisk.DeathChance(ChildAged(0.3f));
            float toddler = ChildhoodRisk.DeathChance(ChildAged(2.5f));
            float older = ChildhoodRisk.DeathChance(ChildAged(6f));
            float grown = ChildhoodRisk.DeathChance(Adult());

            Assert.True(baby > toddler * 3f, "baby " + baby + ", toddler " + toddler);
            Assert.True(toddler > 0f);
            Assert.Equal(0f, older);
            Assert.Equal(0f, grown);

            float survive = (1f - baby) * (1f - toddler) * (1f - toddler) * (1f - toddler) * (1f - toddler);
            Assert.InRange(1f - survive, 0.2f, 0.4f);
        }

        [Fact]
        public void Each_advance_makes_a_child_safer_and_all_of_them_never_make_it_safe()
        {
            Pawn baby = ChildAged(0.3f);
            float last = ChildhoodRisk.DeathChance(baby);
            float none = last;
            foreach ((string research, float _) in ChildhoodRisk.Advances)
            {
                Learn(research);
                float now = ChildhoodRisk.DeathChance(baby);
                Assert.True(now < last, research + ": " + last + " -> " + now);
                last = now;
            }
            Assert.True(last > 0f, "never zero");
            // About 30% before five to a few percent: the order of magnitude the record shows.
            Assert.True(last < none / 6f, "all known " + last + " against " + none);
        }

        [Fact]
        public void A_hungry_child_falls_ill_more_easily()
        {
            Pawn fed = ChildAged(2f);
            Pawn hungry = ChildAged(2f);
            Hediff starving = HediffMaker.MakeHediff(HediffDefOf.Malnutrition!, hungry);
            starving.Severity = 0.3f;
            hungry.health.AddHediff(starving);

            Assert.True(ChildhoodRisk.DeathChance(hungry) > ChildhoodRisk.DeathChance(fed) * 1.5f);
        }

        /// <summary>Through the yearly sweep: some babies are lost, the toll falls with knowledge, and a lost child
        /// dies of a named illness, counted as disease, that the letter and the chronicle can say.</summary>
        [Fact]
        public void The_yearly_sweep_takes_some_babies_names_the_fever_and_takes_fewer_once_much_is_known()
        {
            int Sweep(int seed)
            {
                Rand.Current = new RandomStream(seed);
                var population = new List<Pawn>();
                for (int i = 0; i < 300; i++) population.Add(ChildAged(0.5f));
                Find.FamilyManager.ProcessChildhoodDeaths(population);
                return population.Count(p => p.Dead);
            }

            int before = Sweep(4242);
            // 20% of 300 is 60; wide enough for any seed, narrow enough to catch a broken wire.
            Assert.InRange(before, 35, 90);

            Learn(ChildhoodRisk.Advances.Select(a => a.Research).ToArray());
            int after = Sweep(4243);
            Assert.True(after < before / 4, "before " + before + ", after " + after);
        }

        /// <summary>A child of ours taken by the sweep is a death of disease, and the letter the town gets names the
        /// illness: "has died of a childhood fever", not "has died".</summary>
        [Fact]
        public void A_child_taken_dies_of_a_childhood_fever_counted_as_disease_and_the_letter_says_so()
        {
            var ours = new SimWorld.Factions.Faction(DefDatabase<SimWorld.Factions.FactionDef>.GetNamed("PlayerCivilization"), "Ourtown", "F_Ourtown");
            Find.LetterStack = new SimWorld.Letters.LetterStack();
            Pawn? lost = null;
            for (int seed = 0; seed < 200 && lost == null; seed++)
            {
                Rand.Current = new RandomStream(seed * 7919 + 3);
                Pawn baby = ChildAged(0.4f);
                baby.faction = ours;
                var population = new List<Pawn> { baby, Adult() };
                Find.FamilyManager.ProcessChildhoodDeaths(population);
                lost = population.FirstOrDefault(p => p.Dead);
            }

            Assert.NotNull(lost);
            Assert.True(lost!.ageTracker.AgeBiologicalYearsFloat < 1f, "only the child can be taken");
            Assert.Equal(DeathCause.Disease, lost.health.CauseOfDeath);
            SimWorld.Letters.Letter letter = Find.LetterStack.LettersListForReading.Single(l => l.label == "Death: " + lost.Label);
            Assert.Contains("died of a childhood fever", letter.text);
        }

        /// <summary>Wired into the yearly demography sweep, not only callable: a year's sweep over a crowd of babies
        /// loses some of them.</summary>
        [Fact]
        public void The_demography_sweep_runs_the_childhood_roll()
        {
            Rand.Current = new RandomStream(9001);
            var population = new List<Pawn>();
            for (int i = 0; i < 100; i++) population.Add(ChildAged(0.5f));
            Find.TickManager.DebugSetTicksGame(DemographyTuning.DemographyIntervalTicks);
            Find.FamilyManager.DemographyTick(population);
            Assert.Contains(population, p => p.Dead);
        }

        [Fact]
        public void Nobody_old_enough_is_ever_taken()
        {
            Rand.Current = new RandomStream(77);
            var population = new List<Pawn>();
            for (int i = 0; i < 100; i++) population.Add(ChildAged(5.5f));
            for (int i = 0; i < 20; i++) population.Add(Adult());
            Find.FamilyManager.ProcessChildhoodDeaths(population);
            Assert.DoesNotContain(population, p => p.Dead);
        }
    }
}
