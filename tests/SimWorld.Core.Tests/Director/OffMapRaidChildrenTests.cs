using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A raid settled off the map spares small children as a fought one does (<see cref="SparedChildren"/>, backlog
    /// 94). <see cref="SettlementRaidResolver"/> drew its dead from every humanlike citizen, babies included, and
    /// counted every baby as a defender, which raised the cap on how many could die. A baby stands on no wall, and
    /// raiders who got in took or left the children; they did not choose them over the grown men with spears.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OffMapRaidChildrenTests : ContentTestBase
    {
        public OffMapRaidChildrenTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            NameUseChecker.Clear();
        }

        private static Faction Raiders(string name) =>
            new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), name, "F_" + name);

        private static Settlement Town(int grown, int children, out List<Pawn> kids)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 52, null, "Cradle", 0);
            for (int i = 0; i < grown; i++) settlement.AddCitizen(NewHuman("Grown" + i));
            kids = new List<Pawn>();
            for (int i = 0; i < children; i++)
            {
                Pawn kid = NewHuman("Kid" + i);
                kid.ageTracker.DebugSetAge(i % 2 == 0 ? 1f : 6f);
                Assert.True(SparedChildren.IsSmallChild(kid));
                settlement.AddCitizen(kid);
                kids.Add(kid);
            }
            return settlement;
        }

        [Fact]
        public void Small_children_are_not_mustered_as_defenders()
        {
            Settlement town = Town(grown: 4, children: 10, out _);
            Assert.Equal(4, SettlementRaidResolver.MusterOf(town));
            Settlement grownOnly = Town(grown: 4, children: 0, out _);
            Assert.Equal(SettlementRaidResolver.DefenceStrengthOf(grownOnly), SettlementRaidResolver.DefenceStrengthOf(town), 3);
        }

        [Fact]
        public void An_off_map_raid_kills_grown_defenders_and_never_a_small_child()
        {
            Settlement town = Town(grown: 6, children: 12, out List<Pawn> kids);
            var rand = new RandomStream(9417);
            int grownKilled = 0;
            for (int raid = 0; raid < 30; raid++)
            {
                var band = new List<Pawn>();
                for (int i = 0; i < 10; i++) band.Add(NewHuman("Raider" + raid + "_" + i));
                SettlementRaidOutcome outcome = SettlementRaidResolver.Resolve(town, band, Raiders("Band" + raid), rand);
                grownKilled += outcome.CitizensKilled;
            }
            Assert.True(grownKilled > 0, "no raid killed anyone, so this proved nothing");
            Assert.All(kids, k => Assert.False(k.Dead, k.Label + " was killed in a raid settled off the map"));
        }
    }
}
