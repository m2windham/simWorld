using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>The fold's fence (<c>Buildings_Fold.xml</c>), bound in its own <c>[DefOf]</c> class (CLAUDE.md).</summary>
    [DefOf]
    public static class FenceDefOf
    {
        public static ThingDef Fence = null!;
    }

    /// <summary>Tuning for <see cref="FoldWorks"/>: this port's own figures, argued at each and pinned by behaviour.</summary>
    public static class FoldTuning
    {
        /// <summary>How often the town looks at its folds: the construction initiative's rare tick.</summary>
        public const int IntervalTicks = ConstructionInitiativeTuning.IntervalTicks;

        /// <summary>
        /// Ground inside the fold for each unit of body size, in cells: three. A sheepfold gave a ewe a square metre
        /// or two and a cattle kraal a beast three to five; a body size of one is about a goat or a calf, so three cells
        /// is room to lie down and turn, not grazing.
        /// </summary>
        public const float CellsPerBodySize = 3f;

        /// <summary>The smallest fold the town builds, inside the fence: a side of this many cells.</summary>
        public const int MinInteriorSide = 3;

        /// <summary>A new fold is laid out for the herd and half again, so a growing herd does not need one every season.</summary>
        public const float RoomToGrow = 1.5f;
    }

    /// <summary>
    /// Translation: <b>the fold</b> (works lane). RimWorld 1.3 added pens and fences (recalled): its player fences a
    /// pen and its pen animals roam inside it. simWorld's town builds for itself, so the question is when a town
    /// fences its herd and why.
    /// <para/>
    /// <b>Real-world blueprint.</b> Herders from the first villages on drove their livestock in at night to a fold, a
    /// pen or a kraal beside the houses, behind hurdles, thorn, stakes or dry stone, against wolves and thieves; by day
    /// the herd went out to graze. The open fields of a farming village were mostly not fenced at all: the herd was
    /// watched, and fenced in, not the crops fenced off. So the fence's job here is the fold.
    /// <para/>
    /// <b>What it does.</b> Once Animal husbandry is known, a town that keeps tame animals lays out a fold sized for its
    /// herd (<see cref="FoldTuning.CellsPerBodySize"/>, with <see cref="FoldTuning.RoomToGrow"/>) on open ground at the
    /// edge of the village nearest its door (<see cref="TownSiting"/>): a ring of fence with a gap for the gate on the
    /// side facing the door. It lays out another when the herd outgrows the folds it has. The herd lies down inside its
    /// fold to rest (<see cref="JobGiver_RestInFold"/>), so at night it is beside the houses where the town's sleepers
    /// and watchers are, and a band come for the cattle (<c>AI.Group.LordJob_CattleRaid</c>) has to come in among the
    /// houses to get them, rather than find them grazing at the far edge of the map.
    /// <para/>
    /// <b>No state of its own.</b> A fold is read off the map: each connected run of fence that closes round ground
    /// (<see cref="Folds"/>). Fences are buildings and save with the map.
    /// </summary>
    public static class FoldWorks
    {
        /// <summary>Called on every tick by the game loop; does its work on the rare tick.</summary>
        public static void Tick()
        {
            if (Find.TickManager.TicksGame % FoldTuning.IntervalTicks != 0) return;
            SimWorld.World.World? world = Find.World;
            if (world == null) return;
            foreach (Settlement settlement in world.Settlements)
            {
                Map.Map? map = settlement.InteriorMap;
                if (map != null) Run(settlement, map);
            }
        }

        /// <summary>
        /// The folds on <paramref name="map"/>: the ground inside each connected run of finished fence (touching
        /// side by side or corner to corner) whose cells go most of the way round a rectangle, the gate's gap and one
        /// broken length allowed. A straight run of fence closes round nothing and is no fold.
        /// </summary>
        public static List<CellRect> Folds(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var folds = new List<CellRect>();
            IReadOnlyList<Thing> fences = map.listerThings.ThingsOfDef(FenceDefOf.Fence);
            if (fences.Count == 0) return folds;
            var cells = new HashSet<IntVec3>();
            var order = new List<IntVec3>();
            for (int i = 0; i < fences.Count; i++)
            {
                if (fences[i].Spawned && cells.Add(fences[i].Position)) order.Add(fences[i].Position);
            }
            order.Sort((a, b) => a.z != b.z ? a.z.CompareTo(b.z) : a.x.CompareTo(b.x));
            var seen = new HashSet<IntVec3>();
            foreach (IntVec3 start in order)
            {
                if (!seen.Add(start)) continue;
                int minX = start.x, maxX = start.x, minZ = start.z, maxZ = start.z, count = 0;
                var queue = new Queue<IntVec3>();
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    IntVec3 c = queue.Dequeue();
                    count++;
                    minX = Math.Min(minX, c.x);
                    maxX = Math.Max(maxX, c.x);
                    minZ = Math.Min(minZ, c.z);
                    maxZ = Math.Max(maxZ, c.z);
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            var n = new IntVec3(c.x + dx, 0, c.z + dz);
                            if (cells.Contains(n) && seen.Add(n)) queue.Enqueue(n);
                        }
                    }
                }
                var ring = CellRect.FromLimits(minX, minZ, maxX, maxZ);
                if (ring.width < 3 || ring.height < 3) continue;
                int perimeter = 2 * (ring.width + ring.height) - 4;
                if (count < perimeter - 2) continue;
                folds.Add(ring.ContractedBy(1));
            }
            return folds;
        }

        /// <summary>The town's tame animals on <paramref name="map"/>: every living animal of the settlement's faction
        /// (any faction's, without a settlement).</summary>
        public static List<Pawn> Herd(Settlement? settlement, Map.Map map)
        {
            var herd = new List<Pawn>();
            IReadOnlyList<Thing> pawns = map.listerThings.ThingsInGroup(ThingRequestGroup.Pawn);
            for (int i = 0; i < pawns.Count; i++)
            {
                if (!(pawns[i] is Pawn p) || !p.RaceProps.Animal || p.Dead || !p.Spawned) continue;
                if (p.Faction == null) continue;
                if (settlement?.faction != null && !ReferenceEquals(p.Faction, settlement.faction)) continue;
                herd.Add(p);
            }
            return herd;
        }

        /// <summary>Ground inside the fence the herd wants: <see cref="FoldTuning.CellsPerBodySize"/> for each unit
        /// of its body size.</summary>
        public static int CellsWanted(IReadOnlyList<Pawn> herd)
        {
            float size = 0f;
            for (int i = 0; i < herd.Count; i++) size += herd[i].BodySize;
            return (int)Math.Ceiling(size * FoldTuning.CellsPerBodySize);
        }

        private static bool FenceUnderway(Map.Map map)
        {
            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                if (blueprints[i] is Blueprint bp && ReferenceEquals(bp.EntityToBuild, FenceDefOf.Fence)) return true;
            }
            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] is Frame f && ReferenceEquals(f.EntityToBuild, FenceDefOf.Fence)) return true;
            }
            return false;
        }

        /// <summary>
        /// One pass: lays out a fold when the town keeps a herd that the folds it has do not hold. One fold at a time:
        /// none is laid out while any fence is still being put up. Returns the fence lengths it planned.
        /// </summary>
        public static int Run(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (settlement.faction != null && !settlement.faction.def.isPlayer) return 0;
            ThingDef fence = FenceDefOf.Fence;
            if (!fence.IsResearchFinished) return 0;
            List<Pawn> herd = Herd(settlement, map);
            if (herd.Count == 0 || FenceUnderway(map)) return 0;

            int wanted = CellsWanted(herd), held = 0;
            List<CellRect> folds = Folds(map);
            for (int i = 0; i < folds.Count; i++) held += folds[i].Area;
            if (held >= wanted) return 0;
            return LayOut(map, (int)Math.Ceiling((wanted - held) * FoldTuning.RoomToGrow));
        }

        /// <summary>The inside of a fold of at least <paramref name="cells"/>: as near square as it comes.</summary>
        public static IntVec2 InteriorFor(int cells)
        {
            int side = Math.Max(FoldTuning.MinInteriorSide, (int)Math.Ceiling(Math.Sqrt(Math.Max(1, cells))));
            int depth = Math.Max(FoldTuning.MinInteriorSide, (int)Math.Ceiling(Math.Max(1, cells) / (double)side));
            return new IntVec2(side, depth);
        }

        /// <summary>Lays out a fold of at least <paramref name="cells"/> inside, nearest the door; the fence lengths
        /// planned, 0 when the map has no ground for it.</summary>
        public static int LayOut(Map.Map map, int cells)
        {
            ThingDef fence = FenceDefOf.Fence;
            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(fence);
            if (blueprintDef == null) return 0;
            IntVec2 inside = InteriorFor(cells);
            var outer = new IntVec2(inside.x + 2, inside.z + 2);
            IntVec3 origin = TownSiting.Origin(map);
            bool CanFence(CellRect ring)
            {
                foreach (IntVec3 c in ring.EdgeCells)
                {
                    if (!GenConstruct.CanPlaceBlueprintAt(fence, c, map, out _)) return false;
                }
                return true;
            }
            if (!TownSiting.TryFindRect(map, outer, origin, TownSiting.Margin, null, CanFence, out TownSiting.Site site)) return 0;

            IntVec3 gate = GateCell(site.Rect, origin);
            ThingDef? stuff = Crafting.GenStuff.AffordableStuffFor(map, fence);
            TownSiting.ClaimHome(map, site.Rect);
            int placed = 0;
            foreach (IntVec3 c in site.Rect.EdgeCells)
            {
                if (c == gate) continue;
                var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
                blueprint.stuffToUse = stuff;
                GenSpawn.Spawn(blueprint, c, map);
                placed++;
            }
            return placed;
        }

        /// <summary>The gap left for the gate: the middle of the side of <paramref name="ring"/> facing
        /// <paramref name="origin"/>, never a corner.</summary>
        public static IntVec3 GateCell(CellRect ring, IntVec3 origin)
        {
            int midX = ring.minX + ring.width / 2, midZ = ring.minZ + ring.height / 2;
            int dx = origin.x < ring.minX ? ring.minX - origin.x : origin.x > ring.maxX ? origin.x - ring.maxX : 0;
            int dz = origin.z < ring.minZ ? ring.minZ - origin.z : origin.z > ring.maxZ ? origin.z - ring.maxZ : 0;
            if (dx > dz) return new IntVec3(origin.x < ring.minX ? ring.minX : ring.maxX, 0, midZ);
            return new IntVec3(midX, 0, origin.z < ring.minZ ? ring.minZ : ring.maxZ);
        }

        /// <summary>
        /// Where <paramref name="animal"/> lies down to rest in a fold, or null when it keeps none: its own cell when it
        /// is already inside one; otherwise a free, standable cell of the nearest fold it can walk to, spread through
        /// the fold by the animal's id so a herd does not pile onto one cell.
        /// </summary>
        public static IntVec3? RestCellFor(Pawn animal)
        {
            Map.Map? map = animal.Map;
            if (map == null || !animal.Spawned || !animal.RaceProps.Animal || animal.Faction == null) return null;
            List<CellRect> folds = Folds(map);
            if (folds.Count == 0) return null;
            for (int i = 0; i < folds.Count; i++)
            {
                if (folds[i].Contains(animal.Position)) return animal.Position;
            }
            folds.Sort((a, b) =>
            {
                int da = (Centre(a) - animal.Position).LengthHorizontalSquared, db = (Centre(b) - animal.Position).LengthHorizontalSquared;
                return da != db ? da.CompareTo(db) : a.minX != b.minX ? a.minX.CompareTo(b.minX) : a.minZ.CompareTo(b.minZ);
            });
            for (int f = 0; f < folds.Count; f++)
            {
                CellRect fold = folds[f];
                int n = fold.Area, first = Math.Abs(animal.thingIDNumber) % n;
                for (int k = 0; k < n; k++)
                {
                    int idx = (first + k) % n;
                    var c = new IntVec3(fold.minX + idx % fold.width, 0, fold.minZ + idx / fold.width);
                    if (!GenGrid.Standable(c, map) || Occupied(map, c, animal)) continue;
                    if (!map.reachability.CanReachCells(animal.Position, c)) break; // the whole fold is out of reach
                    return c;
                }
            }
            return null;
        }

        private static IntVec3 Centre(CellRect r) => new IntVec3(r.minX + r.width / 2, 0, r.minZ + r.height / 2);

        private static bool Occupied(Map.Map map, IntVec3 c, Pawn self)
        {
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(c);
            for (int i = 0; i < here.Count; i++)
            {
                if (here[i] is Pawn p && !ReferenceEquals(p, self)) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// A tame animal that needs rest lies down in its town's fold (<see cref="FoldWorks"/>), as a herd was driven in
    /// to the fold at night. Sits in the animal tree's tired branch ahead of <see cref="JobGiver_GetRest"/>, which takes
    /// over when there is no fold, or for a wild animal.
    /// </summary>
    public sealed class JobGiver_RestInFold : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (pawn.needs.rest == null) return null;
            IntVec3? cell = FoldWorks.RestCellFor(pawn);
            return cell.HasValue ? new Job(JobDefOf.LayDown, cell.Value) : null;
        }
    }
}
