using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// <b>Fewer children, and fewer strangers settling, in a town that has farmed all the land it has.</b> The second
    /// preventive check beside the stores (<see cref="PreventiveCheck"/>), read off the ground rather than the barns
    /// (simWorld's own; RimWorld has no births and no land limit worth the name).
    ///
    /// <para/><b>The problem it solves.</b> Hands-off seed 99's land holds a field for about thirty people. The town
    /// reached thirty with food in store and kept on breeding and taking in wanderers as though the next household
    /// could always clear another strip, then ate its stores down and lost the surplus to the field it could not grow.
    /// Births read only how fed the couples were and how full the barns were, and a wanderer read only the barns.
    ///
    /// <para/><b>Real-life analogue.</b> In the farming centuries a household needed land to set up on. Where it ran out,
    /// people married later and fewer married at all (Hajnal's north-west European pattern; the late marriage of
    /// Irish smallholders before and after the Famine; the Japanese villages of the Tokugawa period, whose numbers held
    /// level for a century and a half on a fixed area of paddy), and the young went where land was: to the frontier, to
    /// new villages, to the towns. Marital fertility itself hardly moved, so the check is mild, a few births in ten, and
    /// never a cap. New land made by draining or irrigating was settled at once, so ground being made counts as room.
    ///
    /// <para/><b>Which ages.</b> From the first fields (Agrarian) to the Medieval age. A foraging band has no fields to
    /// run out of, and from the Industrial age on a town fed itself off the market, the railway and the fertiliser
    /// works, and its people came for wages, not land: England's population doubled in the nineteenth century on a
    /// fixed acreage. Measured on the map, so a town nobody has opened reads as having room.
    ///
    /// <para/><b>The reading.</b> The ground the food field holds plus the free ground it could still take, against the
    /// field the town's people want (<see cref="FarmingInitiative.FieldCellsWantedFor"/>, which already carries the
    /// usual surplus). A town with room for <see cref="RoomForGrowth"/> times its field is untouched; one with none left
    /// over reads <see cref="NoRoomBirthFactor"/> and <see cref="NoRoomSettleFactor"/>, and between the two it moves in
    /// proportion. Read at most once a game day per map: the walk over the sowable ground is the cost.
    /// </summary>
    public static class LandRoom
    {
        /// <summary>The ground, as a multiple of the field the town wants now, at which it has room enough that the land
        /// weighs on nobody: a fifth more, room for the next households to set up. This port's own figure.</summary>
        public const float RoomForGrowth = 1.2f;

        /// <summary>The birth chance, against the full one, in a town with no free land at all. Mild by design (see the
        /// class doc): about the drop late marriage made in the English and Japanese registers. Not sourced as one
        /// figure; tests pin it between a half and certainty.</summary>
        public const float NoRoomBirthFactor = 0.7f;

        /// <summary>The share of wanderers who still settle in a town with no free land: a craftsman, a servant, a
        /// labourer for the harvest. Not sourced; tests pin it between a quarter and certainty.</summary>
        public const float NoRoomSettleFactor = 0.5f;

        /// <summary>The first and last era orders the land weighs on: Agrarian (1) to Medieval (4).</summary>
        public const int FirstEraOrder = 1;

        /// <inheritdoc cref="FirstEraOrder"/>
        public const int LastEraOrder = 4;

        /// <summary>
        /// The town's land against the field it wants: 1 is the field taking every cell it could have; above 1, room to
        /// spare. Positive infinity with nothing to measure (no map, no crop, nobody to feed) and while irrigation
        /// channels are being dug, which is new land on its way.
        /// </summary>
        public static float Room(Settlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            Map.Map? map = town.InteriorMap;
            if (map == null) return float.PositiveInfinity;
            int day = Find.TickManager.TicksGame / GenDate.TicksPerDay;
            Cached kept = cache.GetOrCreateValue(map);
            if (kept.day == day && kept.people == town.Citizens.Count) return kept.room;
            float room = Measure(town, map);
            kept.day = day;
            kept.people = town.Citizens.Count;
            kept.room = room;
            return room;
        }

        private static float Measure(Settlement town, Map.Map map)
        {
            int wanted = FarmingInitiative.FieldCellsWantedFor(town, map);
            if (wanted <= 0) return float.PositiveInfinity;
            ThingDef? crop = FarmingInitiative.CropFor(map);
            if (crop == null) return float.PositiveInfinity;
            if (DiggingNewLand(map)) return float.PositiveInfinity;

            int held = FarmingInitiative.FieldOf(map)?.CellCount ?? 0;
            int free = 0;
            int[] ground = FarmingInitiative.SowableGround(map, crop);
            for (int k = 0; k < ground.Length; k++)
            {
                IntVec3 cell = map.cellIndices.IndexToCell(ground[k]);
                if (!FarmingInitiative.CanSowIn(map, cell, crop)) continue;
                if (map.settlementCompound != null && map.settlementCompound.Reserves(CellRect.SingleCell(cell))) continue;
                free++;
            }
            return (held + free) / (float)wanted;
        }

        /// <summary>Channels being dug: the town is making new land (<see cref="IrrigationWorks"/>).</summary>
        private static bool DiggingNewLand(Map.Map map)
        {
            if (IrrigationDefOf.Irrigation == null || !IrrigationDefOf.Irrigation.IsFinished) return false;
            foreach (Thing _ in IrrigationWorks.PlannedChannels(map)) return true;
            return false;
        }

        /// <summary>Whether the land weighs on births and settling in the current age (see the class doc).</summary>
        public static bool LandBoundAge()
        {
            Research.EraDef? era = Find.ResearchManager?.CurrentEra;
            return era != null && era.order >= FirstEraOrder && era.order <= LastEraOrder;
        }

        /// <summary>The factor on <paramref name="town"/>'s birth chance from its land: 1 outside the land-bound ages or
        /// with room to spare, down to <see cref="NoRoomBirthFactor"/> with none.</summary>
        public static float BirthFactor(Settlement? town) =>
            town == null || !LandBoundAge() ? 1f : Factor(Room(town), NoRoomBirthFactor);

        /// <summary>The factor on the chance a wanderer settles in <paramref name="town"/>: 1 outside the land-bound ages
        /// or with room to spare, down to <see cref="NoRoomSettleFactor"/> with none.</summary>
        public static float SettleFactor(Settlement? town) =>
            town == null || !LandBoundAge() ? 1f : Factor(Room(town), NoRoomSettleFactor);

        /// <summary>The factor for a <paramref name="room"/> reading, falling in proportion from 1 at
        /// <see cref="RoomForGrowth"/> to <paramref name="floor"/> at 1 (no ground beyond the field) and below.</summary>
        public static float Factor(float room, float floor)
        {
            if (float.IsNaN(room) || room >= RoomForGrowth) return 1f;
            float share = Math.Clamp((room - 1f) / (RoomForGrowth - 1f), 0f, 1f);
            return floor + (1f - floor) * share;
        }

        private sealed class Cached
        {
            public int day = int.MinValue;
            public int people = -1;
            public float room;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Map.Map, Cached> cache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Map.Map, Cached>();
    }
}
