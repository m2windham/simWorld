using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// Where a town puts a building that has no slot of its own in the compound's layout: a store the size of a real
    /// barn, a fold for the herd (works lane). The compound lays out the dormitory, its ring, the work yard and the
    /// house plots along the street (<see cref="SettlementCompound"/>); a building larger than a plot, or one that
    /// belongs at the edge of the village rather than on its street, goes on the nearest open ground outside all that.
    /// <para/>
    /// <b>Real-world blueprint.</b> A village's tithe barn, its granaries and its sheepfold stood at the edge of the
    /// houses, on their own ground, near enough to the street to cart to and from. That is the shape here: the open
    /// site nearest the town's door, with a strip of open ground round it so it never walls anything in or stands
    /// against a house.
    /// <para/>
    /// <b>What counts as open.</b> The whole footprint and its margin on the map, walkable, with no building, no
    /// blueprint and no frame on it; the footprint itself also off every zone (a field is not built over), off the
    /// compound's own ground (<see cref="SettlementCompound.Reserves"/>) and off every planned house. The margin may
    /// lie on a field or along the street: it is only kept clear, never claimed. A site must be one the town can walk
    /// to (<see cref="SettlementReach"/>) and one <see cref="GenConstruct.CanPlaceBlueprintAt"/> accepts. Both ways
    /// round are tried for a footprint that is not square.
    /// <para/>
    /// <b>It claims its own ground.</b> A town bounded by its home area could never fit a twenty-cell barn inside it,
    /// so placing one marks its ground home, as opening a back street does (<see cref="DwellingPlanner"/>). It does
    /// this only where a home area already binds.
    /// <para/>
    /// <b>Deterministic.</b> The site is the open one nearest the origin, then lowest z, then lowest x, the footprint
    /// unturned before turned: a pure function of the map, with no draw.
    /// </summary>
    public static class TownSiting
    {
        /// <summary>Open ground kept round a building the town sites here, in cells.</summary>
        public const int Margin = 1;

        /// <summary>A site found: the cell the building is placed on, the way it is turned, and the cells it covers.</summary>
        public readonly struct Site
        {
            public Site(IntVec3 cell, Rot4 rot, CellRect rect)
            {
                Cell = cell;
                Rot = rot;
                Rect = rect;
            }

            public IntVec3 Cell { get; }

            public Rot4 Rot { get; }

            public CellRect Rect { get; }
        }

        /// <summary>The town's door, or the middle of the map without a compound: where a sited building is kept near.</summary>
        public static IntVec3 Origin(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            return map.settlementCompound?.DoorCell ?? SettlementConstructionInitiative.RoadHub(map);
        }

        /// <summary>
        /// The open site nearest <paramref name="origin"/> for <paramref name="def"/> (its footprint, either way round),
        /// turned so its front faces the origin, or false when the map has none. <paramref name="accept"/>, if given,
        /// may refuse a footprint for a reason of the caller's own.
        /// </summary>
        public static bool TryFindSite(Map.Map map, ThingDef def, IntVec3 origin, out Site site, Func<CellRect, bool>? accept = null)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (def == null) throw new ArgumentNullException(nameof(def));
            return TryFindRect(map, def.size, origin, Margin, def, accept, out site);
        }

        /// <summary>
        /// The open rect of <paramref name="size"/> (either way round) nearest <paramref name="origin"/>, with
        /// <paramref name="margin"/> clear round it, whose every cell <paramref name="placing"/> could be planned on
        /// when given. The site's cell and turn are for a building of that size placed to cover the rect.
        /// </summary>
        public static bool TryFindRect(Map.Map map, IntVec2 size, IntVec3 origin, int margin, ThingDef? placing,
            Func<CellRect, bool>? accept, out Site site)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int sx = map.Size.x, sz = map.Size.z;
            var hard = new int[(sx + 1) * (sz + 1)];
            var soft = new int[(sx + 1) * (sz + 1)];
            bool[] reserved = ReservedCells(map);
            for (int z = 0; z < sz; z++)
            {
                for (int x = 0; x < sx; x++)
                {
                    var c = new IntVec3(x, 0, z);
                    int i = map.cellIndices.CellToIndex(c);
                    bool h = !map.pathGrid.Walkable(c) || map.edificeGrid[c] != null || HasSite(map, c);
                    bool s = h || reserved[i] || map.zoneManager.ZoneAt(c) != null;
                    int at = (z + 1) * (sx + 1) + (x + 1);
                    hard[at] = (h ? 1 : 0) + hard[at - 1] + hard[at - (sx + 1)] - hard[at - (sx + 1) - 1];
                    soft[at] = (s ? 1 : 0) + soft[at - 1] + soft[at - (sx + 1)] - soft[at - (sx + 1) - 1];
                }
            }

            var candidates = new List<(long Dist, int Z, int X, bool Turned)>();
            for (int turn = 0; turn < 2; turn++)
            {
                bool turned = turn == 1;
                if (turned && size.x == size.z) break;
                int w = turned ? size.z : size.x, h = turned ? size.x : size.z;
                for (int z = margin; z + h + margin <= sz; z++)
                {
                    for (int x = margin; x + w + margin <= sx; x++)
                    {
                        if (Sum(soft, sx, x, z, w, h) != 0) continue;
                        if (Sum(hard, sx, x - margin, z - margin, w + 2 * margin, h + 2 * margin) != 0) continue;
                        candidates.Add((DistanceSquared(origin, x, z, w, h), z, x, turned));
                    }
                }
            }
            candidates.Sort((a, b) =>
            {
                if (a.Dist != b.Dist) return a.Dist.CompareTo(b.Dist);
                if (a.Z != b.Z) return a.Z.CompareTo(b.Z);
                if (a.X != b.X) return a.X.CompareTo(b.X);
                return a.Turned.CompareTo(b.Turned);
            });

            IntVec3? band = SettlementReach.BandCell(map);
            for (int i = 0; i < candidates.Count; i++)
            {
                (long _, int z, int x, bool turned) = candidates[i];
                int w = turned ? size.z : size.x, h = turned ? size.x : size.z;
                var rect = new CellRect(x, z, w, h);
                Rot4 rot = Facing(rect, origin, turned);
                IntVec3 cell = SettlementCompound.PlacementCellFor(rect, rot, size);
                if (!SettlementReach.CanReach(map, band, cell)) continue;
                if (placing != null && !GenConstruct.CanPlaceBlueprintAt(placing, cell, map, out _, rot)) continue;
                if (accept != null && !accept(rect)) continue;
                site = new Site(cell, rot, rect);
                return true;
            }
            site = default;
            return false;
        }

        /// <summary>Marks <paramref name="rect"/> and the usual border round it home, where a home area binds.</summary>
        public static void ClaimHome(Map.Map map, CellRect rect)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            Area home = map.areaManager.Home;
            if (home.TrueCount == 0) return;
            foreach (IntVec3 c in rect.ExpandedBy(AutoHomeAreaMaker.BorderWidth).ClipInsideMap(map).Cells) home[c] = true;
        }

        /// <summary>
        /// Which way a building on <paramref name="rect"/> is turned so its front faces <paramref name="origin"/>.
        /// Models are authored with the front toward -Z at North, behind the facing (<see cref="SettlementCompound.RotationAt"/>),
        /// so a building north of the origin is turned South, one south of it North, one east of it West and one west
        /// of it East. An unturned footprint is North or South, a turned one East or West.
        /// </summary>
        public static Rot4 Facing(CellRect rect, IntVec3 origin, bool turned)
        {
            if (turned) return origin.x > rect.maxX ? Rot4.West : Rot4.East;
            return origin.z > rect.maxZ ? Rot4.South : Rot4.North;
        }

        private static bool[] ReservedCells(Map.Map map)
        {
            var reserved = new bool[map.cellIndices.NumGridCells];
            SettlementCompound? compound = map.settlementCompound;
            if (compound != null) Mark(map, compound.Village, reserved);
            IReadOnlyList<Dwelling> houses = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < houses.Count; i++) Mark(map, houses[i].footprint, reserved);
            IReadOnlyList<PublicBuilding> publics = CivicWorksInitiative.On(map);
            for (int i = 0; i < publics.Count; i++) Mark(map, publics[i].footprint, reserved);
            return reserved;
        }

        private static void Mark(Map.Map map, CellRect rect, bool[] into)
        {
            foreach (IntVec3 c in rect.ClipInsideMap(map).Cells) into[map.cellIndices.CellToIndex(c)] = true;
        }

        private static bool HasSite(Map.Map map, IntVec3 c)
        {
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(c);
            for (int i = 0; i < here.Count; i++)
            {
                if (here[i] is Blueprint || here[i] is Frame) return true;
            }
            return false;
        }

        private static int Sum(int[] prefix, int sx, int x, int z, int w, int h)
        {
            int row = sx + 1;
            int x1 = x + w, z1 = z + h;
            return prefix[z1 * row + x1] - prefix[z * row + x1] - prefix[z1 * row + x] + prefix[z * row + x];
        }

        private static long DistanceSquared(IntVec3 p, int x, int z, int w, int h)
        {
            long dx = p.x < x ? x - p.x : p.x > x + w - 1 ? p.x - (x + w - 1) : 0;
            long dz = p.z < z ? z - p.z : p.z > z + h - 1 ? p.z - (z + h - 1) : 0;
            return dx * dx + dz * dz;
        }
    }
}
