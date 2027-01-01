using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Research;

namespace SimWorld.Building
{
    /// <summary>
    /// A denser form of home (buildings lane B8, <c>docs/design/dense-homes.md</c>): several households in one
    /// building, laid as a row of <see cref="DwellingDef"/> units (<see cref="DwellingDef.blockUnit"/>) that share
    /// their side walls. Each unit is one household's home with its own room, door and beds, an ordinary
    /// <see cref="Dwelling"/> to everything that houses, furnishes, heats, repairs and renews, so home assignment
    /// needs nothing new.
    /// <para/>
    /// <b>Two shapes, one mechanism.</b> A unit that has its own door on the street makes a row: Bronze houses built
    /// wall to wall, the Medieval shop house, the Industrial terrace. Units whose doors open onto a hall running
    /// behind the block's front wall, with one door on the street between them, make a tenement or an apartment
    /// block: the hall is the units' own front rows, laid so they join (<see cref="SharedEntrance"/>).
    /// <para/>
    /// <b>When.</b> The age opens the form (<see cref="researchPrerequisites"/>) and crowding decides whether the
    /// town uses it: only when no detached plot is free within <see cref="DenseHomes.WalkCells"/> of the town's door
    /// (<see cref="DenseHomes.Crowded"/>), and only in a town of <see cref="minPopulation"/> or more. RimWorld has
    /// nothing to port: its player draws every wall, and a colony never outgrows its ground.
    /// </summary>
    public class HomeBlockDef : Def, IResearchUnlockable
    {
        /// <summary>Of the forms a crowded town knows, the highest rung is the one it builds.</summary>
        public int rung;

        /// <summary>The era the form belongs to, for reading it against the arc.</summary>
        public EraDef? era;

        public List<ResearchProjectDef> researchPrerequisites = new List<ResearchProjectDef>();

        IReadOnlyList<ResearchProjectDef>? IResearchUnlockable.ResearchPrerequisites => researchPrerequisites;

        /// <summary>The fewest living townspeople before the form is built: the public buildings' game-scale steps
        /// (20, 40, 80). A row house is a market town's; a tenement a city's.</summary>
        public int minPopulation;

        /// <summary>The units along the street, west to east as a block turned North is drawn. Neighbours share the
        /// column where one ends and the next begins, so every unit must be as deep as the first, and the shared
        /// column must read the same in both (content test).</summary>
        public List<DwellingDef> units = new List<DwellingDef>();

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

        /// <summary>Width along the street: each unit after the first adds its width less the wall it shares.</summary>
        public IntVec2 Size
        {
            get
            {
                if (units.Count == 0) return new IntVec2(0, 0);
                int width = units[0].Size.x;
                for (int i = 1; i < units.Count; i++) width += units[i].Size.x - 1;
                return new IntVec2(width, units[0].Size.z);
            }
        }

        /// <summary>Where unit <paramref name="index"/>'s plan begins along the block, as drawn (turned North).</summary>
        public int UnitOffset(int index)
        {
            int x = 0;
            for (int i = 0; i < index; i++) x += units[i].Size.x - 1;
            return x;
        }

        /// <summary>Whether some unit has no door of its own on the street, so its household comes and goes by the
        /// block's one street door: a tenement or an apartment block, not a row. A row's houses are renewed one at a
        /// time on their own plots (<see cref="DenseHomes.RowRenewalFor"/>); a shared hall's are not.</summary>
        public bool SharedEntrance
        {
            get
            {
                for (int i = 0; i < units.Count; i++)
                {
                    if (!DenseHomes.HasStreetDoor(units[i])) return true;
                }
                return false;
            }
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (units.Count < 2) yield return defName + ": a block holds at least two households";
            if (units.Count == 0) yield break;
            int depth = units[0].Size.z;
            bool streetDoor = false;
            for (int i = 0; i < units.Count; i++)
            {
                DwellingDef u = units[i];
                if (!u.blockUnit) yield return defName + ": unit " + u.defName + " is not marked blockUnit";
                if (u.Size.z != depth) yield return defName + ": unit " + u.defName + " is not as deep as the first";
                if (era != null && !ReferenceEquals(u.era, era)) yield return defName + ": unit " + u.defName + " belongs to another era than its block";
                if (DenseHomes.HasStreetDoor(u)) streetDoor = true;
                if (i == 0) continue;
                DwellingDef left = units[i - 1];
                for (int z = 0; z < depth; z++)
                {
                    if (left.PartAt(left.Size.x - 1, z) != u.PartAt(0, z))
                    {
                        yield return defName + ": units " + left.defName + " and " + u.defName + " disagree on their shared wall at row " + z;
                        break;
                    }
                }
            }
            if (!streetDoor) yield return defName + ": a block needs a door on the street";
        }
    }
}
