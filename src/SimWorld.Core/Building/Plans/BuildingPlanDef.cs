using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Research;

namespace SimWorld.Building
{
    /// <summary>What one cell of a <see cref="BuildingPlanDef.layout"/> is.</summary>
    public enum PlanPartKind : byte
    {
        /// <summary>Not the building's: ground the plan leaves alone.</summary>
        Outside,
        /// <summary>Floor inside the walls.</summary>
        Floor,
        Wall,
        Door,
        /// <summary>Where a workbench stands (<c>w</c>): the benches of <see cref="BuildingPlanDef.benches"/>, in
        /// the plan's order.</summary>
        BenchSpot,
        /// <summary>A ward bed's head (<c>W</c>), for the care buildings; its foot is the cell behind it.</summary>
        WardBed,
        /// <summary>A ward bed's foot (<c>b</c>).</summary>
        WardBedFoot,
        /// <summary>A seat (<c>s</c>): an office holder's, a scholar's or a teacher's place.</summary>
        Seat,
        /// <summary>A stall or counter (<c>m</c>).</summary>
        Stall,
        /// <summary>An altar or gathering spot (<c>a</c>).</summary>
        Altar,
        /// <summary>A strongroom cell (<c>v</c>), where coin is kept.</summary>
        Strongroom,
    }

    /// <summary>
    /// One form of a public building: a plan of walls, doors and marked spots that builders raise the way they raise
    /// a house (buildings lane B1, <c>simworld/backlog.md</c> item 138). The house plan (<see cref="DwellingDef"/>)
    /// with more kinds of spot: a workbench, a ward bed, a seat, a stall, an altar, a strongroom.
    ///
    /// <para/><b>The problem it solves.</b> Homes and stores climbed the ages; the places a town works, heals, trades,
    /// learns and gathers in did not. The smith's forge stood in the open work yard from the Stone Age to the
    /// steam age, and a town of ninety kept its sick in the dormitory. Real towns put those under roofs of their own
    /// as they grew: the smith's roofed shop, the guild workshop, the works; the healing house, the hospital.
    ///
    /// <para/><b>RimWorld</b> has no such building: its player walls a room round a bench or a bed and the room's
    /// role is read off what stands in it (recalled). That is exactly what this draws, so everything RimWorld does to
    /// a room (temperature, roofs, fire, raids, quakes) happens to it with no new code.
    ///
    /// <para/><b>Families.</b> Each form belongs to a <see cref="family"/> and has a <see cref="rung"/> in it: the
    /// smith's workshop, then the guild workshop, then the works. A town keeps one building of a family at the newest
    /// rung its research and its size allow, and renews an older one into it (<see cref="CivicWorksInitiative"/>).
    ///
    /// <para/><b>The layout.</b> Rows of characters, the back first and the front (the side that faces the street)
    /// last, as a house's: <c>#</c> wall, <c>D</c> door, <c>.</c> floor, <c>w</c> a bench spot, <c>W</c> a ward bed's
    /// head and <c>b</c> its foot behind it, <c>s</c> a seat, <c>m</c> a stall, <c>a</c> an altar, <c>v</c> a
    /// strongroom cell, and a space or <c>,</c> for ground it keeps clear but does not enclose.
    /// </summary>
    public class BuildingPlanDef : Def, IResearchUnlockable
    {
        /// <summary>The family this form belongs to ("Forge", "Workshop", "Care" ...): a form renews into the newest
        /// form of its own family.</summary>
        public string family = "";

        /// <summary>Its place in its family; the newest rung a town may raise is the one it builds.</summary>
        public int rung;

        /// <summary>Which family the town thinks of first when it could raise several (lower first): care before the
        /// forge, the forge before the hall, money last. People notice a sick neighbour before a counting house.</summary>
        public int priority = 50;

        /// <summary>The era the form belongs to, for reading it against the arc.</summary>
        public EraDef? era;

        public List<string> layout = new List<string>();

        public List<ResearchProjectDef> researchPrerequisites = new List<ResearchProjectDef>();

        IReadOnlyList<ResearchProjectDef>? IResearchUnlockable.ResearchPrerequisites => researchPrerequisites;

        /// <summary>The fewest living townspeople a town needs before it raises this form. The steps are game scale
        /// (20, 40, 80), recorded as a translation: a town of 40 here stands for a market town.</summary>
        public int minPopulation;

        /// <summary>The benches the bench spots hold, in the plan's order (back row first, left to right, as read).
        /// A bench already standing in the town is moved inside, new before old, its bills carried.</summary>
        public List<ThingDef> benches = new List<ThingDef>();

        /// <summary>How many floors the host draws. The sim is one level; this is height, not room.</summary>
        public int storeys = 1;

        /// <summary>The wall every <c>#</c> is built as. Null: the era's wall (<see cref="StoneWallMaterials.PreferredWallDef"/>).</summary>
        public ThingDef? wallDef;

        /// <summary>Decides whether the town wants this form now. Null: <see cref="PlanWantWorker"/>, which wants a
        /// building once everything it would hold already stands in the town.</summary>
        public Type? wantWorkerClass;

        /// <summary>Fits a finished building with what it holds beyond its benches (ward beds, seats, an altar).
        /// Null: <see cref="PlanFitOutWorker"/>, which fits nothing.</summary>
        public Type? fitOutWorkerClass;

        [Unsaved] private PlanFitOutWorker? fitOutWorker;
        [Unsaved] private PlanPartKind[,]? parts;
        [Unsaved] private PlanWantWorker? wantWorker;

        /// <summary>Width (along the street) and depth of the plan.</summary>
        public IntVec2 Size => new IntVec2(layout.Count == 0 ? 0 : layout[0].Length, layout.Count);

        public PlanWantWorker WantWorker => wantWorker ??= wantWorkerClass != null
            ? (PlanWantWorker)Activator.CreateInstance(wantWorkerClass)!
            : new PlanWantWorker();

        public PlanFitOutWorker FitOutWorker => fitOutWorker ??= fitOutWorkerClass != null
            ? (PlanFitOutWorker)Activator.CreateInstance(fitOutWorkerClass)!
            : new PlanFitOutWorker();

        /// <summary>What the plan holds at (<paramref name="x"/>, <paramref name="z"/>), with z = 0 the front row.</summary>
        public PlanPartKind PartAt(int x, int z)
        {
            parts ??= Parse();
            if (x < 0 || z < 0 || x >= parts.GetLength(0) || z >= parts.GetLength(1)) return PlanPartKind.Outside;
            return parts[x, z];
        }

        public bool IsResearchFinished
        {
            get
            {
                for (int i = 0; i < researchPrerequisites.Count; i++)
                {
                    if (!researchPrerequisites[i].IsFinished) return false;
                }
                return true;
            }
        }

        /// <summary>How many cells of <paramref name="kind"/> the plan holds.</summary>
        public int Count(PlanPartKind kind)
        {
            int n = 0;
            IntVec2 size = Size;
            for (int x = 0; x < size.x; x++)
            {
                for (int z = 0; z < size.z; z++)
                {
                    if (PartAt(x, z) == kind) n++;
                }
            }
            return n;
        }

        private PlanPartKind[,] Parse()
        {
            IntVec2 size = Size;
            var result = new PlanPartKind[size.x, size.z];
            for (int row = 0; row < layout.Count; row++)
            {
                string line = layout[row];
                int z = layout.Count - 1 - row;
                for (int x = 0; x < size.x && x < line.Length; x++) result[x, z] = KindOf(line[x]);
            }
            return result;
        }

        internal const string LayoutCharacters = "#D.wWbsmav, ";

        private static PlanPartKind KindOf(char c) => c switch
        {
            '#' => PlanPartKind.Wall,
            'D' => PlanPartKind.Door,
            '.' => PlanPartKind.Floor,
            'w' => PlanPartKind.BenchSpot,
            'W' => PlanPartKind.WardBed,
            'b' => PlanPartKind.WardBedFoot,
            's' => PlanPartKind.Seat,
            'm' => PlanPartKind.Stall,
            'a' => PlanPartKind.Altar,
            'v' => PlanPartKind.Strongroom,
            _ => PlanPartKind.Outside,
        };

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (string.IsNullOrEmpty(family)) yield return defName + ": a building plan needs a family";
            if (layout.Count == 0)
            {
                yield return defName + ": a building plan needs a layout";
                yield break;
            }
            for (int i = 0; i < layout.Count; i++)
            {
                if (layout[i].Length != layout[0].Length) yield return defName + ": layout row " + i + " is not as wide as the first";
                foreach (char c in layout[i])
                {
                    if (LayoutCharacters.IndexOf(c) < 0) yield return defName + ": layout has an unknown character '" + c + "'";
                }
            }
            if (Count(PlanPartKind.Door) == 0) yield return defName + ": a building plan needs a door";
            int spots = Count(PlanPartKind.BenchSpot);
            if (spots != benches.Count)
                yield return defName + ": the layout has " + spots + " bench spots for " + benches.Count + " benches";
            IntVec2 size = Size;
            for (int x = 0; x < size.x; x++)
            {
                for (int z = 0; z < size.z; z++)
                {
                    PlanPartKind k = PartAt(x, z);
                    if (k == PlanPartKind.WardBed && PartAt(x, z + 1) != PlanPartKind.WardBedFoot)
                        yield return defName + ": the ward bed at (" + x + "," + z + ") has no foot behind it";
                }
            }
            if (wantWorkerClass != null && !typeof(PlanWantWorker).IsAssignableFrom(wantWorkerClass))
                yield return defName + ": wantWorkerClass must be a PlanWantWorker";
            if (fitOutWorkerClass != null && !typeof(PlanFitOutWorker).IsAssignableFrom(fitOutWorkerClass))
                yield return defName + ": fitOutWorkerClass must be a PlanFitOutWorker";
            if (storeys < 1) yield return defName + ": storeys must be at least 1";
        }
    }
}
