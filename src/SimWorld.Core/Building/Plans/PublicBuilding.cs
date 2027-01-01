using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// One public building on the map: a <see cref="BuildingPlanDef"/> laid on its own site, facing the town's door
    /// (buildings lane B1). Like a <see cref="Dwelling"/>, the building itself is the walls, doors and benches standing
    /// on the map, raised from blueprints; this record is only where the plan lies, which way it faces, and where it
    /// stands in its renewal.
    /// </summary>
    public sealed class PublicBuilding : IExposable
    {
        public BuildingPlanDef def = null!;

        /// <summary>The plan's footprint on the map.</summary>
        public CellRect footprint;

        /// <summary>Which way the front faces, in RimWorld's building sense: North puts the front (the plan's last
        /// row) on the footprint's south edge, East on its west edge, as <see cref="TownSiting.Facing"/> turns a
        /// building to face the town's door.</summary>
        public Rot4 rot = Rot4.North;

        /// <summary>Unique on its map, never reused (<see cref="SettlementCompound.EnsurePublicBuildingIds"/>).</summary>
        public int id;

        /// <summary>The tick every wall and door first stood, or <see cref="Building.UnknownBuiltTick"/>.</summary>
        public int completedTick = Building.UnknownBuiltTick;

        /// <summary>The building raised to replace this one, by <see cref="id"/>, or 0.</summary>
        public int replacedById;

        /// <summary>The building this one replaces, by <see cref="id"/>, or 0 once the old one is gone.</summary>
        public int replacesId;

        /// <summary>Its benches have moved to the building that replaces it, and it is coming down.</summary>
        public bool beingDemolished;

        /// <summary>Kept on purpose: never renewed.</summary>
        public bool isHeritage;

        /// <summary>The bench spots whose bench has taken over from the town's bench outside (or found none to take
        /// over), so a bench built later in the yard is never pulled in. Saved as two lists of ints, as a zone's cells.</summary>
        public List<IntVec3> adoptedSpots = new List<IntVec3>();

        /// <summary>For Scribe.</summary>
        public PublicBuilding()
        {
        }

        public PublicBuilding(BuildingPlanDef def, CellRect footprint, Rot4 rot)
        {
            this.def = def;
            this.footprint = footprint;
            this.rot = rot;
        }

        public bool IsComplete => completedTick != Building.UnknownBuiltTick;

        /// <summary>The footprint and the path of one cell round it (<see cref="CivicTuning.SiteMargin"/>) that keeps its
        /// doors open onto the street: what nothing else may be laid on.</summary>
        public CellRect Grounds => footprint.ExpandedBy(CivicTuning.SiteMargin);

        /// <summary>
        /// The map cell of the plan's (<paramref name="x"/>, <paramref name="z"/>), z = 0 the front row and x running
        /// to the right of someone standing in front of it. North and South are a house's two ways; East and West are
        /// the plan turned a quarter, its depth along x.
        /// </summary>
        public IntVec3 CellAt(int x, int z)
        {
            if (rot == Rot4.South) return new IntVec3(footprint.maxX - x, 0, footprint.maxZ - z);
            if (rot == Rot4.East) return new IntVec3(footprint.minX + z, 0, footprint.maxZ - x);
            if (rot == Rot4.West) return new IntVec3(footprint.maxX - z, 0, footprint.minZ + x);
            return new IntVec3(footprint.minX + x, 0, footprint.minZ + z);
        }

        /// <summary>The footprint a plan of <paramref name="size"/> covers laid at <paramref name="min"/> facing
        /// <paramref name="rot"/>: turned a quarter, its width and depth swap.</summary>
        public static CellRect FootprintAt(IntVec3 min, IntVec2 size, Rot4 rot)
        {
            bool turned = rot == Rot4.East || rot == Rot4.West;
            return new CellRect(min.x, min.z, turned ? size.z : size.x, turned ? size.x : size.z);
        }

        /// <summary>Every wall and door of the plan, each with its cell and the way a door lies in its wall.</summary>
        public IEnumerable<(PlanPartKind Kind, IntVec3 Cell, Rot4 Rot)> Shell
        {
            get
            {
                IntVec2 size = def.Size;
                for (int z = 0; z < size.z; z++)
                {
                    for (int x = 0; x < size.x; x++)
                    {
                        PlanPartKind kind = def.PartAt(x, z);
                        if (kind == PlanPartKind.Wall) yield return (kind, CellAt(x, z), Rot4.North);
                        else if (kind == PlanPartKind.Door) yield return (kind, CellAt(x, z), DoorRotation(x, z));
                    }
                }
            }
        }

        /// <summary>The bench spots, in the plan's order (back row first, left to right as the layout reads), each
        /// with the bench it holds.</summary>
        public IEnumerable<(ThingDef Bench, IntVec3 Cell)> BenchSpots
        {
            get
            {
                int i = 0;
                for (int row = 0; row < def.layout.Count; row++)
                {
                    int z = def.layout.Count - 1 - row;
                    for (int x = 0; x < def.Size.x; x++)
                    {
                        if (def.PartAt(x, z) != PlanPartKind.BenchSpot) continue;
                        if (i < def.benches.Count) yield return (def.benches[i], CellAt(x, z));
                        i++;
                    }
                }
            }
        }

        /// <summary>The cells of <paramref name="kind"/>.</summary>
        public IEnumerable<IntVec3> Spots(PlanPartKind kind)
        {
            IntVec2 size = def.Size;
            for (int z = 0; z < size.z; z++)
            {
                for (int x = 0; x < size.x; x++)
                {
                    if (def.PartAt(x, z) == kind) yield return CellAt(x, z);
                }
            }
        }

        /// <summary>Whether <paramref name="cell"/> lies inside the walls: on the footprint and not a wall or door
        /// cell or open ground the plan keeps clear.</summary>
        public bool InteriorContains(IntVec3 cell)
        {
            if (!footprint.Contains(cell)) return false;
            IntVec2 size = def.Size;
            for (int z = 0; z < size.z; z++)
            {
                for (int x = 0; x < size.x; x++)
                {
                    if (CellAt(x, z) != cell) continue;
                    PlanPartKind k = def.PartAt(x, z);
                    return k != PlanPartKind.Wall && k != PlanPartKind.Door && k != PlanPartKind.Outside;
                }
            }
            return false;
        }

        /// <summary>Whether every wall and door stands built.</summary>
        public bool ShellStands(Map.Map map)
        {
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 _) in Shell)
            {
                DwellingPartKind asHouse = kind == PlanPartKind.Door ? DwellingPartKind.Door : DwellingPartKind.Wall;
                if (!Dwelling.IsBuilt(map, asHouse, cell)) return false;
            }
            return true;
        }

        /// <summary>A door lies North in a wall running across the plan, East in one running front to back; turned a
        /// quarter, the two swap.</summary>
        private Rot4 DoorRotation(int x, int z)
        {
            bool across = IsSolid(def.PartAt(x - 1, z)) && IsSolid(def.PartAt(x + 1, z));
            bool turned = rot == Rot4.East || rot == Rot4.West;
            return across != turned ? Rot4.North : Rot4.East;
        }

        private static bool IsSolid(PlanPartKind k) => k == PlanPartKind.Wall || k == PlanPartKind.Door;

        public void ExposeData()
        {
            BuildingPlanDef? d = def;
            Scribe_Defs.Look(ref d, "def");
            def = d!;
            Scribe_Values.Look(ref footprint.minX, "minX");
            Scribe_Values.Look(ref footprint.minZ, "minZ");
            Scribe_Values.Look(ref footprint.width, "width");
            Scribe_Values.Look(ref footprint.height, "height");
            int r = rot.AsInt;
            Scribe_Values.Look(ref r, "rot");
            rot = new Rot4(r);
            Scribe_Values.Look(ref id, "id", 0);
            Scribe_Values.Look(ref completedTick, "completedTick", Building.UnknownBuiltTick);
            Scribe_Values.Look(ref replacedById, "replacedById", 0);
            Scribe_Values.Look(ref replacesId, "replacesId", 0);
            Scribe_Values.Look(ref beingDemolished, "beingDemolished", false);
            Scribe_Values.Look(ref isHeritage, "isHeritage", false);
            var xs = new List<int>();
            var zs = new List<int>();
            for (int i = 0; i < adoptedSpots.Count; i++)
            {
                xs.Add(adoptedSpots[i].x);
                zs.Add(adoptedSpots[i].z);
            }
            List<int>? sx = xs, sz = zs;
            Scribe_Collections.Look(ref sx, "adoptedX", LookMode.Value);
            Scribe_Collections.Look(ref sz, "adoptedZ", LookMode.Value);
            adoptedSpots = new List<IntVec3>();
            if (sx != null && sz != null)
            {
                for (int i = 0; i < sx.Count && i < sz.Count; i++) adoptedSpots.Add(new IntVec3(sx[i], 0, sz[i]));
            }
        }
    }
}
