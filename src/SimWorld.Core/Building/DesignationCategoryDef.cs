using System.Collections.Generic;

using SimWorld.Defs;

namespace SimWorld.Building
{
    /// <summary>
    /// A heading the build list groups its options under (RimWorld: <c>DesignationCategoryDef</c>, the tabs of
    /// the architect menu: Structure, Furniture, Production, Temperature, Power...). The problem it solves is
    /// the same at every age: a list of everything placeable is unreadable past a dozen entries, and the town
    /// of the later ages offers forty-odd. A Neolithic hut has walls, a bed and a store; an industrial town has
    /// six kinds of storage, four of power and a smelter for each metal, and the player finds them by kind.
    ///
    /// <para/><b>Inverted from RimWorld, on purpose.</b> RimWorld has each <c>ThingDef</c> name its own
    /// <c>designationCategory</c>. Here the category names its members (<see cref="buildables"/>), so giving the
    /// forty-odd shipped buildings a heading edits no building file another lane may be holding; a new building
    /// joins a heading by adding its defName to one list, and one not listed anywhere falls under
    /// <see cref="DesignationCategoryDefOf.Misc"/> rather than being lost. A building is under at most one
    /// heading (pinned by a content test).
    /// </summary>
    public class DesignationCategoryDef : Def
    {
        /// <summary>Where the heading sits among the others, lowest first (RimWorld: <c>order</c>, though
        /// RimWorld sorts descending; here the build list reads top to bottom from the walls).</summary>
        public int order;

        /// <summary>The buildable things filed under this heading: the entity a blueprint builds, never the
        /// blueprint or frame def.</summary>
        public List<ThingDef>? buildables;

        /// <summary>The heading <paramref name="def"/> is filed under, or <see cref="DesignationCategoryDefOf.Misc"/>
        /// when no heading lists it. A linear scan over a handful of short lists: read by the build list, which
        /// is a slow-clock capture.</summary>
        public static DesignationCategoryDef Of(ThingDef def)
        {
            IReadOnlyList<DesignationCategoryDef> all = DefDatabase<DesignationCategoryDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                List<ThingDef>? members = all[i].buildables;
                if (members != null && members.Contains(def)) return all[i];
            }
            return DesignationCategoryDefOf.Misc;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (string.IsNullOrEmpty(label)) yield return "a build heading needs a label: the host shows it";
            if (buildables == null) yield break;
            var seen = new HashSet<ThingDef>();
            for (int i = 0; i < buildables.Count; i++)
            {
                ThingDef d = buildables[i];
                if (!seen.Add(d)) yield return "lists " + d.defName + " twice";
                if (d.category == ThingCategory.Blueprint || d.category == ThingCategory.Frame)
                    yield return "lists " + d.defName + ", a blueprint or frame; list the thing it builds";
            }
        }
    }

    /// <summary>The fallback heading, bound the way every per-module <c>[DefOf]</c> class is; its own file so
    /// no shared DefOf class is edited.</summary>
    [DefOf]
    public static class DesignationCategoryDefOf
    {
        /// <summary>Whatever no other heading lists.</summary>
        public static DesignationCategoryDef Misc = null!;
    }
}
