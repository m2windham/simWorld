using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// The map's <see cref="ThingRequestGroup.HarvestablePlant"/> list split the two ways the harvest and forage scans
    /// read it: the plants standing in a growing zone (<see cref="WorkGiver_GrowerHarvest"/>), and the plants that are
    /// no tree and stand in no growing zone (<see cref="WorkGiver_ForageWild"/>). Each keeps the list's own order.
    /// <para/>
    /// Both scans walked the whole list, every tree on the map included, on every job search, to keep the few hundred
    /// plants that are theirs: a late town's idle citizens paid that walk thousands of times a game day (backlog 120,
    /// late-game cost). The split is rebuilt whenever the list or the zone grid has changed since it was made
    /// (<see cref="ListerThings.GroupVersion"/>, <see cref="ZoneManager.GridVersion"/>), so a walk of it gives the
    /// same plants in the same order as the list walk filtered by the same test. If either changes while a caller is
    /// still walking (the one caller today, the work scan, collects before it acts), the rest is read from the live
    /// list, from the entry after the last one given, exactly as the plain walk would have gone on.
    /// <para/>
    /// What the scans keep is still decided by their own tests, which include this one: the index only spares them
    /// the plants those tests would have refused for where they stand. Nothing here is saved.
    /// </summary>
    internal static class HarvestablePlantIndex
    {
        private sealed class Split
        {
            public int GroupVersion = -1;
            public int ZoneVersion = -1;
            public readonly List<Plant> InFields = new List<Plant>();
            public readonly List<int> InFieldsAt = new List<int>();
            public readonly List<Plant> Wild = new List<Plant>();
            public readonly List<int> WildAt = new List<int>();
        }

        private static readonly ConditionalWeakTable<Map.Map, Split> Splits = new ConditionalWeakTable<Map.Map, Split>();

        /// <summary>Whether <paramref name="plant"/> stands in a growing zone on <paramref name="map"/>.</summary>
        internal static bool InField(Map.Map map, Plant plant) => map.zoneManager.ZoneAt(plant.Position) is Zone_Growing;

        /// <summary>Whether <paramref name="plant"/> is no tree and stands in no growing zone.</summary>
        internal static bool IsWild(Map.Map map, Plant plant) => !plant.def.plant!.IsTree && !InField(map, plant);

        /// <summary>Every harvestable plant on <paramref name="map"/> that stands in a growing zone, in the list's order.</summary>
        internal static IEnumerable<Plant> InFields(Map.Map map) => Walk(map, wild: false);

        /// <summary>Every harvestable plant on <paramref name="map"/> that is no tree and stands in no growing zone, in the
        /// list's order.</summary>
        internal static IEnumerable<Plant> Wild(Map.Map map) => Walk(map, wild: true);

        private static IEnumerable<Plant> Walk(Map.Map map, bool wild)
        {
            Split split = Current(map);
            List<Plant> plants = wild ? split.Wild : split.InFields;
            List<int> at = wild ? split.WildAt : split.InFieldsAt;
            int groupVersion = split.GroupVersion;
            int zoneVersion = split.ZoneVersion;
            int last = -1;
            int k = 0;
            for (; k < plants.Count; k++)
            {
                if (Changed(map, groupVersion, zoneVersion)) break;
                last = at[k];
                yield return plants[k];
            }
            if (k == plants.Count && !Changed(map, groupVersion, zoneVersion)) yield break;

            // Changed under the caller: go on as the plain walk of the live list would, from the entry after the
            // last one given. (The split itself is rebuilt by the next walk.)
            IReadOnlyList<Thing> live = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = last + 1; i < live.Count; i++)
            {
                if (live[i] is Plant plant && (wild ? IsWild(map, plant) : InField(map, plant))) yield return plant;
            }
        }

        private static bool Changed(Map.Map map, int groupVersion, int zoneVersion) =>
            map.listerThings.GroupVersion(ThingRequestGroup.HarvestablePlant) != groupVersion
            || map.zoneManager.GridVersion != zoneVersion;

        private static Split Current(Map.Map map)
        {
            Split split = Splits.GetValue(map, _ => new Split());
            int groupVersion = map.listerThings.GroupVersion(ThingRequestGroup.HarvestablePlant);
            int zoneVersion = map.zoneManager.GridVersion;
            if (split.GroupVersion == groupVersion && split.ZoneVersion == zoneVersion) return split;

            split.InFields.Clear();
            split.InFieldsAt.Clear();
            split.Wild.Clear();
            split.WildAt.Clear();
            IReadOnlyList<Thing> list = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is Plant plant)) continue;
                if (InField(map, plant))
                {
                    split.InFields.Add(plant);
                    split.InFieldsAt.Add(i);
                }
                else if (!plant.def.plant!.IsTree)
                {
                    split.Wild.Add(plant);
                    split.WildAt.Add(i);
                }
            }
            split.GroupVersion = groupVersion;
            split.ZoneVersion = zoneVersion;
            return split;
        }
    }
}
