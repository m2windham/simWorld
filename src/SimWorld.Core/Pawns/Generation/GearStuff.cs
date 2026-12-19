using System;
using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;

namespace SimWorld.Pawns.Generation
{
    /// <summary>
    /// The stuff a generated weapon or piece of armour is made of: the first of the kind's
    /// <see cref="PawnKindDef.gearStuff"/> the def can be made of (system: combat.eraraiders).
    ///
    /// <para/><b>Why.</b> The generators made every piece with no stuff at all, and a stuff-less blade fights as
    /// steel (<see cref="MaterialLadder.Sharpness"/>): a bronze age spearman came over the hill with a steel spear,
    /// a thousand years early, and a town that stripped the dead could only have melted down metal nobody could
    /// name. Real raiders carried the metal of their day, so each era's raider kind names it.
    ///
    /// <para/>Not a RimWorld method: RimWorld draws a stuff by commonality within the kind's money. A pure
    /// function of the kind and the def, no draw, so it changes no other roll of a run.
    /// </summary>
    public static class GearStuff
    {
        /// <summary>The stuff to make <paramref name="def"/> of for <paramref name="kind"/>, or null to leave it unset.</summary>
        public static ThingDef? For(PawnKindDef? kind, ThingDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            List<ThingDef>? stuffs = kind?.gearStuff;
            if (stuffs == null || !def.MadeFromStuff) return null;
            for (int i = 0; i < stuffs.Count; i++)
            {
                if (stuffs[i] != null && GenStuff.CanMake(stuffs[i], def)) return stuffs[i];
            }
            return null;
        }
    }
}
