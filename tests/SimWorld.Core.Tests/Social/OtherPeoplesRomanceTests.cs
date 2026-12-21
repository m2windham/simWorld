using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Social;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Social
{
    /// <summary>
    /// Another people's courtships and divorces are theirs, as their weddings already are: the chronicle the player
    /// reads as their own history listed a neighbour's steward divorcing the same man twice, with no wedding between
    /// (round 6 review, rusher seed 101, days 275 and 526).
    /// </summary>
    [Collection("GlobalDefs")]
    public class OtherPeoplesRomanceTests : ContentTestBase
    {
        private readonly Faction ours;
        private readonly Faction theirs;

        public OtherPeoplesRomanceTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ourtown", "F_Ourtown");
            theirs = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), "Silverstead folk", "F_Silver");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
        }

        private Pawn Adult(Faction f)
        {
            Pawn pawn = NewHuman();
            pawn.ageTracker.ageBiologicalTicks = (long)(25 * GenDate.TicksPerYear);
            pawn.SetFaction(f);
            return pawn;
        }

        private static void Wed(Pawn a, Pawn b)
        {
            a.relations.spouseId = b.thingIDNumber;
            b.relations.spouseId = a.thingIDNumber;
        }

        private static int Lines(string prefix) =>
            Find.Storyteller.Chronicle.Count(e => (e.incidentDefName ?? "").StartsWith(prefix, System.StringComparison.Ordinal));

        [Fact]
        public void A_neighbour_couple_s_divorce_and_courtship_stay_out_of_our_chronicle()
        {
            Pawn a = Adult(theirs);
            Pawn b = Adult(theirs);
            RomanceUtility.BecomeLovers(a, b);
            Wed(a, b);
            Assert.True(RomanceUtility.TryBreakUp(a, b));

            Assert.Equal(0, Lines("Divorce: "));
            Assert.Equal(0, Lines("Romance: "));
        }

        [Fact]
        public void Our_own_divorce_and_courtship_are_still_written()
        {
            Pawn a = Adult(ours);
            Pawn b = Adult(ours);
            RomanceUtility.BecomeLovers(a, b);
            Wed(a, b);
            Assert.True(RomanceUtility.TryBreakUp(a, b));

            Assert.Equal(1, Lines("Divorce: "));
            Assert.Equal(1, Lines("Romance: "));
        }
    }
}
