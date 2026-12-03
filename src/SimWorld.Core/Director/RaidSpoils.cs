using System.Collections.Generic;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.World;

namespace SimWorld.Director
{
    /// <summary>
    /// Which of a settlement's goods a raiding party would actually carry off, as content
    /// (<see cref="RaidSpoilsDefOf.RaidSpoils"/>). Everything is spoils unless it is named here as bulk.
    /// </summary>
    public sealed class RaidSpoilsDef : Def
    {
        /// <summary>Goods of these categories are too heavy for what they are worth to carry away.</summary>
        public List<ThingCategoryDef> bulkCategories = new List<ThingCategoryDef>();

        /// <summary>Single goods that are bulk without their whole category being so (timber, ore, coal).</summary>
        public List<ThingDef> bulkThings = new List<ThingDef>();
    }

    /// <summary>The one <see cref="RaidSpoilsDef"/>, bound in its own class so no shared DefOf file is edited.</summary>
    [DefOf]
    public static class RaidSpoilsDefOf
    {
        public static RaidSpoilsDef RaidSpoils = null!;
    }

    /// <summary>
    /// What a raid is sized from and what it takes: the market value of what a band of raiders could carry off,
    /// not of everything stacked in the yard.
    ///
    /// <para/><b>A translation, recorded.</b> RimWorld sizes raids from all of a colony's wealth, wood and
    /// stone blocks included (<c>WealthWatcher</c>). Here the storyteller reads only the settlement's goods
    /// ledger, and a town that cut far more timber than it burned (seed 2025, Dec 1: 62k logs, about 74k of its
    /// 91k wealth) drew raids twice the size of its neighbours' for a woodpile no raider would ever carry home.
    /// Raiding parties in history went for what was light and worth the walk back: grain and meat, livestock,
    /// metal, cloth, coin and plate. They did not haul away firewood, quarried stone, ore or coal; those are a
    /// town's work, not its treasure. So a raid answers to the treasure: bulk goods, named in content
    /// (<c>RaidSpoilsDefs/RaidSpoils.xml</c>), count for neither the raid's size nor its loot. People are
    /// still counted separately by the threat curve, exactly as before.
    /// </summary>
    public static class RaidSpoils
    {
        /// <summary>Whether raiders would carry this off. Unknown or absent content counts everything, as before.</summary>
        public static bool WorthCarryingOff(ThingDef def)
        {
            if (def == null) return false;
            RaidSpoilsDef? spoils = RaidSpoilsDefOf.RaidSpoils;
            if (spoils == null) return true;
            if (spoils.bulkThings.Contains(def)) return false;
            if (def.thingCategories != null)
            {
                for (int i = 0; i < def.thingCategories.Count; i++)
                {
                    if (spoils.bulkCategories.Contains(def.thingCategories[i])) return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Market value of what raiders would carry off: the settlement's stores, and its livestock (backlog 61).
        /// Herds were the first thing a raid went for, from the cattle raids of the Irish sagas to the border
        /// reivers; a town with a hundred head in its fields was worth the march where one with an empty yard
        /// was not. They walk themselves home, so weight is no objection.
        /// </summary>
        public static float ValueOf(Settlement settlement)
        {
            float total = 0f;
            foreach (KeyValuePair<ThingDef, int> entry in settlement.Stores)
            {
                if (entry.Value <= 0 || !WorthCarryingOff(entry.Key)) continue;
                total += TradeUtility.BaseMarketValue(entry.Key) * entry.Value;
            }
            Map.Map? map = settlement.InteriorMap;
            if (map != null) total += LivestockValueOf(map, settlement.faction);
            return total;
        }

        /// <summary>Whether <paramref name="animal"/> is livestock of <paramref name="owner"/>: a live, spawned,
        /// owned animal (the same "an animal with a faction is somebody's" line <c>AI.TamingInitiative</c> draws).
        /// A null owner accepts any owner.</summary>
        public static bool IsLivestockOf(Pawn animal, Faction? owner) =>
            animal != null && !animal.Dead && animal.Spawned && animal.RaceProps.Animal
            && animal.faction != null && (owner == null || ReferenceEquals(animal.faction, owner));

        /// <summary>What one head is worth: its race's market value, scaled by its life stage (a calf is not an ox).</summary>
        public static float ValueOfHead(Pawn animal) =>
            TradeUtility.BaseMarketValue(animal.def) * (animal.ageTracker?.CurLifeStage?.marketValueFactor ?? 1f);

        /// <summary>Market value of <paramref name="owner"/>'s livestock standing on <paramref name="map"/>.</summary>
        public static float LivestockValueOf(Map.Map map, Faction? owner)
        {
            float total = 0f;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (IsLivestockOf(pawns[i], owner)) total += ValueOfHead(pawns[i]);
            }
            return total;
        }

        /// <summary>How many head of <paramref name="owner"/>'s livestock stand on <paramref name="map"/>.</summary>
        public static int LivestockCount(Map.Map map, Faction? owner)
        {
            int n = 0;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (IsLivestockOf(pawns[i], owner)) n++;
            }
            return n;
        }

        /// <summary>
        /// The livestock <paramref name="raiders"/> could drive off <paramref name="map"/>: <paramref name="owner"/>'s
        /// (or, with no owner named, any people's hostile to the raiders), standing, and not already the raiders' own.
        /// </summary>
        public static List<Pawn> HerdWithinReach(Map.Map map, Faction? owner, Faction? raiders)
        {
            var herd = new List<Pawn>();
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (!IsLivestockOf(p, owner) || p.Downed) continue;
                if (raiders != null && ReferenceEquals(p.faction, raiders)) continue;
                if (owner == null && raiders != null && !p.faction!.HostileTo(raiders)) continue;
                herd.Add(p);
            }
            return herd;
        }

        /// <summary>
        /// Each raider who leaves in good order drives off this many head. A man on foot can drive a few cattle;
        /// mounted raiders drove whole herds, but the head count of a band is what limits what it can keep
        /// together on the road home. SimWorld's own number, pinned by behaviour tests.
        /// </summary>
        public const int HeadsDrivenPerRaider = 2;

        /// <summary>A raid never takes more than this share of a herd: some beasts scatter, some are penned
        /// where the raiders never reach, some are hidden. SimWorld's own number.</summary>
        public const float MaxShareOfHerdTaken = 0.5f;

        /// <summary>
        /// Raiders drive off up to <paramref name="maxHeads"/> of <paramref name="owner"/>'s livestock from
        /// <paramref name="map"/>, most valuable first (raiders took the oxen, not the hens), and hand them to
        /// <paramref name="raiders"/>. The beasts leave the map with them. Draw-free. Returns how many were taken.
        /// </summary>
        public static int DriveOffLivestock(Map.Map map, Faction? owner, Faction? raiders, int maxHeads)
        {
            if (map == null || maxHeads <= 0) return 0;
            List<Pawn> herd = HerdWithinReach(map, owner, raiders);
            // Most valuable first; ties by id so the choice never depends on list order.
            herd.Sort((a, b) =>
            {
                int byValue = ValueOfHead(b).CompareTo(ValueOfHead(a));
                return byValue != 0 ? byValue : a.thingIDNumber.CompareTo(b.thingIDNumber);
            });
            int taken = 0;
            for (int i = 0; i < herd.Count && taken < maxHeads; i++)
            {
                Pawn animal = herd[i];
                animal.jobs?.EndCurrentJob(AI.JobCondition.InterruptForced, startNewJob: false);
                animal.SetFaction(raiders);
                animal.DeSpawn();
                taken++;
            }
            return taken;
        }
    }
}
