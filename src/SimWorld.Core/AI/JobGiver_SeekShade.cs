using System.Collections.Generic;
using SimWorld.Building;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI
{
    /// <summary>
    /// In heat that would harm a working body, stop working and sit it out in the coolest shade within reach
    /// (backlog 107). RimWorld's only answer to heat is <see cref="JobGiver_SeekSafeTemperature"/>, which waits
    /// for the serious stage and then looks only for a room already comfortable; in a heat wave there is none,
    /// so it gives nothing and everybody works on in the sun until they drop. The Dec 11 militarist-99 run lost
    /// 32 people that way in one day.
    /// <para/>
    /// <b>The blueprint is real life.</b> Where the afternoons kill, people stop in them: the siesta, the
    /// midday rest of every hot country, and the public-health advice for any heat wave — stay out of the sun,
    /// rest, keep to the coolest room. So a pawn acts when the air it stands in, less the shade it already has
    /// (<see cref="HeatRelief.ShadeDegrees"/>), is past its safe maximum for a working body, or once heatstroke
    /// has reached <see cref="TemperatureInjuryStage.Minor"/>. It goes to the coolest roofed place it can
    /// reach — a closed room that has held the night's cool, a cellar under earth, or failing either the
    /// nearest roof — and waits there, which <see cref="HeatRelief"/> counts as rest. It sits below hunger and
    /// sleep in the tree, because people in a heat wave still eat and sleep, and above every edict and all
    /// routine work, because no order sends a sensible person to haul stone at noon in 50 °C.
    /// <para/>
    /// <b>Era.</b> Nothing here waits on research: shade under a roof and a closed room are there from the
    /// first hut. What the eras change is what the coolest room is — a pit house's earth-banked walls, a
    /// windcatcher's cooled room (<c>SettlementClimate</c>) — and this giver simply finds it.
    /// </summary>
    public sealed class JobGiver_SeekShade : ThinkNode_JobGiver
    {
        /// <summary>Cells searched for a roof when no closed room is cooler.</summary>
        public const float RoofSearchRadius = 30f;

        /// <summary>How much a walk costs, in degrees per cell: twenty cells is worth one degree cooler.</summary>
        public const float DegreesPerCell = 0.05f;

        /// <summary>A place must be at least this much better than here to be worth the walk.</summary>
        public const float WorthMovingDegrees = 1f;

        private const int CellTries = 20;

        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Downed || TemperatureDefOf.Heatstroke == null) return null;
            if (!TooHotToWork(pawn)) return null;
            return ShadeJob(pawn);
        }

        /// <summary>The walk to the coolest place within reach, or a wait where the pawn stands when nowhere is worth
        /// the walk. Also asked by <see cref="JobGiver_HeatBreak"/>, which breaks off outdoor work for it.</summary>
        public static Job ShadeJob(Pawn pawn)
        {
            Map.Map map = pawn.Map!;
            float here = Felt(map, pawn.Position, TemperatureInjuryUtility.AmbientTemperature(pawn));
            if (TryFindCoolerPlace(pawn, map, pawn.Position, here, out IntVec3 cell))
            {
                return new Job(SafeTemperatureJobDefOf.GotoSafeTemperature, cell);
            }
            return new Job(SafeTemperatureJobDefOf.Wait_SafeTemperature) { expiryInterval = JobGiver_SeekSafeTemperature.WaitTicks };
        }

        /// <summary>The heat here would build heatstroke in a working body, or heatstroke has already begun to
        /// tell.</summary>
        public static bool TooHotToWork(Pawn pawn)
        {
            Hediff? heatstroke = pawn.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke);
            if (heatstroke != null && heatstroke.CurStageIndex >= (int)TemperatureInjuryStage.Minor) return true;
            Map.Map map = pawn.Map!;
            float felt = Felt(map, pawn.Position, TemperatureInjuryUtility.AmbientTemperature(pawn));
            return felt > TemperatureInjuryUtility.SafeTemperatureRange(pawn).max;
        }

        /// <summary>The heat a working body would feel at <paramref name="cell"/>: the air less any shade.</summary>
        private static float Felt(Map.Map map, IntVec3 cell, float air) =>
            map.roofGrid.Roofed(cell) ? air - HeatRelief.ShadeDegrees : air;

        /// <summary>
        /// Where a pawn too hot to work should lie down instead of <paramref name="bed"/> (null: the ground where it
        /// stands): a cooler room or the nearest roof, on the floor, when the bed is in the heat. In a heat wave
        /// people sleep on the floor of the coolest room, in a cellar or under the eaves, not in a bed out in the sun;
        /// the Dec 12 militarist-99 run had its whole town asleep in the open at 51 degrees. False when the bed is
        /// not too hot for a working body and heatstroke has not begun, or nowhere is worth the walk.
        /// </summary>
        public static bool TryFindCoolerPlaceToSleep(Pawn pawn, Things.Thing? bed, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            if (!pawn.Spawned || pawn.Map == null || TemperatureDefOf.Heatstroke == null) return false;
            Map.Map map = pawn.Map;
            IntVec3 from = bed != null && bed.Spawned ? bed.Position : pawn.Position;
            float here = Felt(map, from, Things.RotUtility.AmbientTemperatureAt(map, from));
            Hediff? heatstroke = pawn.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke);
            bool struck = heatstroke != null && heatstroke.CurStageIndex >= (int)TemperatureInjuryStage.Minor;
            if (!struck && here <= TemperatureInjuryUtility.SafeTemperatureRange(pawn).max) return false;
            return TryFindCoolerPlace(pawn, map, from, here, out cell);
        }

        /// <summary>
        /// The coolest shade within reach of <paramref name="from"/> for someone lying there, that
        /// <paramref name="traveler"/> can walk to: a cooler closed room, else the nearest roof, as <see cref="ShadeJob"/>
        /// finds for itself. False when <paramref name="from"/> is already as cool as anywhere worth the walk. Asked by
        /// <see cref="JobDriver_CoolChild"/>, which carries a child out of the sun before it sits down with it.
        /// </summary>
        public static bool TryFindShadeFor(Pawn traveler, IntVec3 from, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            if (!traveler.Spawned || traveler.Map == null) return false;
            Map.Map map = traveler.Map;
            float here = Felt(map, from, Things.RotUtility.AmbientTemperatureAt(map, from));
            return TryFindCoolerPlace(traveler, map, from, here, out cell);
        }

        private static bool TryFindCoolerPlace(Pawn pawn, Map.Map map, IntVec3 from, float here, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            float bestScore = here - WorthMovingDegrees;
            Room? hereRoom = map.roomTracker.RoomAt(from);

            // Closed rooms hold their own air: a house that kept the night's cool, a cellar under earth.
            IReadOnlyList<Room> rooms = map.roomTracker.Rooms;
            Room? bestRoom = null;
            for (int i = 0; i < rooms.Count; i++)
            {
                Room room = rooms[i];
                if (room == hereRoom || room.Cells.Count == 0 || room.Group.UsesOutdoorTemperature) continue;
                float score = room.Temperature - HeatRelief.ShadeDegrees + NearestDist(room, from) * DegreesPerCell;
                if (score >= bestScore) continue;
                bestScore = score;
                bestRoom = room;
            }
            if (bestRoom != null && TryFindCellIn(pawn, map, bestRoom, out cell)) return true;

            // Otherwise the nearest roof over open air, if standing out in the sun.
            if (map.roofGrid.Roofed(from)) return false;
            float shade = map.outdoorTemperature - HeatRelief.ShadeDegrees;
            foreach (IntVec3 offset in GenRadial.RadialPatternInRadius(RoofSearchRadius))
            {
                IntVec3 c = from + offset;
                if (!GenGrid.InBounds(c, map) || !map.roofGrid.Roofed(c) || !GenGrid.Standable(c, map)) continue;
                float score = shade + offset.LengthHorizontal * DegreesPerCell;
                if (score >= here - WorthMovingDegrees) return false;
                if (!Reachability.CanReach(pawn, c, PathEndMode.OnCell)) continue;
                cell = c;
                return true;
            }
            return false;
        }

        private static float NearestDist(Room room, IntVec3 from)
        {
            int best = int.MaxValue;
            IReadOnlyList<IntVec3> cells = room.Cells;
            for (int i = 0; i < cells.Count; i++)
            {
                int dx = cells[i].x - from.x, dz = cells[i].z - from.z;
                int d = dx * dx + dz * dz;
                if (d < best) best = d;
            }
            return (float)System.Math.Sqrt(best);
        }

        private static bool TryFindCellIn(Pawn pawn, Map.Map map, Room room, out IntVec3 cell)
        {
            IReadOnlyList<IntVec3> cells = room.Cells;
            for (int i = 0; i < CellTries; i++)
            {
                IntVec3 c = cells[Rand.Range(0, cells.Count)];
                if (!GenGrid.Standable(c, map) || !Reachability.CanReach(pawn, c, PathEndMode.OnCell)) continue;
                cell = c;
                return true;
            }
            cell = IntVec3.Invalid;
            return false;
        }
    }
}
