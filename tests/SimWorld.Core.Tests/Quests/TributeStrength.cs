using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.World;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// Gives the factions a test poses a strength the tribute's demander rules can read
    /// (<see cref="global::SimWorld.Quests.TributeDemanders"/>, through <see cref="DiplomacyAI.StrengthOf"/>, which
    /// counts the people in each faction's settlements in <see cref="Find.World"/>). A demand is made only by a
    /// faction clearly stronger than the player, or by an enemy not hopelessly weaker, so a fixture with no world
    /// has nobody who could make one.
    /// </summary>
    internal static class TributeStrength
    {
        /// <summary>The player's people in <see cref="Pose"/>'s default: a small town.</summary>
        public const int PlayerPeople = 10;

        /// <summary>The rival's people in <see cref="Pose"/>'s default: four times the player, so a rival on any
        /// terms but allied may demand.</summary>
        public const int RivalPeople = 40;

        /// <summary>A fresh world holding one settlement of <paramref name="playerPeople"/> for the player and one of
        /// <paramref name="rivalPeople"/> for <paramref name="rival"/>, set as <see cref="Find.World"/>.</summary>
        public static CoreWorld Pose(Faction player, Faction rival, int playerPeople = PlayerPeople, int rivalPeople = RivalPeople)
        {
            CoreWorld world = Find.World ?? new CoreWorld();
            Find.World = world;
            Add(world, player, playerPeople, "Home");
            Add(world, rival, rivalPeople, rival.name + " seat");
            return world;
        }

        /// <summary>One more settlement of <paramref name="people"/> for <paramref name="faction"/>.</summary>
        public static Settlement Add(CoreWorld world, Faction faction, int people, string name)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, world.worldObjects.Count + 100, faction, name, 0);
            if (people > 0) settlement.AddStatisticalPeople(people);
            world.worldObjects.Add(settlement);
            return settlement;
        }
    }
}
