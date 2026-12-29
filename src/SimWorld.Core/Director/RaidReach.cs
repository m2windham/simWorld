using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.World;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>
    /// Who can reach whom to raid them, and which of a civilization's towns a raid falls on (backlog 15).
    ///
    /// <para/><b>What was wrong.</b> RimWorld's raid picks its faction by hostility and
    /// <c>raidCommonality</c> alone (<c>IncidentWorker_RaidEnemy.TryResolveRaidFaction</c>), never by distance,
    /// and that was ported 1:1. RimWorld can afford it: it has one colony, and every faction on its planet is
    /// a caravan's walk away. This world has eight eras of it. A Stone Age tribe on another continent raided a
    /// settlement it had no boat to reach, and once a raid had its faction, the town it fell on was chosen by
    /// population alone, so the capital deep inside the realm was hit as often as the border town facing the
    /// enemy.
    ///
    /// <para/><b>The rule now, from history.</b> Raiding is bounded by the journey. A war party on foot carries
    /// what it eats and has to get home with the spoils: Neolithic raiding, from the Talheim pit to the
    /// Yanomami, is a matter of days' walk. A medieval host could march for a season and Viking crews crossed
    /// the North Sea, but kept to coasts they could see. Rail and steam carried war anywhere.
    /// <list type="bullet">
    /// <item><b>Over water</b>, by the raider's own tech (<see cref="SeaReachOf"/>): before industry, along the
    /// coast only (canoes and longships both hugged the shore); from the industrial age, across open sea.
    /// Overland routes are the caravan's own (<see cref="SeaLanes.TryRoute"/>), so a raid and a trader read the
    /// same map.</item>
    /// <item><b>How far</b>, in days of travel (<see cref="MaxTravelDays"/>), by the same reckoning caravans
    /// use (route cost times <see cref="Caravans.CaravanTicksPerMoveUtility.DefaultTicksPerMove"/>): about a
    /// week for a Neolithic war party, half a season for a medieval host, unlimited from the industrial age.
    /// These limits are this port's own (RimWorld has none to source); the tests pin their order, not the
    /// literals. On the world sizes the game ships, every faction is within a few days by that reckoning, so
    /// the water rule binds far more often than the distance one: it is there for the long arc, when a
    /// civilization spreads across a continent.</item>
    /// <item><b>Which town</b> (<see cref="ChooseTargetSettlement"/>): among the civilization's settlements the
    /// raider can reach, weighted by population as before and now also by nearness to the raider
    /// (<c>1 / (1 + days)</c>). Raiders fall on the frontier, the march facing them, which is why marches
    /// existed.</item>
    /// </list>
    /// A raid nobody can reach is refused rather than fired (<see cref="IncidentWorker_RaidEnemy"/>'s faction
    /// validator), exactly as a raid with no hostile faction is. A forced raid with a named faction (a quest's
    /// reprisal) keeps its faction; its town is the nearest-weighted pick among those it reaches, or any if it
    /// reaches none. A faction holding no settlement, or a target holding none (a test pose), is not limited:
    /// there is no journey to measure.
    ///
    /// <para/>Tribute is bound by the same reach (<see cref="Quests.TributeDemanders"/>): a demand is backed by
    /// the raid that answers a refusal, and a power that cannot raid you has no threat to sell.
    /// </summary>
    public static class RaidReach
    {
        /// <summary>The farthest a Neolithic war party travels to raid, in days. This port's own number.</summary>
        public const float NeolithicMaxTravelDays = 6f;

        /// <summary>The farthest a medieval host travels to raid, in days. This port's own number.</summary>
        public const float MedievalMaxTravelDays = 15f;

        private const float TicksPerDay = 60000f;

        [ThreadStatic] private static WorldGrid? cachedGrid;
        [ThreadStatic] private static Dictionary<(int From, int To, SeaReach Reach), float>? routeDays;

        /// <summary>How far over water <paramref name="faction"/> can carry a raid: along the coast before the
        /// industrial age, across open sea from it. A faction with no tech at all (animals) goes overland only.
        /// Every civilization, the player's too, goes by its tech level in its own age (<see cref="TechOf"/>).</summary>
        public static SeaReach SeaReachOf(Faction faction)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            return SeaReachOf(TechOf(faction));
        }

        /// <summary>
        /// The tech level <paramref name="faction"/>'s reach is reckoned by: its level in its own age
        /// (<see cref="FactionAdvancement.TechLevelOf"/>). A rival's is the world's: a borderland people whose def says
        /// Industrial used to cross open sea and raid from any distance in the Bronze age, with steamships nobody had
        /// built. The player's is the era its civilization is in, its research (<see cref="FactionAdvancement.PlayerEra"/>):
        /// its def keeps RimWorld's colony value, Industrial, and reckoned by that a stone-age band could march a
        /// strike or answer an ally's call any distance and over open sea. Its war parties now walk as far as its
        /// neighbours' of the same age, and its reach grows as its age does. A faction with no tech (animals) keeps
        /// its def's level.
        /// </summary>
        public static TechLevel TechOf(Faction faction)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            return FactionAdvancement.TechLevelOf(faction);
        }

        /// <summary>The same rule by tech level alone, for a people who hold no faction yet: a newcomer band
        /// on its way to settle (<see cref="World.MigrationReach"/>) travels the water the way a war party of
        /// the same age would.</summary>
        public static SeaReach SeaReachOf(TechLevel tech)
        {
            if (tech <= TechLevel.Animal) return SeaReach.None;
            return tech >= TechLevel.Industrial ? SeaReach.Open : SeaReach.Coastal;
        }

        /// <summary>The farthest <paramref name="faction"/> travels to raid, in days: its def's own
        /// <see cref="FactionDef.maxRaidTravelDays"/> when set, otherwise by tech, infinite from the industrial
        /// age.</summary>
        public static float MaxTravelDays(Faction faction)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            if (faction.def.maxRaidTravelDays > 0f) return faction.def.maxRaidTravelDays;
            TechLevel tech = TechOf(faction);
            if (tech >= TechLevel.Industrial) return float.PositiveInfinity;
            return tech >= TechLevel.Medieval ? MedievalMaxTravelDays : NeolithicMaxTravelDays;
        }

        /// <summary>
        /// Days of travel from the nearest of <paramref name="faction"/>'s settlements to <paramref name="toTile"/>,
        /// by its own <see cref="SeaReachOf"/>; infinite when no route exists. False when there is nothing to
        /// measure: no world grid, or a faction holding no settlement.
        /// </summary>
        public static bool TryTravelDays(Faction faction, int toTile, out float days)
        {
            days = float.PositiveInfinity;
            World.World? world = Find.World;
            WorldGrid? grid = world?.grid;
            if (grid == null || faction == null) return false;
            SeaReach reach = SeaReachOf(faction);
            bool any = false;
            foreach (CoreSettlement theirs in world!.Settlements)
            {
                if (!ReferenceEquals(theirs.faction, faction)) continue;
                any = true;
                float d = RouteDays(grid, theirs.tile, toTile, reach);
                if (d < days) days = d;
            }
            return any;
        }

        /// <summary>Whether <paramref name="faction"/> can carry a raid to <paramref name="target"/>. True when
        /// there is nothing to measure (see the class doc).</summary>
        public static bool Reaches(Faction faction, CoreSettlement target)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (!TryTravelDays(faction, target.tile, out float days)) return true;
            return days <= MaxTravelDays(faction);
        }

        /// <summary>Whether <paramref name="faction"/> can reach any of <paramref name="settlements"/>. True for an
        /// empty list: a civilization posed without settlements is not limited.</summary>
        public static bool ReachesAny(Faction faction, IReadOnlyList<CoreSettlement> settlements)
        {
            if (settlements == null || settlements.Count == 0) return true;
            for (int i = 0; i < settlements.Count; i++)
            {
                if (Reaches(faction, settlements[i])) return true;
            }
            return false;
        }

        /// <summary>Whether <paramref name="faction"/> could raid <paramref name="target"/> at all: any target
        /// that is not a civilization with settlements is not limited.</summary>
        public static bool CanRaid(Faction faction, IIncidentTarget? target) =>
            target is not CivilizationTarget civ || ReachesAny(faction, civ.Settlements);

        /// <summary>
        /// The town a raid by <paramref name="faction"/> on <paramref name="civ"/> falls on: among those it can
        /// reach, weighted by population (at least one) over <c>1 + days</c> of travel. When it reaches none (a
        /// forced raid), or nothing can be measured, the civilization's own population-weighted pick
        /// (<see cref="CivilizationTarget.ChooseTargetSettlement"/>). Null only with no settlements at all.
        /// </summary>
        public static CoreSettlement? ChooseTargetSettlement(CivilizationTarget civ, Faction faction, RandomStream rand)
        {
            if (civ == null) throw new ArgumentNullException(nameof(civ));
            if (rand == null) throw new ArgumentNullException(nameof(rand));
            IReadOnlyList<CoreSettlement> all = civ.Settlements;
            if (all.Count == 0) return null;

            var reached = new List<(CoreSettlement Settlement, float Days)>();
            for (int i = 0; i < all.Count; i++)
            {
                if (!TryTravelDays(faction, all[i].tile, out float days)) return civ.ChooseTargetSettlement(rand);
                if (days <= MaxTravelDays(faction)) reached.Add((all[i], days));
            }
            if (reached.Count == 0) return civ.ChooseTargetSettlement(rand);
            if (reached.Count == 1) return reached[0].Settlement;
            return GenCollection.TryRandomElementByWeight(reached, r => TargetWeight(r.Settlement, r.Days), rand, out var picked)
                ? picked.Settlement
                : reached[0].Settlement;
        }

        /// <summary>How likely a town <paramref name="days"/> away is to be the one raided: its people over the
        /// journey. A town twice as far away as another of the same size is a good deal less likely, never
        /// impossible.</summary>
        public static float TargetWeight(CoreSettlement settlement, float days) =>
            Math.Max(1, settlement.TotalPopulation) / (1f + Math.Max(0f, days));

        /// <summary>
        /// Days of travel from <paramref name="fromTile"/> to <paramref name="toTile"/> over water as far as
        /// <paramref name="reach"/> allows, by the caravan reckoning every raid here uses; infinite when no route
        /// exists. False when there is no world grid to measure on. The one measure a war party marching the other
        /// way (<see cref="PunitiveStrike"/>) reads, so a strike and a raid between the same two places take the
        /// same days.
        /// </summary>
        public static bool TryTravelDaysBetween(int fromTile, int toTile, SeaReach reach, out float days)
        {
            days = float.PositiveInfinity;
            WorldGrid? grid = Find.World?.grid;
            if (grid == null) return false;
            days = RouteDays(grid, fromTile, toTile, reach);
            return true;
        }

        private static float RouteDays(WorldGrid grid, int from, int to, SeaReach reach)
        {
            if (!ReferenceEquals(cachedGrid, grid) || routeDays == null)
            {
                cachedGrid = grid;
                routeDays = new Dictionary<(int, int, SeaReach), float>();
            }
            if (routeDays.TryGetValue((from, to, reach), out float days)) return days;
            days = SeaLanes.TryRoute(grid, from, to, reach, out float cost)
                ? cost * Caravans.CaravanTicksPerMoveUtility.DefaultTicksPerMove / TicksPerDay
                : float.PositiveInfinity;
            routeDays[(from, to, reach)] = days;
            return days;
        }
    }
}
