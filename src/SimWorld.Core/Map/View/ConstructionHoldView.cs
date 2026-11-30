using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Things;

namespace SimWorld.Map.View
{
    /// <summary>
    /// Why one building site is not going up, read on a click: the answer to "I placed a wall and nothing is
    /// happening". Values only, taken at one tick, like everything on this seam. See
    /// <see cref="ConstructionHold"/> for the questions asked and the order they are asked in.
    ///
    /// <para/>Show <see cref="Text"/> under the site's "Built" percentage. When <see cref="IsHeld"/> is false the
    /// text says what is happening instead ("Kel is bringing wood for it."), which is worth showing too.
    /// </summary>
    public sealed class ConstructionHoldView
    {
        private ConstructionHoldView(bool hasMap, string? absenceReason, int thingId, bool found,
            ConstructionHoldKind kind, string text)
        {
            HasMap = hasMap;
            AbsenceReason = absenceReason;
            ThingId = thingId;
            Found = found;
            Kind = kind;
            Text = text;
        }

        /// <summary>False when no settlement interior is open to ask about; <see cref="AbsenceReason"/> says
        /// why.</summary>
        public bool HasMap { get; }

        public string? AbsenceReason { get; }

        /// <summary>The thing id asked about.</summary>
        public int ThingId { get; }

        /// <summary>Whether that id is a blueprint or frame on the open map. False for a finished building, a
        /// site already built or cancelled, or anything else.</summary>
        public bool Found { get; }

        /// <summary>Which hold it is, for an icon. <see cref="ConstructionHoldKind.None"/>: nothing is holding
        /// it.</summary>
        public ConstructionHoldKind Kind { get; }

        /// <summary>Whether something is actually keeping it back.</summary>
        public bool IsHeld => Found && Kind != ConstructionHoldKind.None;

        /// <summary>The plain sentence. Never empty.</summary>
        public string Text { get; }

        internal static ConstructionHoldView Absent(int thingId, string reason) =>
            new ConstructionHoldView(false, reason, thingId, false, ConstructionHoldKind.NotASite, reason);

        internal static ConstructionHoldView Of(SimWorld.Map.Map map, int thingId)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            Thing? site = Find(map, thingId);
            if (site == null)
            {
                return new ConstructionHoldView(true, null, thingId, false, ConstructionHoldKind.NotASite,
                    "Nothing is waiting to be built there.");
            }
            ConstructionHold hold = ConstructionHold.For(site);
            return new ConstructionHoldView(true, null, thingId, true, hold.Kind, hold.Text);
        }

        private static Thing? Find(SimWorld.Map.Map map, int thingId)
        {
            Thing? t = FindIn(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), thingId);
            return t ?? FindIn(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame), thingId);
        }

        private static Thing? FindIn(IReadOnlyList<Thing> things, int thingId)
        {
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i].thingIDNumber == thingId) return things[i];
            }
            return null;
        }
    }
}
