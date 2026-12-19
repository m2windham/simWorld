using System.Collections.Generic;
using System.Linq;

using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// Backlog 105: a newborn took the name of somebody alive or just dead, and raiders and townsfolk shared names. A
    /// baby born in the town now avoids the name of every living person of any people, and the names of the town's own
    /// dead for a generation (<see cref="TownNames.RemembranceYears"/>), unless named for a dead grandparent or sibling on
    /// purpose, which its birth line says.
    /// </summary>
    [Collection("GlobalDefs")]
    public class NewbornNamesTests : ContentTestBase
    {
        public NewbornNamesTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        /// <summary>Couples of the founding band, each with their household.</summary>
        private static List<(Family Family, Pawn A, Pawn B)> Couples(Settlement town)
        {
            var list = new List<(Family, Pawn, Pawn)>();
            foreach (IGrouping<int, Pawn> g in town.Citizens.Where(p => !p.Dead && p.relations.HasFamily).GroupBy(p => p.relations.familyId))
            {
                Pawn[] two = g.Take(2).ToArray();
                Family? f = Find.FamilyManager.GetFamily(g.Key);
                if (two.Length == 2 && f != null && two[0].gender != two[1].gender) list.Add((f, two[0], two[1]));
            }
            return list;
        }

        /// <summary>A raiding band's camp holding <paramref name="count"/> named, living raiders on its roster.</summary>
        private static Faction Band(ChoicePose pose, int count)
        {
            (Faction band, Settlement camp) = pose.Raiders("Reavers", 0);
            for (int i = 0; i < count; i++)
            {
                camp.AddCitizen(PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: band)));
            }
            return band;
        }

        [Fact]
        public void A_baby_never_takes_the_name_of_anybody_living_of_any_people()
        {
            ChoicePose pose = ChoicePose.New("newborn-names-living");
            Settlement town = pose.Home;
            Band(pose, 120);
            List<(Family Family, Pawn A, Pawn B)> couples = Couples(town);
            Assert.NotEmpty(couples);

            for (int i = 0; i < 40; i++)
            {
                (Family family, Pawn a, Pawn b) = couples[i % couples.Count];
                HashSet<string> living = TownNames.EveryLivingNick();
                Pawn baby = Find.FamilyManager.DoBirth(family, a, b, stamp: false);
                string nick = baby.Name!.ToStringShort;
                Assert.DoesNotContain(nick, living);
                town.AddCitizen(baby, Arrival.Born);
            }
            Assert.Equal(0, TownNames.DuplicateNicksAlive(pose.Player));
        }

        [Fact]
        public void A_baby_is_not_given_the_name_of_one_of_our_dead_still_remembered_unless_named_for_them()
        {
            ChoicePose pose = ChoicePose.New("newborn-names-dead");
            Settlement town = pose.Home;
            List<(Family Family, Pawn A, Pawn B)> couples = Couples(town).Take(2).ToList();
            var parents = new HashSet<Pawn>(couples.SelectMany(c => new[] { c.A, c.B }));

            // Everyone but two couples dies: the town now remembers them, and none of them is kin to the babies.
            var dead = new HashSet<string>();
            foreach (Pawn p in town.Citizens.Where(p => !p.Dead && !parents.Contains(p)).ToList())
            {
                dead.Add(p.Name!.ToStringShort);
                p.health.Kill(null, null);
            }
            Assert.NotEmpty(dead);
            Assert.True(dead.IsSubsetOf(TownNames.RememberedNicks(pose.Player)));

            for (int i = 0; i < 120; i++)
            {
                (Family family, Pawn a, Pawn b) = couples[i % couples.Count];
                Pawn baby = Find.FamilyManager.DoBirth(family, a, b, stamp: false);
                Assert.DoesNotContain(baby.Name!.ToStringShort, dead);
                town.AddCitizen(baby, Arrival.Born);
            }
        }

        [Fact]
        public void The_dead_are_forgotten_for_naming_after_a_generation()
        {
            ChoicePose pose = ChoicePose.New("newborn-names-forgotten");
            Pawn elder = pose.Home.Citizens.First(p => !p.Dead);
            string name = elder.Name!.ToStringShort;
            elder.health.Kill(null, null);
            pose.Home.SyncCitizenSpawns();
            Assert.Contains(name, TownNames.RememberedNicks(pose.Player));

            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (TownNames.RemembranceYears + 1) * GenDate.TicksPerYear);
            Assert.DoesNotContain(name, TownNames.RememberedNicks(pose.Player));
        }

        [Fact]
        public void A_raider_does_not_take_the_name_a_baby_of_ours_was_given()
        {
            ChoicePose pose = ChoicePose.New("newborn-names-raider");
            Settlement town = pose.Home;
            (Family family, Pawn a, Pawn b) = Couples(town).First();
            var babies = new List<string>();
            for (int i = 0; i < 30; i++)
            {
                Pawn baby = Find.FamilyManager.DoBirth(family, a, b, stamp: false);
                babies.Add(baby.Name!.ToStringShort);
                town.AddCitizen(baby, Arrival.Born);
                baby.health.Kill(null, null); // dead in the cradle: still a name the town has borne
            }
            town.SyncCitizenSpawns();

            (Faction band, _) = pose.Raiders("Burners", 0);
            for (int i = 0; i < 100; i++)
            {
                string raider = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Tribesperson, faction: band)).Name!.ToStringShort;
                Assert.DoesNotContain(raider, babies);
            }
        }
    }
}
