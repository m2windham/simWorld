using System;
using System.Collections.Generic;
using SimWorld.Map;
using SimWorld.Sim;

namespace SimWorld.Building
{
    /// <summary>
    /// A named, non-exclusive boolean-per-cell region of the map (RimWorld: <c>Verse.Area</c>). Distinct
    /// from <see cref="Zone"/> on purpose: any number of Areas can overlap the same cell and a cell can sit
    /// in both an Area and a Zone at once (a stockpile inside the home area, say) — RimWorld's own split,
    /// kept here rather than folded into Zone. This pass ships only the one Area every RimWorld map has from
    /// the start, <see cref="AreaManager.Home"/> (RimWorld: <c>Verse.Area_Home</c>). The player paints it
    /// (<see cref="Map.View.MapCommands.SetHomeArea"/>). Two things read it:
    /// <see cref="Filth.CleaningBounds"/> for where cleaning goes, and
    /// <see cref="SettlementConstructionInitiative"/> for where the settlement builds. Hauling and wandering
    /// do not read it yet.
    /// </summary>
    public sealed class Area
    {
        private readonly Map.Map map;
        private readonly bool[] grid;

        /// <summary>Kept as cells are set, as RimWorld's <c>Area.trueCountInt</c> is: cleaning asks for it once per
        /// filth it considers, and counting the grid each time was most of an idle band's job search.</summary>
        private int trueCount;

        /// <summary>Bumped on every change to <see cref="grid"/>, so <see cref="ActiveCells"/> knows when its list of
        /// true cells is stale.</summary>
        private int version;

        /// <summary>The true cells' indices in index order, as of <see cref="cachedVersion"/> (null: not built yet).
        /// A roofing area keeps its cells once they are roofed, so a late town's roofer walked the whole
        /// 40,000-cell grid to find a few thousand cells on every job search (backlog 120, late-game cost).</summary>
        private int[]? cachedIndices;

        private int cachedVersion = -1;

        public string label;

        public Area(Map.Map map, string label)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            this.label = label;
            grid = new bool[map.cellIndices.NumGridCells];
        }

        public bool this[IntVec3 c]
        {
            get => GenGrid.InBounds(c, map) && grid[map.cellIndices.CellToIndex(c)];
            set
            {
                if (!GenGrid.InBounds(c, map)) return;
                int i = map.cellIndices.CellToIndex(c);
                if (grid[i] == value) return;
                grid[i] = value;
                trueCount += value ? 1 : -1;
                version++;
            }
        }

        public int TrueCount => trueCount;

        /// <summary>Every cell in this area, in index order (RimWorld: <c>Area.ActiveCells</c>).
        /// <para/>Read from a list of the true cells kept until the area next changes, rather than by walking the whole
        /// grid each time. The cells and their order are the walk's. If the area changes while a caller is still
        /// walking (nothing in this codebase does that today), the rest is read from the live grid, from the cell after
        /// the last one given, exactly as the plain walk would have gone on.</summary>
        public IEnumerable<IntVec3> ActiveCells
        {
            get
            {
                if (trueCount == 0) yield break;
                int v = version;
                int[] indices = TrueIndicesCached();
                int last = -1;
                for (int k = 0; k < indices.Length; k++)
                {
                    if (version != v) break;
                    last = indices[k];
                    yield return map.cellIndices.IndexToCell(last);
                }
                if (version == v) yield break;
                for (int i = last + 1; i < grid.Length; i++)
                {
                    if (grid[i]) yield return map.cellIndices.IndexToCell(i);
                }
            }
        }

        /// <summary>The true cells' indices in index order, rebuilt only after a change.</summary>
        private int[] TrueIndicesCached()
        {
            if (cachedIndices == null || cachedVersion != version)
            {
                var list = new int[trueCount];
                int n = 0;
                for (int i = 0; i < grid.Length && n < list.Length; i++)
                {
                    if (grid[i]) list[n++] = i;
                }
                cachedIndices = list;
                cachedVersion = version;
            }
            return cachedIndices;
        }

        /// <summary>Saved as the list of true cell indices — an area is typically sparse relative to the
        /// whole map, so this beats <c>Map.EncodeRunLength</c>'s dense per-cell token stream for the common case.</summary>
        public void ExposeData()
        {
            List<int>? trueCells = Scribe.mode == LoadSaveMode.Saving ? TrueIndices() : null;
            Scribe_Collections.Look(ref trueCells, "trueCells", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                Array.Clear(grid, 0, grid.Length);
                trueCount = 0;
                version++;
                if (trueCells != null)
                {
                    for (int i = 0; i < trueCells.Count; i++)
                    {
                        int idx = trueCells[i];
                        if (idx >= 0 && idx < grid.Length && !grid[idx])
                        {
                            grid[idx] = true;
                            trueCount++;
                        }
                    }
                }
            }
        }

        private List<int> TrueIndices()
        {
            var list = new List<int>();
            for (int i = 0; i < grid.Length; i++)
            {
                if (grid[i]) list.Add(i);
            }
            return list;
        }
    }

    /// <summary>Owns every <see cref="Area"/> on a map (RimWorld: <c>Verse.AreaManager</c>), trimmed to the
    /// four Areas this port ships.</summary>
    public sealed class AreaManager
    {
        public Area Home { get; }

        /// <summary>Where snow is shovelled (RimWorld: <c>Verse.Area_SnowClear</c>, <c>AreaManager.SnowClear</c>):
        /// painted by the player (<see cref="Map.View.MapCommands.SetSnowClearArea"/>), read by
        /// <see cref="Weather.WorkGiver_ClearSnow"/>.</summary>
        public Area SnowClear { get; }

        /// <summary>Where a roof is to be built (RimWorld: <c>RimWorld.Area_BuildRoof</c>,
        /// <c>AreaManager.BuildRoof</c>): marked by <see cref="AutoBuildRoofAreaSetter"/> over a room its builders
        /// closed in, read by <see cref="WorkGiver_BuildRoof"/>. Cells stay marked once roofed, as RimWorld's do.</summary>
        public Area BuildRoof { get; }

        /// <summary>Where no roof is wanted (RimWorld: <c>RimWorld.Area_NoRoof</c>, <c>AreaManager.NoRoof</c>):
        /// painted by the player (<see cref="Map.View.MapCommands.SetNoRoofArea"/>). A roof standing there is taken
        /// down by <see cref="WorkGiver_RemoveRoof"/>, and <see cref="AutoBuildRoofAreaSetter"/> and
        /// <see cref="WorkGiver_BuildRoof"/> leave the cells alone: a courtyard, a smoke hole, a light well.
        /// Backlog item 54, from main's #94.</summary>
        public Area NoRoof { get; }

        public AreaManager(Map.Map map)
        {
            Home = new Area(map, "Town bounds");
            SnowClear = new Area(map, "Snow shovelling");
            BuildRoof = new Area(map, "Roofing");
            NoRoof = new Area(map, "Open to the sky");
        }

        /// <summary>The home area keeps writing at the map's own level, where saves made before the snow-clear
        /// area existed have it; the snow-clear area gets its own node so the two "trueCells" never collide.
        /// A save without that node loads with an empty snow-clear area.</summary>
        public void ExposeData()
        {
            Home.ExposeData();
            if (Scribe.EnterNode("snowClearArea"))
            {
                try
                {
                    SnowClear.ExposeData();
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
            if (Scribe.EnterNode("buildRoofArea"))
            {
                try
                {
                    BuildRoof.ExposeData();
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
            if (Scribe.EnterNode("noRoofArea"))
            {
                try
                {
                    NoRoof.ExposeData();
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
        }
    }
}
