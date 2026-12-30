using System.Collections.Generic;
using System.Linq;

using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// A birth rolled at the year's turn and due on its own day later in the year (backlog 88) is dropped when the
    /// mother dies before it, and still comes when only the father has died (a child born after its father's death is
    /// an old story). The spreading keeps the yearly rate: one roll a year at the couple's own chance.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PendingBirthDeathTests : ContentTestBase
    {
        public PendingBirthDeathTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
            Find.FamilyManager = new FamilyManager();
        }

        private static Pawn NewAdult(float age, Gender gender) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedGender: gender, fixedBiologicalAge: age));

        private static List<string> Lines(string prefix) =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Where(l => l.StartsWith(prefix)).ToList();

        /// <summary>Twelve well-fed, happy couples rolled at the year's turn until one birth is pending.</summary>
        private static (List<Pawn> Couples, PendingBirth Birth) OneBirthPending()
        {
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
            // A live birth with the mother safe, so the test reads the parents' deaths and nothing else.
            birth.stillborn = false;
            birth.motherLost = false;
            return (couples, birth);
        }

        private static void ToDueDay(PendingBirth birth) =>
            Find.TickManager.DebugSetTicksGame((birth.dueTick / FamilyManager.DeliveryCheckTicks + 1) * FamilyManager.DeliveryCheckTicks);

        [Fact]
        public void A_birth_is_dropped_when_the_mother_dies_before_it()
        {
            (List<Pawn> couples, PendingBirth birth) = OneBirthPending();
            Pawn a = couples.Single(p => p.thingIDNumber == birth.parentIdA);
            Pawn b = couples.Single(p => p.thingIDNumber == birth.parentIdB);
            Pawn mother = ChildbirthRisk.MotherOf(a, b)!;
            Find.FamilyManager.HandleDeath(mother, DeathCause.Disease, couples.ToDictionary(p => p.thingIDNumber));

            var population = new List<Pawn>(couples);
            ToDueDay(birth);
            Find.FamilyManager.DeliverDueBirths(population);

            Assert.DoesNotContain(birth, Find.FamilyManager.PendingBirths);
            Assert.DoesNotContain(population.Skip(couples.Count), baby => baby.relations.familyId == birth.familyId);
            Assert.DoesNotContain(Lines("Birth:"), l => l.Contains(mother.Label));
        }

        [Fact]
        public void A_child_whose_father_died_before_the_birth_is_still_born()
        {
            (List<Pawn> couples, PendingBirth birth) = OneBirthPending();
            Pawn a = couples.Single(p => p.thingIDNumber == birth.parentIdA);
            Pawn b = couples.Single(p => p.thingIDNumber == birth.parentIdB);
            Pawn mother = ChildbirthRisk.MotherOf(a, b)!;
            Pawn father = ReferenceEquals(mother, a) ? b : a;
            Find.FamilyManager.HandleDeath(father, DeathCause.Disease, couples.ToDictionary(p => p.thingIDNumber));

            // The town prunes its dead: the father is no longer on the roster when the child comes.
            var population = couples.Where(p => !ReferenceEquals(p, father)).ToList();
            int before = population.Count;
            ToDueDay(birth);
            Find.FamilyManager.DeliverDueBirths(population);

            Pawn baby = Assert.Single(population.Skip(before), p => p.relations.familyId == birth.familyId);
            Assert.Contains(father.thingIDNumber, new[] { baby.relations.parentIdA, baby.relations.parentIdB });
            Assert.Contains(Lines("Birth:"), l => l.Contains("father's death"));
        }

        [Fact]
        public void Spreading_births_through_the_year_keeps_the_yearly_rate()
        {
            // One couple, many years each on a seed of its own: the share of years with a birth rolled is the couple's
            // own chance, as when births were delivered at the turn. A band of the binomial spread, not a literal.
            Pawn husband = NewAdult(25f, Gender.Male);
            Pawn wife = NewAdult(24f, Gender.Female);
            Family family = Find.FamilyManager.FoundHousehold(husband, wife, 0);
            husband.needs.mood!.CurLevel = 0.5f;
            wife.needs.mood!.CurLevel = 0.5f;
            float chance = FamilyManager.BirthChanceFor(husband, wife);
            Assert.InRange(chance, 0.05f, 0.95f);

            const int Years = 400;
            int rolled = 0;
            int year = DemographyTuning.DemographyIntervalTicks;
            for (int y = 0; y < Years; y++)
            {
                Find.FamilyManager.CancelPendingBirthsForTest();
                family.lastBirthTick = -DemographyTuning.MinBirthIntervalTicks;
                Rand.Current = new RandomStream(1000 + y);
                Find.TickManager.DebugSetTicksGame(year);
                Find.FamilyManager.DemographyTick(new List<Pawn> { husband, wife });
                if (Find.FamilyManager.PendingBirths.Count > 0)
                {
                    rolled++;
                    Assert.All(Find.FamilyManager.PendingBirths, b => Assert.InRange(b.dueTick, year + 1, 2 * year));
                }
            }
            double expected = Years * chance;
            double sd = System.Math.Sqrt(Years * chance * (1 - chance));
            Assert.InRange(rolled, expected - 4 * sd, expected + 4 * sd);
        }
    }
}
