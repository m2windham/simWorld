using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// For each growing zone, its cells in the zone's own order less those whose things already refuse sowing to
    /// anyone (<see cref="WorkGiver_GrowerSow.ReadCellThings"/> answering <see cref="WorkGiver_GrowerSow.CellThings.Refused"/>:
    /// a blueprint, frame or building there, or only the crop). A late town's fields are nearly all standing crop, and
    /// the sowing scan measured and asked every one of their cells on every job search: on seed 103 by day 900, with
    /// some 1,100 plants in its fields, that was the largest single work scan in the tick.
    /// <para/>
    /// The list is kept until something it read can have changed: a thing of the kinds the walk looks at (plant,
    /// blueprint, frame, building) coming or going anywhere on the map (<see cref="ListerThings.GroupVersion"/>), a cell
    /// changing zone (<see cref="ZoneManager.GridVersion"/>), or the zone's crop. Nothing that decides a cell's answer
    /// changes without one of those: a cell's things change by spawning and despawning, and the only things moved
    /// while spawned are pawns, the items they set down and attached fires, none of which the walk reads. So the cells
    /// it drops are exactly those the scan's own test would refuse, and the scan takes the same cell. Nothing here is
    /// saved.
    /// </summary>
    internal static class SowableCellIndex
    {
        private sealed class Entry
        {
            public int PlantVersion = -1, BlueprintVersion = -1, FrameVersion = -1, BuildingVersion = -1, ZoneVersion = -1, CellCount = -1;
            public ThingDef? Crop;
            public readonly List<IntVec3> Open = new List<IntVec3>();
        }

        private static readonly ConditionalWeakTable<Zone_Growing, Entry> Entries = new ConditionalWeakTable<Zone_Growing, Entry>();

        /// <summary>The cells of <paramref name="zone"/> the sowing scan still has to ask about, in the zone's order.</summary>
        internal static IReadOnlyList<IntVec3> OpenCells(Map.Map map, Zone_Growing zone)
        {
            ThingDef crop = zone.plantDefToGrow!;
            Entry entry = Entries.GetValue(zone, _ => new Entry());
            ListerThings lister = map.listerThings;
            int plants = lister.GroupVersion(ThingRequestGroup.Plant);
            int blueprints = lister.GroupVersion(ThingRequestGroup.Blueprint);
            int frames = lister.GroupVersion(ThingRequestGroup.BuildingFrame);
            int buildings = lister.GroupVersion(ThingRequestGroup.Building);
            int zones = map.zoneManager.GridVersion;
            IReadOnlyList<IntVec3> cells = zone.Cells;
            if (entry.PlantVersion == plants && entry.BlueprintVersion == blueprints && entry.FrameVersion == frames
                && entry.BuildingVersion == buildings && entry.ZoneVersion == zones && entry.CellCount == cells.Count
                && ReferenceEquals(entry.Crop, crop))
            {
                return entry.Open;
            }

            entry.Open.Clear();
            for (int c = 0; c < cells.Count; c++)
            {
                if (WorkGiver_GrowerSow.ReadCellThings(map, cells[c], crop, out _) != WorkGiver_GrowerSow.CellThings.Refused) entry.Open.Add(cells[c]);
            }
            entry.PlantVersion = plants;
            entry.BlueprintVersion = blueprints;
            entry.FrameVersion = frames;
            entry.BuildingVersion = buildings;
            entry.ZoneVersion = zones;
            entry.CellCount = cells.Count;
            entry.Crop = crop;
            return entry.Open;
        }
    }
}
