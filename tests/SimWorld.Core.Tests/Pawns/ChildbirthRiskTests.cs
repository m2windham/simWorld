using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// What can go wrong at a birth (backlog 20, <see cref="ChildbirthRisk"/>): a stillborn child or a mother lost,
    /// each made rarer by midwifery, antisepsis and modern obstetrics. Pinned as behaviour (each step safer, none
    /// safe, rates in a band), not as the content's literals.
    /// </summary>
    public class ChildbirthRiskTests : ContentTestBase
    {
        public ChildbirthRiskTests(CoreContentFixture content) : base(content)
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

        private static Pawn NewAdult(Gender gender) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedGender: gender, fixedBiologicalAge: 25f));

        private sealed class Couple
        {
            public Pawn Husband = null!;
            public Pawn Wife = null!;
            public Family Family = null!;
        }

        private static Couple Marry()
        {
            Pawn husband = NewAdult(Gender.Male);
            Pawn wife = NewAdult(Gender.Female);
            Family family = Find.FamilyManager.FoundHousehold(husband, wife, Find.TickManager.TicksGame);
            return new Couple { Husband = husband, Wife = wife, Family = family };
        }

        private enum Outcome { NoBirth, Live, Stillborn }

        /// <summary>One birth roll for <paramref name="c"/> at the best mood and food, cooldown cleared. Says
        /// whether a child came, and alive or not; the mother's fate is read off her.</summary>
        private static Outcome Attempt(Couple c)
        {
            c.Husband.needs.mood!.CurLevel = 1f;
            c.Wife.needs.mood!.CurLevel = 1f;
            c.Husband.needs.food!.CurLevel = c.Husband.needs.food.MaxLevel;
            c.Wife.needs.food!.CurLevel = c.Wife.needs.food.MaxLevel;
            int cleared = Find.TickManager.TicksGame - DemographyTuning.MinBirthIntervalTicks;
            c.Family.lastBirthTick = cleared;

            var population = new List<Pawn> { c.Husband, c.Wife };
            Find.FamilyManager.ProcessBirths(population);
            if (population.Count == 3) return Outcome.Live;
            return c.Family.lastBirthTick != cleared ? Outcome.Stillborn : Outcome.NoBirth;
        }

        private sealed class Tally
        {
            public int Births;
            public int Stillborn;
            public int MothersLost;
        }

        /// <summary>Rolls until <paramref name="births"/> births have happened, marrying a new couple whenever a
        /// mother is lost, so every birth is at the same knowledge.</summary>
        private static Tally Run(int births)
        {
            var t = new Tally();
            Couple c = Marry();
            while (t.Births < births)
            {
                Outcome o = Attempt(c);
                if (o == Outcome.NoBirth) continue;
                t.Births++;
                if (o == Outcome.Stillborn) t.Stillborn++;
                if (c.Wife.Dead)
                {
                    t.MothersLost++;
                    c = Marry();
                }
            }
            return t;
        }

        [Fact]
        public void Knowing_nothing_a_birth_is_dangerous_but_mostly_survived()
        {
            float mother = ChildbirthRisk.MaternalDeathChance();
            float child = ChildbirthRisk.StillbirthChance();
            Assert.Equal(ChildbirthRisk.PreModernMaternalDeathChance, mother, 5);
            Assert.Equal(ChildbirthRisk.PreModernStillbirthChance, child, 5);
            Assert.InRange(mother, 0.002f, 0.03f);
            Assert.InRange(child, 0.01f, 0.1f);
        }

        /// <summary>Midwives, then clean hands, then antibiotics and transfusion: each makes a mother's death rarer
        /// and none makes it impossible, which is where the world still is.</summary>
        [Fact]
        public void Each_step_of_obstetrics_makes_a_mother_safer_and_none_makes_her_safe()
        {
            float none = ChildbirthRisk.MaternalDeathChance();
            Learn("Midwifery");
            float midwives = ChildbirthRisk.MaternalDeathChance();
            Learn("Antiseptics");
            float cleanHands = ChildbirthRisk.MaternalDeathChance();
            Learn("Biochemistry");
            float modern = ChildbirthRisk.MaternalDeathChance();

            Assert.True(midwives < none, "midwives: " + midwives);
            Assert.True(cleanHands < midwives, "antisepsis: " + cleanHands);
            Assert.True(modern < cleanHands, "modern: " + modern);
            Assert.True(modern > 0f);
            // An order of magnitude across the arc, as the record has it (about 1,000 to under 100 per 100,000).
            Assert.True(modern < none / 8f, "modern " + modern + " against " + none);
        }

        [Fact]
        public void Stillbirths_fall_with_midwifery_and_modern_obstetrics_but_not_with_antisepsis()
        {
            float none = ChildbirthRisk.StillbirthChance();
            Learn("Midwifery");
            float midwives = ChildbirthRisk.StillbirthChance();
            Learn("Antiseptics");
            float cleanHands = ChildbirthRisk.StillbirthChance();
            Learn("Biochemistry");
            float modern = ChildbirthRisk.StillbirthChance();

            Assert.True(midwives < none);
            Assert.Equal(midwives, cleanHands, 5);
            Assert.True(modern < cleanHands);
            Assert.True(modern > 0f);
        }

        /// <summary>End to end through the real birth roll: with nothing known, some children are born dead and the
        /// odd mother is lost; with everything known, both happen far less, and births themselves are untouched.</summary>
        [Fact]
        public void Through_the_birth_roll_knowledge_cuts_stillbirths_and_mothers_lost()
        {
            Rand.Current = new RandomStream(2020);
            Tally before = Run(800);

            Learn("Midwifery", "Antiseptics", "Biochemistry");
            Rand.Current = new RandomStream(2021);
            Tally after = Run(800);

            // 4% of 800 is 32; the band is wide enough for any seed and narrow enough to catch a broken wire.
            Assert.InRange(before.Stillborn, 12, 60);
            Assert.True(before.MothersLost >= 1, "no mother lost in 800 births with nothing known");
            Assert.True(before.MothersLost <= 25, "mothers lost: " + before.MothersLost);
            Assert.True(after.Stillborn < before.Stillborn, "stillborn " + before.Stillborn + " -> " + after.Stillborn);
            Assert.True(after.Stillborn > 0, "stillbirths never vanish");
            Assert.True(after.MothersLost <= before.MothersLost, "mothers " + before.MothersLost + " -> " + after.MothersLost);
        }

        [Fact]
        public void A_stillbirth_leaves_no_child_a_grieving_couple_the_usual_spacing_and_a_chronicle_line()
        {
            Couple c = Marry();
            Outcome o = Outcome.NoBirth;
            for (int seed = 0; seed < 2000 && o != Outcome.Stillborn; seed++)
            {
                Rand.Current = new RandomStream(seed * 7919 + 5);
                if (c.Wife.Dead) c = Marry();
                o = Attempt(c);
            }
            Assert.Equal(Outcome.Stillborn, o);

            Assert.Equal(Find.TickManager.TicksGame, c.Family.lastBirthTick);
            foreach (Pawn parent in new[] { c.Husband, c.Wife })
            {
                if (parent.Dead || parent.story.traits.HasTrait(Trait("Psychopath"))) continue;
                Assert.True(parent.needs.mood!.thoughts.memories.NumMemoriesOfDef(ChildbirthThoughtDefOf.Stillbirth) > 0);
            }
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Stillborn: "));
        }

        [Fact]
        public void A_mother_lost_dies_of_childbirth_her_child_lives_and_her_husband_is_free_to_remarry()
        {
            Couple c = Marry();
            Outcome o = Outcome.NoBirth;
            for (int seed = 0; seed < 5000 && !(c.Wife.Dead && o == Outcome.Live); seed++)
            {
                Rand.Current = new RandomStream(seed * 104729 + 11);
                if (c.Wife.Dead) c = Marry();
                o = Attempt(c);
            }
            Assert.True(c.Wife.Dead, "no mother lost in 5,000 tries");
            Assert.Equal(Outcome.Live, o);

            Assert.Equal(DeathCause.Childbirth, c.Wife.health.CauseOfDeath);
            Assert.False(c.Husband.Dead);
            Assert.False(c.Husband.relations.IsMarried);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.deathCause == DeathCause.Childbirth);
            Assert.Equal(c.Wife.Label + " died giving birth.", DeathReason.Describe(c.Wife, null, null));
        }

        [Fact]
        public void A_death_in_childbirth_survives_a_scribe_round_trip_of_the_ledger()
        {
            var written = new DeathLedger();
            written.Record(DeathCause.Childbirth);
            written.Record(DeathCause.Age);

            DeathLedger read = Scribe.Load<DeathLedger>(Scribe.SaveToString(written, "deaths"), "deaths");

            Assert.Equal(1, read[DeathCause.Childbirth]);
            Assert.Equal(2, read.Total);
        }
    }
}
