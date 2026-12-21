using System.Collections.Generic;
using System.Linq;

using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Social;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>Scribe holder for the lane L4 pending birth and remembered dead records.</summary>
    public class PendingBirthHolder : IExposable
    {
        public List<PendingBirth>? births;
        public List<RememberedDead>? dead;

        public void ExposeData()
        {
            Scribe_Collections.Look(ref births, "births", LookMode.Deep);
            Scribe_Collections.Look(ref dead, "dead", LookMode.Deep);
        }
    }

    /// <summary>
    /// Lane L4 (stories blueprints A and C, backlog 88): lovers marry each other before any match is made for
    /// them; a match is made only for those past their early twenties; a birth comes on its own day of the year,
    /// not every child on the same day; a newborn carries the household's surname and the birth line names the
    /// parents, never "family 0".
    /// </summary>
    [Collection("GlobalDefs")]
    public class FamilyStoryTests : ContentTestBase
    {
        public FamilyStoryTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
            Find.FamilyManager = new FamilyManager();
        }

        private static Pawn NewAdult(float age, Gender gender) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedGender: gender, fixedBiologicalAge: age));

        private static List<string> Lines(string prefix) =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Where(l => l.StartsWith(prefix)).ToList();

        [Fact]
        public void Lovers_marry_each_other_before_a_match_is_made_by_seniority()
        {
            Pawn woman = NewAdult(26f, Gender.Female);   // lowest id: seniority would pair her first
            Pawn stranger = NewAdult(27f, Gender.Male);
            Pawn lover = NewAdult(25f, Gender.Male);
            woman.relations.AddDirectRelation(PawnRelationDefOf.Lover, lover.thingIDNumber);
            lover.relations.AddDirectRelation(PawnRelationDefOf.Lover, woman.thingIDNumber);

            Find.FamilyManager.ProcessMarriages(new List<Pawn> { woman, stranger, lover });

            Assert.Equal(lover.thingIDNumber, woman.relations.spouseId);
            Assert.False(stranger.relations.IsMarried);
            string wedding = Assert.Single(Lines("Wedding:"));
            Assert.Contains(woman.Label, wedding);
            Assert.Contains(lover.Label, wedding);
        }

        [Fact]
        public void A_match_is_made_for_those_past_their_early_twenties_and_not_for_the_young()
        {
            Pawn youngA = NewAdult(19f, Gender.Female);
            Pawn youngB = NewAdult(19f, Gender.Male);
            Find.FamilyManager.ProcessMarriages(new List<Pawn> { youngA, youngB });
            Assert.False(youngA.relations.IsMarried);

            Pawn olderA = NewAdult(28f, Gender.Female);
            Pawn olderB = NewAdult(30f, Gender.Male);
            Find.FamilyManager.ProcessMarriages(new List<Pawn> { olderA, olderB });
            Assert.Equal(olderB.thingIDNumber, olderA.relations.spouseId);
            Assert.Contains("in a match made for them", Assert.Single(Lines("Wedding:")));
        }

        [Fact]
        public void A_match_is_not_made_across_a_lifetime_but_lovers_may_marry_across_one()
        {
            // Seniority gives the oldest single person the first pick; a family does not hand a young woman to
            // a widower forty years older, which also left the match childless (both parents must be fertile).
            Pawn widower = NewAdult(64f, Gender.Male);
            Pawn young = NewAdult(23f, Gender.Female);
            Pawn peer = NewAdult(26f, Gender.Male);
            Find.FamilyManager.ProcessMarriages(new List<Pawn> { widower, young, peer });
            Assert.False(widower.relations.IsMarried);
            Assert.Equal(peer.thingIDNumber, young.relations.spouseId);
            Assert.True(System.Math.Abs(widower.ageTracker.AgeBiologicalYearsFloat - young.ageTracker.AgeBiologicalYearsFloat)
                > FamilyManager.ArrangedMatchMaxAgeGapYears);

            // Choice is not bound by it: lovers wed whatever their ages.
            Pawn older = NewAdult(60f, Gender.Male);
            Pawn lover = NewAdult(30f, Gender.Female);
            older.relations.AddDirectRelation(PawnRelationDefOf.Lover, lover.thingIDNumber);
            lover.relations.AddDirectRelation(PawnRelationDefOf.Lover, older.thingIDNumber);
            Find.FamilyManager.ProcessMarriages(new List<Pawn> { older, lover });
            Assert.Equal(lover.thingIDNumber, older.relations.spouseId);
        }

        [Fact]
        public void Births_come_on_their_own_day_of_the_year_and_name_the_parents()
        {
            var dueDays = new HashSet<int>();
            var couples = new List<Pawn>();
            for (int c = 0; c < 12; c++)
            {
                Pawn husband = NewAdult(25f, Gender.Male);
                Pawn wife = NewAdult(24f, Gender.Female);
                Find.FamilyManager.FoundHousehold(husband, wife, 0);
                couples.Add(husband);
                couples.Add(wife);
            }

            int year = DemographyTuning.DemographyIntervalTicks;
            for (int attempt = 0; attempt < 20 && Find.FamilyManager.PendingBirths.Count < 3; attempt++)
            {
                foreach (Pawn p in couples)
                {
                    p.needs.mood!.CurLevel = 1f;
                    p.needs.food!.CurLevel = p.needs.food.MaxLevel;
                }
                foreach (Family f in Find.FamilyManager.Families) f.lastBirthTick = -DemographyTuning.MinBirthIntervalTicks;
                Rand.Current = new RandomStream(attempt * 31 + 7);
                Find.TickManager.DebugSetTicksGame(year);
                Find.FamilyManager.DemographyTick(new List<Pawn>(couples));
            }
            Assert.True(Find.FamilyManager.PendingBirths.Count >= 3);
            foreach (PendingBirth b in Find.FamilyManager.PendingBirths)
            {
                Assert.True(b.dueTick > year && b.dueTick <= 2 * year);
                dueDays.Add(GenDate.DaysPassedAt(b.dueTick));
            }
            // Not every child on one day of the year.
            Assert.True(dueDays.Count > 1);

            // Nothing is born before its day; on it, the child arrives with the household's name.
            var population = new List<Pawn>(couples);
            int firstDue = Find.FamilyManager.PendingBirths.Min(b => b.dueTick);
            int pending = Find.FamilyManager.PendingBirths.Count;
            int deliverAt = (firstDue / FamilyManager.DeliveryCheckTicks + 1) * FamilyManager.DeliveryCheckTicks;
            Find.TickManager.DebugSetTicksGame(deliverAt);
            Find.FamilyManager.DeliverDueBirths(population);
            Assert.True(Find.FamilyManager.PendingBirths.Count < pending);
            Assert.True(population.Count > couples.Count || Lines("Stillborn:").Count > 0);

            foreach (string line in Lines("Birth:"))
            {
                Assert.DoesNotContain("family", line);
                Assert.Contains(" of ", line);
            }
            foreach (Pawn baby in population.Skip(couples.Count))
            {
                Family family = Find.FamilyManager.GetFamily(baby.relations.familyId)!;
                Assert.Equal(family.surname, ((NameTriple)baby.Name!).last);
            }
        }

        [Fact]
        public void A_mother_gone_from_the_town_does_not_bear_her_child_there()
        {
            // Round 6, chaotic seed 99: a son born at Bramblemarsh on day 112 to Juniper, sold away on day 31.
            var couples = new List<Pawn>();
            for (int c = 0; c < 12; c++)
            {
                Pawn husband = NewAdult(25f, Gender.Male);
                Pawn wife = NewAdult(24f, Gender.Female);
                Find.FamilyManager.FoundHousehold(husband, wife, 0);
                couples.Add(husband);
                couples.Add(wife);
            }
            int year = DemographyTuning.DemographyIntervalTicks;
            for (int attempt = 0; attempt < 20 && Find.FamilyManager.PendingBirths.Count < 1; attempt++)
            {
                foreach (Pawn p in couples)
                {
                    p.needs.mood!.CurLevel = 1f;
                    p.needs.food!.CurLevel = p.needs.food.MaxLevel;
                }
                foreach (Family f in Find.FamilyManager.Families) f.lastBirthTick = -DemographyTuning.MinBirthIntervalTicks;
                Rand.Current = new RandomStream(attempt * 31 + 7);
                Find.TickManager.DebugSetTicksGame(year);
                Find.FamilyManager.DemographyTick(new List<Pawn>(couples));
            }
            PendingBirth birth = Find.FamilyManager.PendingBirths.First();
            int[] parents = { birth.parentIdA, birth.parentIdB };

            // The roster the town sweeps no longer holds either parent; long past the due day, nobody is born here.
            var population = couples.Where(p => !parents.Contains(p.thingIDNumber)).ToList();
            int before = population.Count;
            Find.TickManager.DebugSetTicksGame(((birth.dueTick + 2 * year) / FamilyManager.DeliveryCheckTicks + 1) * FamilyManager.DeliveryCheckTicks);
            Find.FamilyManager.DeliverDueBirths(population);
            Assert.DoesNotContain(Find.FamilyManager.PendingBirths, b => b.dueTick == birth.dueTick && b.familyId == birth.familyId);
            Assert.DoesNotContain(population.Skip(before), baby => baby.relations.familyId == birth.familyId);
        }

        [Fact]
        public void Pending_births_and_the_remembered_dead_round_trip()
        {
            var holder = new PendingBirthHolder
            {
                births = new List<PendingBirth>
                {
                    new PendingBirth { familyId = 3, parentIdA = 10, parentIdB = 11, dueTick = 123456, stillborn = true, motherLost = false },
                },
                dead = new List<RememberedDead>
                {
                    new RememberedDead { id = 7, first = "Elowen", nick = "Elowen", gender = Gender.Female, deathTick = 999 },
                },
            };
            string xml = Scribe.SaveToString(holder, "root");
            PendingBirthHolder loaded = Scribe.Load<PendingBirthHolder>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            PendingBirth b = Assert.Single(loaded.births!);
            Assert.Equal((3, 10, 11, 123456, true, false), (b.familyId, b.parentIdA, b.parentIdB, b.dueTick, b.stillborn, b.motherLost));
            RememberedDead d = Assert.Single(loaded.dead!);
            Assert.Equal((7, "Elowen", "Elowen", Gender.Female, 999), (d.id, d.first, d.nick, d.gender, d.deathTick));
        }
    }
}
