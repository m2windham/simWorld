using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Stats;

namespace SimWorld.Defs
{
    public partial class ThingDef
    {
        /// <summary>
        /// SimWorld: of <see cref="stuffCategories"/>, the ones this def is made of only when nothing better can be
        /// had, a door's hide flap or woven mat (backlog 113). A settlement's planner never picks a stuff of these
        /// while wood can still come to the site (<see cref="MakeshiftStuff"/>); a player may still choose one. Each
        /// must also be listed in <see cref="stuffCategories"/>, so the stuff is a legal one everywhere else. Its own
        /// file, so <c>ThingDef</c>'s shared parts are not edited.
        /// </summary>
        public List<StuffCategoryDef>? makeshiftStuffCategories;

        /// <summary>SimWorld: factors on this def's stats when it is made of a makeshift stuff
        /// (<see cref="makeshiftStuffCategories"/>), on top of the stuff's own <c>statFactors</c>: a hide hung in a
        /// doorway is a worse door than the same hide is a bed.</summary>
        public List<StatModifier>? makeshiftStatFactors;
    }
}
