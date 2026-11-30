using System;

namespace SimWorld.Map.View
{
    /// <summary>
    /// The "why isn't this being built?" read: <see cref="WhyNotBuilt(int)"/> and its overloads. A click-time
    /// query rather than a field on every <see cref="ThingView"/>, because answering it walks the builders and
    /// the material on the map, which is fine once on a click and wasteful thirteen thousand times a frame. Its
    /// own file so the per-frame capture stays as it was.
    /// </summary>
    public sealed partial class MapViewSnapshot
    {
        /// <summary>Why the blueprint or frame <paramref name="thingId"/> is not going up, in whichever
        /// settlement the god has open (the same focus <see cref="Capture()"/> resolves).</summary>
        public static ConstructionHoldView WhyNotBuilt(int thingId)
        {
            int? tile = FocusedTile(out string? reason);
            if (tile == null) return ConstructionHoldView.Absent(thingId, reason!);
            return WhyNotBuilt(tile.Value, thingId);
        }

        /// <summary>The same, in the settlement on <paramref name="tile"/>.</summary>
        public static ConstructionHoldView WhyNotBuilt(int tile, int thingId)
        {
            SimWorld.Map.Map? map = InteriorOf(tile, out string? reason, out _);
            if (map == null) return ConstructionHoldView.Absent(thingId, reason!);
            return WhyNotBuilt(map, thingId);
        }

        /// <summary>The same on a map held directly, for the core's own tests and tools.</summary>
        public static ConstructionHoldView WhyNotBuilt(SimWorld.Map.Map map, int thingId)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            return ConstructionHoldView.Of(map, thingId);
        }
    }
}
