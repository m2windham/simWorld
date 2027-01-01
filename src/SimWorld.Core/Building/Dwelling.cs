using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>The buildings the shelter lane adds, bound in their own <c>[DefOf]</c> class (CLAUDE.md: a new
    /// binding goes in its own class).</summary>
    [DefOf]
    public static class ShelterThingDefOf
    {
        /// <summary>RimWorld 1.0's passive cooler (<c>Buildings_Temperature.xml</c>).</summary>
        public static ThingDef PassiveCooler = null!;

        /// <summary>RimWorld 1.0's campfire, as a hearth (<c>Buildings_Shelter.xml</c>).</summary>
        public static ThingDef Campfire = null!;

        /// <summary>A pit house's dug bank (<see cref="ThingDef.earthBanked"/>).</summary>
        public static ThingDef WallEarth = null!;
    }

    [DefOf]
    public static class ShelterRoofDefOf
    {
        public static RoofDef RoofEarth = null!;
    }

    /// <summary>Tuning for dwellings. RimWorld has no house to port, so this is the port's own figure, and
    /// <c>ShelterRoomTests</c> pins the behaviour it produces rather than the literal.</summary>
    public static class DwellingTuning
    {
        /// <summary>How many dwellings a settlement has under way at once. A house is a few dozen walls; planning
        /// one per household in a single pass would spread the band's first timber over a dozen half-raised rings
        /// and close none of them.</summary>
        public const int MaxUnderway = 2;

        /// <summary>Beds a house is built with beyond one per member of its household, and kept as it grows
        /// (<see cref="Dwelling.bedsRequired"/>): room for the next child. Not sourced; RimWorld has no households.
        /// With none, every birth or newcomer slept a few days in the dormitory until a bed was raised for them, and
        /// renewal stalled meanwhile on "not everyone has a bed" (600-day runs, seeds 101 and 102: up to six of 37
        /// out of their house at a sample). One is the smallest slack that took that away.</summary>
        public const int SpareBeds = 1;
    }

    /// <summary>
    /// A household's home: a <see cref="DwellingDef"/> plan laid on one of the village's plots, and the household
    /// that lives in it (shelter lane; translation: citizen-initiated construction). The house itself is the walls,
    /// door and beds standing on the map, raised from blueprints like anything else the settlement builds; this
    /// record is only where the plan lies, which way it faces and whose it is. A household is housed once every
    /// wall, door and bed of the plan stands (<see cref="IsComplete"/>), and its members sleep in the beds inside
    /// it. Anything of it that is lost, to fire or a raid or a quake, is planned again on the next pass
    /// (<see cref="DwellingPlanner"/>).
    /// </summary>
    public sealed class Dwelling : IExposable
    {
        public DwellingDef def = null!;

        /// <summary>The plan's footprint on the map.</summary>
        public CellRect footprint;

        /// <summary>North: the plan is laid as drawn, its front on the south edge. South: turned half round, its
        /// front on the north edge. Either way the front faces the street.</summary>
        public Rot4 rot = Rot4.North;

        /// <summary>The <see cref="Family"/> that lives here, or <see cref="Pawn_RelationsTracker.None"/>. Set by
        /// <see cref="DwellingUtility.AssignHomes"/>, and by <see cref="DwellingPlanner.RenewInPlace"/>, which moves a
        /// household's claim from its old house to the one that will rise on the same plot.</summary>
        public int householdId = Pawn_RelationsTracker.None;

        /// <summary>This house's handle, unique on its map and never reused (<see cref="SettlementCompound.EnsureDwellingIds"/>).
        /// 0 until it is given one.</summary>
        public int id;

        /// <summary>The tick every part of the plan first stood (<see cref="IsComplete"/>), or
        /// <see cref="Building.UnknownBuiltTick"/> while it is still going up. Renewal reads its age from this.</summary>
        public int completedTick = Building.UnknownBuiltTick;

        /// <summary>Renewal (<c>docs/design/era-progression.md</c> §7): the house being built to replace this one,
        /// by <see cref="id"/>, or 0. Set by <see cref="DwellingPlanner.Renew"/>.</summary>
        public int replacedById;

        /// <summary>The house this one is being built to replace, by <see cref="id"/>, or 0. Cleared once the old
        /// house is gone.</summary>
        public int replacesId;

        /// <summary>Its household has moved into the house that replaces it, and it is coming down. Nothing of it
        /// is repaired, nobody is given it, and once nothing of it stands it is struck off.</summary>
        public bool beingDemolished;

        /// <summary>Kept on purpose (§7.6): never renewed, and repaired in its own wall and stuff
        /// (<see cref="heritageWall"/>), not the era's.</summary>
        public bool isHeritage;

        /// <summary>The sleeping-memory stage its bedroom gave the last night it stood whole
        /// (<see cref="AI.BedThoughtUtility"/>), or -1 before anybody slept in it whole. A house in disrepair sleeps
        /// one stage below this, not below what its broken room reads as now: a room open to the sky has no
        /// impressiveness and reads as mediocre, so an awful hovel would otherwise sleep better with a wall down.</summary>
        public int wholeBedroomStage = -1;

        /// <summary>What a heritage house's walls are built of, taken from a standing wall when it was marked, so a
        /// lost wall goes back as it was. Null: the plan's own choice, as for any house.</summary>
        public ThingDef? heritageWall;

        public ThingDef? heritageWallStuff;

        /// <summary><see cref="bedsRequired"/>'s value for a house built with every bed its plan has room for: every
        /// house before beds were sized to the household, and one planned with no household in view.</summary>
        public const int AllBeds = -1;

        /// <summary>
        /// How many of the plan's bed spots the house is built with, in the plan's order, or <see cref="AllBeds"/>.
        /// Set when it is planned, to the size of the household it is for and <see cref="DwellingTuning.SpareBeds"/>
        /// more (<see cref="DwellingPlanner"/>), and fixed
        /// from then on: these beds, with the walls and the door, are what <see cref="IsComplete"/> asks for. A
        /// household that grows into them gets another bed on a spare spot (<see cref="DwellingPlanner.Repair"/>),
        /// as a family adds a bed for a new child; that bed is furniture, not part of the house, so a house
        /// waiting for one is still whole.
        /// <para/>
        /// Translated: RimWorld's player puts as many beds in a room as they choose. Here the plan used to build every
        /// spot it drew, so a couple's Medieval house stood with five beds and a 44-person town slept in 98 (backlog
        /// item 49). A house was built for the household that would live in it, and grew with it.
        /// </summary>
        public int bedsRequired = AllBeds;

        /// <summary>The block this house is one household's share of (a terrace row, a tenement), named by the
        /// <see cref="id"/> of its first unit, or 0 for a house standing on its own. Houses of one block share their
        /// side walls, so a wall of one may be a wall of its neighbour too (<see cref="DenseHomes"/>).</summary>
        public int blockId;

        [Unsaved] private HashSet<IntVec3>? interior;

        /// <summary>For Scribe.</summary>
        public Dwelling()
        {
        }

        public Dwelling(DwellingDef def, CellRect footprint, Rot4 rot)
        {
            this.def = def;
            this.footprint = footprint;
            this.rot = rot;
        }

        /// <summary>The map cell of the plan's (<paramref name="x"/>, <paramref name="z"/>), z = 0 the front row.</summary>
        public IntVec3 CellAt(int x, int z) => rot == Rot4.South
            ? new IntVec3(footprint.maxX - x, 0, footprint.maxZ - z)
            : new IntVec3(footprint.minX + x, 0, footprint.minZ + z);

        /// <summary>The floor inside the walls: every cell reachable from a bed without crossing a wall, a door or
        /// open ground. This is the household's room (or rooms joined by an inner door are not; only the
        /// bedroom's).</summary>
        public HashSet<IntVec3> Interior => interior ??= FloodInterior();

        public bool InteriorContains(IntVec3 c) => Interior.Contains(c);

        /// <summary>Everything the plan has builders raise, each with what it is, where it goes and which way it
        /// faces. The material is the caller's to choose (<see cref="DwellingPlanner"/>), so a part lost and planned
        /// again is planned in whatever the settlement has by then.</summary>
        public IEnumerable<(DwellingPartKind Kind, IntVec3 Cell, Rot4 Rot)> Parts
        {
            get
            {
                int bedsLeft = RequiredBeds;
                IntVec2 size = def.Size;
                for (int z = 0; z < size.z; z++)
                {
                    for (int x = 0; x < size.x; x++)
                    {
                        DwellingPartKind kind = def.PartAt(x, z);
                        switch (kind)
                        {
                            case DwellingPartKind.Wall:
                                yield return (kind, CellAt(x, z), Rot4.North);
                                break;
                            case DwellingPartKind.Door:
                                yield return (kind, CellAt(x, z), DoorRotation(x, z));
                                break;
                            case DwellingPartKind.Bed:
                                if (bedsLeft-- <= 0) break;
                                yield return (kind, CellAt(x, z), BedRotation);
                                break;
                        }
                    }
                }
            }
        }

        /// <summary>The beds the house is built with: <see cref="bedsRequired"/>, at most the plan's bed spots and at
        /// least one.</summary>
        public int RequiredBeds => bedsRequired == AllBeds ? def.BedCount : Math.Max(1, Math.Min(bedsRequired, def.BedCount));

        private Rot4 BedRotation => rot == Rot4.South ? Rot4.South : Rot4.North;

        /// <summary>Every bed spot of the plan, in its order, with the way a bed there faces: the ones the house is
        /// built with (<see cref="RequiredBeds"/>) first, then the spare ones a growing household can fill.</summary>
        public IEnumerable<(IntVec3 Cell, Rot4 Rot)> BedSpots
        {
            get
            {
                IntVec2 size = def.Size;
                for (int z = 0; z < size.z; z++)
                {
                    for (int x = 0; x < size.x; x++)
                    {
                        if (def.PartAt(x, z) == DwellingPartKind.Bed) yield return (CellAt(x, z), BedRotation);
                    }
                }
            }
        }

        /// <summary>The cells kept for a device of <paramref name="kind"/> (<see cref="DwellingPartKind.HearthSpot"/>
        /// or <see cref="DwellingPartKind.CoolerSpot"/>).</summary>
        public IEnumerable<IntVec3> Spots(DwellingPartKind kind)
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

        /// <summary>Whether <paramref name="kind"/>'s part stands built at <paramref name="cell"/>: a finished wall
        /// of any material, a finished door, or a bed placed there. A blueprint or frame is not built.</summary>
        public static bool IsBuilt(Map.Map map, DwellingPartKind kind, IntVec3 cell)
        {
            if (!GenGrid.InBounds(cell, map)) return false;
            switch (kind)
            {
                case DwellingPartKind.Wall:
                {
                    Thing? edifice = map.edificeGrid[cell];
                    return edifice != null && edifice.def.category == ThingCategory.Building
                        && edifice.def.Fillage == FillCategory.Full && !(edifice is Door);
                }
                case DwellingPartKind.Door:
                    return map.edificeGrid[cell] is Door;
                case DwellingPartKind.Bed:
                    return BedAt(map, cell) != null;
                default:
                    return true;
            }
        }

        /// <summary>The bed placed on <paramref name="cell"/>, if any.</summary>
        public static Thing? BedAt(Map.Map map, IntVec3 cell)
        {
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < here.Count; i++)
            {
                if (ReferenceEquals(here[i].def, ConstructionThingDefOf.Bed) && here[i].Position == cell) return here[i];
            }
            return null;
        }

        /// <summary>Whether every wall, door and bed of the plan stands: the household can move in.</summary>
        public bool IsComplete(Map.Map map)
        {
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 _) in Parts)
            {
                if (!IsBuilt(map, kind, cell)) return false;
            }
            return true;
        }

        /// <summary>The share of a finished house's walls that must still stand for it to be a house in disrepair
        /// (<see cref="IsInDisrepair"/>) rather than a ruin. Not sourced: RimWorld has no houses, only rooms, and a
        /// room with a hole in it is simply outdoors. Half is the line where a household can still sleep in what is
        /// left; the tests pin a house that lost one wall as lived in and one that lost most of them as not.</summary>
        public const float DisrepairWallShareStanding = 0.5f;

        /// <summary>
        /// Whether this house once stood whole and has since lost part of itself (a quake, a raid, a fire) but is
        /// still a home: at least <see cref="DisrepairWallShareStanding"/> of its walls and one of its beds stand.
        /// Its household still lives there and counts as housed (<see cref="DwellingUtility.HousedCitizens"/>), but
        /// a house that needs repair is a poorer night than a whole one (<see cref="AI.BedThoughtUtility"/>), is
        /// not furnished or given a heater until it is put right, and its builders repair it before anything new
        /// (<see cref="DwellingPlanner.Repair"/>).
        /// <para/>
        /// Translated: before this a house with one wall down was nobody's home, so every household of a town a
        /// quake had shaken was homeless at once and the era's "under their own roof" gate fell with it, though
        /// everybody still slept in the same beds behind the same three walls (repair lane).
        /// </summary>
        public bool IsInDisrepair(Map.Map map)
        {
            if (completedTick == Building.UnknownBuiltTick || beingDemolished) return false;
            int walls = 0, wallsStanding = 0;
            bool broken = false, bedStanding = false;
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 _) in Parts)
            {
                bool built = IsBuilt(map, kind, cell);
                if (!built) broken = true;
                if (kind == DwellingPartKind.Wall)
                {
                    walls++;
                    if (built) wallsStanding++;
                }
                else if (kind == DwellingPartKind.Bed && built)
                {
                    bedStanding = true;
                }
            }
            return broken && bedStanding && wallsStanding >= walls * DisrepairWallShareStanding;
        }

        /// <summary>Whether a household can live here: the house is whole, or in disrepair
        /// (<see cref="IsInDisrepair"/>).</summary>
        public bool IsHabitable(Map.Map map) => IsComplete(map) || IsInDisrepair(map);

        /// <summary>The beds standing in this house, in the plan's order, a spare spot's included.</summary>
        public List<Thing> Beds(Map.Map map)
        {
            var beds = new List<Thing>();
            foreach ((IntVec3 cell, Rot4 _) in BedSpots)
            {
                Thing? bed = BedAt(map, cell);
                if (bed != null) beds.Add(bed);
            }
            return beds;
        }

        /// <summary>RimWorld turns a door to lie in its wall: North in a wall running across the plan, East in one
        /// running front to back (see <see cref="SettlementCompound.RotationAt"/>). Read off the plan, not the map,
        /// so a door planned before its walls stand is turned the same.</summary>
        private Rot4 DoorRotation(int x, int z)
        {
            bool across = IsSolid(def.PartAt(x - 1, z)) && IsSolid(def.PartAt(x + 1, z));
            return across ? Rot4.North : Rot4.East;
        }

        private static bool IsSolid(DwellingPartKind k) => k == DwellingPartKind.Wall || k == DwellingPartKind.Door;

        private HashSet<IntVec3> FloodInterior()
        {
            var cells = new HashSet<IntVec3>();
            IntVec2 size = def.Size;
            var seen = new bool[size.x, size.z];
            var queue = new Queue<(int, int)>();
            for (int x = 0; x < size.x; x++)
            {
                for (int z = 0; z < size.z; z++)
                {
                    if (def.PartAt(x, z) != DwellingPartKind.Bed) continue;
                    seen[x, z] = true;
                    queue.Enqueue((x, z));
                }
            }
            while (queue.Count > 0)
            {
                (int x, int z) = queue.Dequeue();
                cells.Add(CellAt(x, z));
                foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = x + dx, nz = z + dz;
                    if (nx < 0 || nz < 0 || nx >= size.x || nz >= size.z || seen[nx, nz]) continue;
                    DwellingPartKind k = def.PartAt(nx, nz);
                    if (IsSolid(k) || k == DwellingPartKind.Outside) continue;
                    seen[nx, nz] = true;
                    queue.Enqueue((nx, nz));
                }
            }
            return cells;
        }

        public void ExposeData()
        {
            DwellingDef? d = def;
            Scribe_Defs.Look(ref d, "def");
            def = d!;
            Scribe_Values.Look(ref footprint.minX, "minX");
            Scribe_Values.Look(ref footprint.minZ, "minZ");
            Scribe_Values.Look(ref footprint.width, "width");
            Scribe_Values.Look(ref footprint.height, "height");
            int r = rot.AsInt;
            Scribe_Values.Look(ref r, "rot");
            rot = new Rot4(r);
            Scribe_Values.Look(ref householdId, "householdId", Pawn_RelationsTracker.None);
            Scribe_Values.Look(ref id, "id", 0);
            Scribe_Values.Look(ref completedTick, "completedTick", Building.UnknownBuiltTick);
            Scribe_Values.Look(ref replacedById, "replacedById", 0);
            Scribe_Values.Look(ref replacesId, "replacesId", 0);
            Scribe_Values.Look(ref beingDemolished, "beingDemolished", false);
            Scribe_Values.Look(ref isHeritage, "isHeritage", false);
            Scribe_Values.Look(ref wholeBedroomStage, "wholeBedroomStage", -1);
            Scribe_Defs.Look(ref heritageWall, "heritageWall");
            Scribe_Defs.Look(ref heritageWallStuff, "heritageWallStuff");
            Scribe_Values.Look(ref bedsRequired, "bedsRequired", AllBeds);
            Scribe_Values.Look(ref blockId, "blockId", 0);
            interior = null;
        }
    }

    /// <summary>
    /// Who lives where, how many homes a settlement still wants, and which bed a resident sleeps in. Everything
    /// here is a read of the map and the settlement except <see cref="AssignHomes"/>, the one writer of
    /// <see cref="Dwelling.householdId"/>, and nothing draws from <see cref="Rand"/>: households are taken in
    /// <see cref="Family.id"/> order and dwellings in the order they were planned.
    /// </summary>
    public static class DwellingUtility
    {
        private static List<DwellingDef>? ladder;

        /// <summary>How many dwelling defs the cached <see cref="Ladder"/> was read from.</summary>
        private static int ladderSource = -1;

        /// <summary>The ladder, lowest rung first.</summary>
        public static IReadOnlyList<DwellingDef> Ladder
        {
            get
            {
                if (ladder == null || ladderSource != DefDatabase<DwellingDef>.DefCount)
                {
                    ladder = new List<DwellingDef>();
                    IReadOnlyList<DwellingDef> all = DefDatabase<DwellingDef>.AllDefsListForReading;
                    // A block's share (a flat, a house in a row) is no rung: its block is (DenseHomes).
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (!all[i].blockUnit) ladder.Add(all[i]);
                    }
                    ladderSource = all.Count;
                    ladder.Sort((a, b) => a.rung != b.rung ? a.rung.CompareTo(b.rung) : string.CompareOrdinal(a.defName, b.defName));
                }
                return ladder;
            }
        }

        /// <summary>The newest rung the civilization knows how to build, or null before it knows any: a founding
        /// band sleeps in its dormitory until it has learned to raise a windbreak.</summary>
        public static DwellingDef? PreferredDwellingDef()
        {
            IReadOnlyList<DwellingDef> rungs = Ladder;
            for (int i = rungs.Count - 1; i >= 0; i--)
            {
                if (rungs[i].IsResearchFinished) return rungs[i];
            }
            return null;
        }

        /// <summary>The size of the village's plots: wide and deep enough for every rung, so a plot laid out in
        /// the first age still takes a house of the last.</summary>
        public static IntVec2 PlotSize
        {
            get
            {
                int x = 1, z = 1;
                IReadOnlyList<DwellingDef> rungs = Ladder;
                for (int i = 0; i < rungs.Count; i++)
                {
                    x = Math.Max(x, rungs[i].Size.x);
                    z = Math.Max(z, rungs[i].Size.z);
                }
                return new IntVec2(x, z);
            }
        }

        /// <summary>Every dwelling planned on <paramref name="map"/>, in the order planned. None without a
        /// compound: the village's plots are laid along its street.</summary>
        public static IReadOnlyList<Dwelling> DwellingsOn(Map.Map map) =>
            (IReadOnlyList<Dwelling>?)map.settlementCompound?.dwellings ?? Array.Empty<Dwelling>();

        /// <summary>The dwelling whose footprint holds <paramref name="cell"/>, if any.</summary>
        public static Dwelling? DwellingAt(Map.Map map, IntVec3 cell)
        {
            IReadOnlyList<Dwelling> all = DwellingsOn(map);
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].footprint.Contains(cell)) return all[i];
            }
            return null;
        }

        /// <summary>The roof builders lay on <paramref name="cell"/>: the dwelling's own when one stands there and
        /// names one, otherwise RimWorld's constructed roof.</summary>
        public static RoofDef RoofFor(Map.Map map, IntVec3 cell) => DwellingAt(map, cell)?.def.roofDef ?? RoofDefOf.RoofConstructed;

        /// <summary>The households of <paramref name="settlement"/>'s living citizens, by id, with their member
        /// counts. A citizen with no household is not one.</summary>
        public static SortedDictionary<int, int> Households(Settlement settlement)
        {
            var members = new SortedDictionary<int, int>();
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (p.Dead) continue;
                int family = p.relations.familyId;
                if (family == Pawn_RelationsTracker.None) continue;
                members[family] = members.TryGetValue(family, out int n) ? n + 1 : 1;
            }
            return members;
        }

        /// <summary>
        /// Moves households in and out. A dwelling whose household has no living citizen left is vacated; then
        /// every finished, vacant dwelling, oldest first, goes to the lowest-id household that has none. A house
        /// still going up has nobody in it yet; one that has lost a wall since keeps its household while it is
        /// put right.
        /// </summary>
        public static void AssignHomes(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));

            map.settlementCompound?.EnsureDwellingIds();
            SortedDictionary<int, int> households = Households(settlement);
            IReadOnlyList<Dwelling> dwellings = DwellingsOn(map);
            var housed = new HashSet<int>();
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (d.householdId == Pawn_RelationsTracker.None) continue;
                if (!households.ContainsKey(d.householdId) || !housed.Add(d.householdId)) d.householdId = Pawn_RelationsTracker.None;
            }

            MoveIntoReplacements(map);

            var waiting = new List<int>();
            foreach (int household in households.Keys)
            {
                if (!housed.Contains(household)) waiting.Add(household);
            }

            int next = 0;
            for (int i = 0; i < dwellings.Count && next < waiting.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (d.householdId == Pawn_RelationsTracker.None && d.IsComplete(map) && !IsSpokenFor(map, d)) d.householdId = waiting[next++];
            }
        }

        /// <summary>
        /// Renewal's move (<c>docs/design/era-progression.md</c> §7.4): a household whose new house is finished moves
        /// into it in one step, and only then is the old one marked to come down. So it is never without a house:
        /// until the move it keeps the old one, repaired as any other, and after it has the new one.
        /// </summary>
        private static void MoveIntoReplacements(Map.Map map)
        {
            IReadOnlyList<Dwelling> dwellings = DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling old = dwellings[i];
                if (old.replacedById == 0 || old.beingDemolished) continue;
                Dwelling? replacement = map.settlementCompound!.DwellingById(old.replacedById);
                if (replacement == null)
                {
                    old.replacedById = 0;
                    continue;
                }
                if (!replacement.IsComplete(map)) continue;
                if (replacement.householdId == Pawn_RelationsTracker.None) replacement.householdId = old.householdId;
                old.householdId = Pawn_RelationsTracker.None;
                old.beingDemolished = true;
            }
        }

        /// <summary>Whether <paramref name="d"/> is not free for a household waiting for a house: an old house
        /// being replaced or pulled down, or a new one built for a household that has not moved in yet.</summary>
        internal static bool IsSpokenFor(Map.Map map, Dwelling d)
        {
            if (d.replacedById != 0 || d.beingDemolished) return true;
            if (d.replacesId == 0) return false;
            Dwelling? old = map.settlementCompound?.DwellingById(d.replacesId);
            return old != null && !old.beingDemolished;
        }

        /// <summary>How many of <paramref name="settlement"/>'s citizens have a bed in their own household's
        /// finished house, whole or in disrepair (<see cref="Dwelling.IsHabitable"/>): per household that has one,
        /// its members up to the beds standing in it. The rest sleep in the dormitory, and the dormitory's bed need
        /// counts only them.</summary>
        public static int HousedCitizens(Settlement settlement, Map.Map map)
        {
            SortedDictionary<int, int> households = Households(settlement);
            int housed = 0;
            IReadOnlyList<Dwelling> dwellings = DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (!households.TryGetValue(d.householdId, out int members) || !d.IsHabitable(map)) continue;
                housed += Math.Min(members, d.Beds(map).Count);
            }
            return housed;
        }

        /// <summary>Dwellings planned, finished or not: a household with a house going up does not want another.</summary>
        public static int CountBuiltOrPlanned(Map.Map map)
        {
            // A household's old house and the one replacing it are one home between them, and a house coming down
            // is nobody's (renewal).
            int n = 0;
            IReadOnlyList<Dwelling> dwellings = DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                if (dwellings[i].replacedById == 0 && !dwellings[i].beingDemolished) n++;
            }
            return n;
        }

        /// <summary>Dwellings going up: never yet finished. A house coming down is not one going up: counted, the old
        /// houses renewal was demolishing held <see cref="DwellingTuning.MaxUnderway"/> and stopped every new house
        /// and every renewal behind them until the last wall was gone (renewal lane 2). Nor is a finished house being
        /// repaired: counted, two houses shaken down by a quake whose stone walls stalled held the cap for hundreds of
        /// days, and the town built no house and renewed none while its households moved into the dormitory
        /// (integ-r11, seeds 20:99 and 20:101). Repair has no cap of its own (<see cref="DwellingPlanner.Repair"/>).</summary>
        public static int CountUnderway(Map.Map map)
        {
            int n = 0;
            IReadOnlyList<Dwelling> dwellings = DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (!d.beingDemolished && d.completedTick == Building.UnknownBuiltTick && !d.IsComplete(map)) n++;
            }
            return n;
        }

        /// <summary>Whether <paramref name="bed"/> stands inside a house: a household's, not the dormitory's.</summary>
        public static bool IsDwellingBed(Thing bed) => bed.Map != null && DwellingOfBed(bed) != null;

        /// <summary>The house whose room <paramref name="bed"/> stands in, if any.</summary>
        public static Dwelling? DwellingOfBed(Thing bed)
        {
            Map.Map? map = bed.Map;
            if (map == null) return null;
            Dwelling? d = DwellingAt(map, bed.Position);
            return d != null && d.InteriorContains(bed.Position) ? d : null;
        }

        /// <summary>Whether <paramref name="bed"/> is in <paramref name="pawn"/>'s own household's house.</summary>
        public static bool IsOwnHomeBed(Pawn pawn, Thing bed)
        {
            int family = pawn.relations?.familyId ?? Pawn_RelationsTracker.None;
            if (family == Pawn_RelationsTracker.None) return false;
            Dwelling? d = DwellingOfBed(bed);
            return d != null && d.householdId == family;
        }

        /// <summary>
        /// A bed in <paramref name="pawn"/>'s own household's house that they can reserve and walk to, or null, and
        /// the pawn looks for a dormitory bed as before (<see cref="RestUtility.FindBedFor"/>). RimWorld's
        /// <c>RestUtility.FindBedFor</c> tries the pawn's owned bed first in the same way; the household owns the
        /// beds here, not the pawn, so any free one of them will do.
        /// </summary>
        public static Thing? FindDwellingBedFor(Pawn pawn) => FindDwellingBedFor(pawn, pawn);

        /// <summary>A bed in <paramref name="sleeper"/>'s own household's house that <paramref name="traveler"/>
        /// can reserve and reach, with nobody else lying in it, or null (RimWorld: <c>RestUtility.FindBedFor</c>'s
        /// owned-bed check, asked for the sleeper and walked by the traveler, as a rescuer carries a patient to the
        /// patient's own bed).</summary>
        public static Thing? FindDwellingBedFor(Pawn sleeper, Pawn traveler)
        {
            Map.Map? map = sleeper.Map;
            int family = sleeper.relations.familyId;
            if (map == null || traveler.Map != map || family == Pawn_RelationsTracker.None) return null;

            IReadOnlyList<Dwelling> dwellings = DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (d.householdId != family) continue;
                List<Thing> beds = d.Beds(map);
                for (int b = 0; b < beds.Count; b++)
                {
                    Thing bed = beds[b];
                    if (!map.reservationManager.CanReserve(traveler, bed)) continue;
                    if (RestUtility.OccupiedByAnother(bed, sleeper)) continue;
                    if (!Reachability.CanReach(traveler, new LocalTargetInfo(bed.Position), PathEndMode.OnCell)) continue;
                    return bed;
                }
            }
            return null;
        }

        /// <summary>The material a part of <paramref name="dwelling"/> is planned in on <paramref name="map"/> now:
        /// its wall (the rung's own, or the era's), and for anything made from stuff, the stuff.</summary>
        public static (ThingDef Def, ThingDef? Stuff) PartDef(Map.Map map, Dwelling dwelling, DwellingPartKind kind)
        {
            switch (kind)
            {
                case DwellingPartKind.Wall:
                {
                    // A heritage house is put back as it was built (§7.6), while the stuff can be had. Wood always
                    // can: a builder fells a tree for a blueprint that wants logs, so it is not held in stock first.
                    if (dwelling.isHeritage && dwelling.heritageWall != null)
                    {
                        if (!dwelling.heritageWall.MadeFromStuff) return (dwelling.heritageWall, null);
                        return (dwelling.heritageWall, ReferenceEquals(dwelling.heritageWallStuff, StuffDefOf.WoodLog)
                            ? StuffDefOf.WoodLog
                            : GenStuff.AffordableStuffFor(map, dwelling.heritageWall, dwelling.heritageWallStuff));
                    }
                    ThingDef wall = dwelling.def.wallDef ?? StoneWallMaterials.PreferredWallDef(map);
                    ThingDef? stuff = null;
                    // Only the rung's own stuff, and only when it is on hand: a plain wall otherwise stays wood, so
                    // stone never goes up round Masonry's gate (StoneWallMaterials decides stone walls).
                    if (wall.MadeFromStuff && dwelling.def.wallStuff != null
                        && ReferenceEquals(GenStuff.AffordableStuffFor(map, wall, dwelling.def.wallStuff), dwelling.def.wallStuff))
                    {
                        stuff = dwelling.def.wallStuff;
                    }
                    return (wall, stuff);
                }
                case DwellingPartKind.Door:
                    return (CompoundThingDefOf.Door, GenStuff.AffordableStuffFor(map, CompoundThingDefOf.Door));
                case DwellingPartKind.Bed:
                    return (ConstructionThingDefOf.Bed, HideBedding.BedStuffFor(map, dwelling));
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, "only walls, doors and beds are built from the plan");
            }
        }
    }
}
