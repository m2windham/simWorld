using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.World;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// A real generated world for the choice-letter tests (backlog 85), shaped as <c>PunitiveStrikeTests</c> shapes
    /// its own: every born faction retired, the player's seat with its founding band, and the neighbours each test
    /// adds on tiles a short march away.
    /// </summary>
    internal sealed class ChoicePose
    {
        public Game Game = null!;
        public CoreWorld World = null!;
        public Faction Player = null!;
        public Settlement Home = null!;
        public CivilizationTarget Civ = null!;
        private List<int> reachable = null!;
        private int used;

        public static ChoicePose New(string seed = "1")
        {
            Game game = Game.NewGame(SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3,
                soloStart: false, startTile: global::SimWorld.Tests.Content.WrittenOnSite.OfPopulated(seed), bandSize: 20);
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player)) f.defeated = true;
            }
            CoreWorld world = game.World!;
            Settlement home = game.CivilizationTarget.Seat!;
            Find.LetterStack = new LetterStack();
            return new ChoicePose
            {
                Game = game,
                World = world,
                Player = player,
                Home = home,
                Civ = game.CivilizationTarget,
                reachable = Reachable(world, home.tile),
            };
        }

        /// <summary>A neutral people with a village a short march away: one that could have lost a caravan.</summary>
        public Faction Neighbours(string name = "Reed Folk")
        {
            var people = new Faction(DefDatabase<FactionDef>.GetNamed("OutlanderCivilization"), name, "F_" + name.Replace(" ", ""));
            Find.FactionManager.Add(people);
            World.factions.Add(people);
            Player.SetRelationDirect(people, FactionRelationKind.Neutral, 0);
            var village = new Settlement(WorldObjectDefOf.Settlement, NextTile(), people, name + " village", 0);
            village.AddStatisticalPeople(30);
            World.worldObjects.Add(village);
            return people;
        }

        /// <summary>A hostile raiding band camped a short march away, past its first raiding day.</summary>
        public (Faction Band, Settlement Camp) Raiders(string name = "Reavers", int people = 30)
        {
            FactionDef reavers = DefDatabase<FactionDef>.GetNamed("RoughOutlanders");
            var band = new Faction(reavers, name, "F_" + name);
            Find.FactionManager.Add(band);
            World.factions.Add(band);
            Player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            var camp = new Settlement(WorldObjectDefOf.Settlement, NextTile(), band, name + " camp", 0);
            camp.AddStatisticalPeople(people);
            World.worldObjects.Add(camp);
            int earliest = (int)((reavers.earliestRaidDays + 1f) * GenDate.TicksPerDay);
            if (Find.TickManager.TicksGame < earliest) Find.TickManager.DebugSetTicksGame(earliest);
            return (band, camp);
        }

        /// <summary>Moves the clock forward to the first quarter-day the raiding season is open.</summary>
        public void IntoRaidingSeason()
        {
            int floor = (int)((DefDatabase<IncidentDef>.GetNamed("CaptiveTaken").earliestDay + 1f) * GenDate.TicksPerDay);
            if (Find.TickManager.TicksGame < floor) Find.TickManager.DebugSetTicksGame(floor);
            for (int i = 0; i < 4 * GenDate.DaysPerYear && RaidingSeason.InLull(Civ); i++)
            {
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerDay / 4);
            }
        }

        private int NextTile()
        {
            var taken = new HashSet<int>(World.Settlements.Select(s => s.tile));
            int tile = reachable.Where(t => !taken.Contains(t)).ElementAt(1 + used);
            used++;
            return tile;
        }

        private static List<int> Reachable(CoreWorld world, int from)
        {
            var list = new List<(int Tile, float Cost)>();
            WorldGrid grid = world.grid;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (b == from || grid.Tiles[b].WaterCovered) continue;
                if (SeaLanes.TryRoute(grid, from, b, SeaReach.Coastal, out float cost)) list.Add((b, cost));
            }
            return list.OrderBy(x => x.Cost).Select(x => x.Tile).ToList();
        }
    }
}
