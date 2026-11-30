using System.Collections.Generic;
using System.Linq;

using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Social;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Social
{
    /// <summary>
    /// A couple parts only once they have fallen out: never while there is simply nothing between them in memory.
    /// The sweep picks a partner at random from the whole town, so the ledger between two spouses is nearly always
    /// empty; with an empty ledger counting as unhappy, founders married on day 0 divorced on day 0 and a third of
    /// a town carried <c>Divorced</c> at any time (2026-11-29 arcs, seeds 2024, 99, 12345 and 4242).
    /// <para/>
    /// Nothing here is saved: the gate reads memories, which <see cref="SimWorld.Thoughts.MemoryThoughtHandler"/>
    /// already saves.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EmptyLedgerBreakupTests : ContentTestBase
    {
        public EmptyLedgerBreakupTests(CoreContentFixture content) : base(content)
        {
        }

        private Pawn Adult(string name)
        {
            Pawn pawn = NewHuman(name);
            pawn.ageTracker.ageBiologicalTicks = (long)(25 * GenDate.TicksPerYear);
            return pawn;
        }

        private static void Marry(Pawn a, Pawn b)
        {
            a.relations.spouseId = b.thingIDNumber;
            b.relations.spouseId = a.thingIDNumber;
        }

        private static void Insult(Pawn from, Pawn to) =>
            to.needs.mood!.thoughts.memories.TryGainMemory(SocialThoughtDefOf.Insulted, from);

        [Fact]
        public void A_couple_with_nothing_between_them_is_never_offered_a_parting()
        {
            var worker = new InteractionWorker_Breakup();

            Pawn husband = Adult("Husband"), wife = Adult("Wife");
            Marry(husband, wife);
            Assert.Equal(0f, worker.RandomSelectionWeight(husband, wife));
            Assert.Equal(0f, worker.RandomSelectionWeight(wife, husband));

            // Lovers whose first glow has worn off, with nothing else between them.
            Pawn a = Adult("A"), b = Adult("B");
            SocialUtility.AddMutualRelation(a, b, PawnRelationDefOf.Lover);
            Assert.Equal(0f, worker.RandomSelectionWeight(a, b));

            // Once one of them has been wronged by the other, it can end, from the side that was wronged.
            Insult(wife, husband);
            Assert.True(worker.RandomSelectionWeight(husband, wife) > 0f, "a wronged spouse was never offered a divorce");
            Assert.Equal(0f, worker.RandomSelectionWeight(wife, husband));
        }

        [Fact]
        public void A_town_of_new_couples_does_not_dissolve_by_itself()
        {
            // Twelve couples, married and with no history together, living alongside each other for sixty days.
            var town = new List<Pawn>();
            var couples = new List<(Pawn, Pawn)>();
            for (int i = 0; i < 12; i++)
            {
                Pawn a = Adult("A" + i), b = Adult("B" + i);
                Marry(a, b);
                town.Add(a);
                town.Add(b);
                couples.Add((a, b));
            }

            var manager = new SocialInteractionManager();
            int intervals = 60 * GenDate.TicksPerDay / SocialTuning.InteractionIntervalTicks;
            for (int round = 0; round < intervals; round++)
            {
                manager.RunInterval(town);
                // Memories fade as they do in play, so the ledger between two people is what it would be.
                foreach (Pawn p in town) p.needs.mood!.thoughts.memories.MemoryThoughtIntervalBulk(SocialTuning.InteractionIntervalTicks);
            }

            int divorced = couples.Count(c => !RomanceUtility.AreMarried(c.Item1, c.Item2));
            // A couple may genuinely fall out; most marriages outlast two months. (With an empty ledger counting
            // as unhappy, half of these couples divorced.)
            Assert.True(divorced * 4 < couples.Count, divorced + " of " + couples.Count + " couples divorced within two months");
        }
    }
}
