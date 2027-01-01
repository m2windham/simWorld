using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// The plants on a map that <see cref="WorkGiver_PlantsCut.ShouldBeCut"/> marks for cutting, in the plant list's
    /// order. A late town with weeds in its fields had the cutting scan walk every field cell and then every plant on
    /// the map, asking each where it stands, on every job search: on seed 103 after day 900 the largest work scan left.
    /// <para/>
    /// The list is kept until something <see cref="WorkGiver_PlantsCut.ShouldBeCut"/> reads can have changed: a plant,
    /// blueprint or frame coming or going (<see cref="ListerThings.GroupVersion"/>), a cell changing zone
    /// (<see cref="ZoneManager.GridVersion"/>), or a growing zone's sowing switch or crop, which are compared zone by
    /// zone. A plant stands where it was spawned until it despawns, and a blueprint or frame likewise, so nothing else
    /// moves the answer. Nothing here is saved.
    /// </summary>
    internal static class PlantsToCutIndex
    {
        private sealed class Entry
        {
            public int PlantVersion = -1, BlueprintVersion = -1, FrameVersion = -1, ZoneVersion = -1;
            public readonly List<(Zone_Growing Zone, bool AllowSow, ThingDef? Crop)> Fields = new List<(Zone_Growing, bool, ThingDef?)>();
            public readonly List<Thing> Plants = new List<Thing>();
        }

        private static readonly ConditionalWeakTable<Map.Map, Entry> Entries = new ConditionalWeakTable<Map.Map, Entry>();

        /// <summary>Every plant on <paramref name="map"/> to be cut, in the plant list's order.</summary>
        internal static IReadOnlyList<Thing> On(Map.Map map)
        {
            Entry entry = Entries.GetValue(map, _ => new Entry());
            ListerThings lister = map.listerThings;
            int plants = lister.GroupVersion(ThingRequestGroup.Plant);
            int blueprints = lister.GroupVersion(ThingRequestGroup.Blueprint);
            int frames = lister.GroupVersion(ThingRequestGroup.BuildingFrame);
            int zones = map.zoneManager.GridVersion;
            if (entry.PlantVersion == plants && entry.BlueprintVersion == blueprints && entry.FrameVersion == frames
                && entry.ZoneVersion == zones && FieldsUnchanged(map, entry.Fields))
            {
                return entry.Plants;
            }

            entry.Plants.Clear();
            switch (CandidatesAtSites(map, out Plant? sole))
            {
                case 0:
                    break;
                case 1:
                    entry.Plants.Add(sole!);
                    break;
                default:
                    IReadOnlyList<Thing> all = lister.ThingsInGroup(ThingRequestGroup.Plant);
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (all[i] is Plant plant && WorkGiver_PlantsCut.ShouldBeCut(plant)) entry.Plants.Add(plant);
                    }
                    break;
            }
            entry.Fields.Clear();
            IReadOnlyList<Zone> zoneList = map.zoneManager.AllZones;
            for (int z = 0; z < zoneList.Count; z++)
            {
                if (zoneList[z] is Zone_Growing growing) entry.Fields.Add((growing, growing.allowSow, growing.plantDefToGrow));
            }
            entry.PlantVersion = plants;
            entry.BlueprintVersion = blueprints;
            entry.FrameVersion = frames;
            entry.ZoneVersion = zones;
            return entry.Plants;
        }

        /// <summary>
        /// How many distinct plants of the plant list <see cref="WorkGiver_PlantsCut.ShouldBeCut"/> marks, counted no
        /// further than two, found from the only cells such a plant can stand on: the cells of every growing zone that
        /// sows a crop, and the footprint of every blueprint and frame. <paramref name="sole"/> is the one, when there is
        /// exactly one. Almost always they hold none such, or one, and that is the whole list; only with two or more is
        /// the plant list walked, for its order, so a rebuild costs no more than the scan did before the list was kept
        /// (a wild plant coming or going anywhere on the map starts one).
        /// </summary>
        private static int CandidatesAtSites(Map.Map map, out Plant? sole)
        {
            sole = null;
            IReadOnlyList<Zone> zones = map.zoneManager.AllZones;
            for (int z = 0; z < zones.Count; z++)
            {
                if (!(zones[z] is Zone_Growing growing) || !growing.allowSow || growing.plantDefToGrow == null) continue;
                IReadOnlyList<IntVec3> cells = growing.Cells;
                for (int i = 0; i < cells.Count; i++)
                {
                    if (!CountAt(map, cells[i], ref sole)) return 2;
                }
            }
            if (!CountUnderSites(map, map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), ref sole)) return 2;
            if (!CountUnderSites(map, map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame), ref sole)) return 2;
            return sole == null ? 0 : 1;
        }

        private static bool CountUnderSites(Map.Map map, IReadOnlyList<Thing> sites, ref Plant? sole)
        {
            for (int s = 0; s < sites.Count; s++)
            {
                CellRect rect = sites[s].OccupiedRect();
                for (int z = rect.minZ; z <= rect.maxZ; z++)
                {
                    for (int x = rect.minX; x <= rect.maxX; x++)
                    {
                        if (!CountAt(map, new IntVec3(x, 0, z), ref sole)) return false;
                    }
                }
            }
            return true;
        }

        /// <summary>Notes the plant-list plant on <paramref name="cell"/> that
        /// <see cref="WorkGiver_PlantsCut.ShouldBeCut"/> marks; false once a second, different one turns up.</summary>
        private static bool CountAt(Map.Map map, IntVec3 cell, ref Plant? sole)
        {
            if (!GenGrid.InBounds(cell, map)) return true;
            IReadOnlyList<Thing> things = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < things.Count; i++)
            {
                if (!(things[i] is Plant plant) || plant.def.category != ThingCategory.Plant || !WorkGiver_PlantsCut.ShouldBeCut(plant)) continue;
                if (sole == null) sole = plant;
                else if (!ReferenceEquals(sole, plant)) return false;
            }
            return true;
        }

        /// <summary>Whether the map's growing zones are the ones recorded, in order, with the same switch and crop.</summary>
        private static bool FieldsUnchanged(Map.Map map, List<(Zone_Growing Zone, bool AllowSow, ThingDef? Crop)> fields)
        {
            IReadOnlyList<Zone> zoneList = map.zoneManager.AllZones;
            int k = 0;
            for (int z = 0; z < zoneList.Count; z++)
            {
                if (!(zoneList[z] is Zone_Growing growing)) continue;
                if (k >= fields.Count) return false;
                (Zone_Growing zone, bool allowSow, ThingDef? crop) = fields[k++];
                if (!ReferenceEquals(zone, growing) || allowSow != growing.allowSow || !ReferenceEquals(crop, growing.plantDefToGrow)) return false;
            }
            return k == fields.Count;
        }
    }
}
