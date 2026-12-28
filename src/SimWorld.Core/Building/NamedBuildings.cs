using SimWorld.Defs;

namespace SimWorld.Building
{
    /// <summary>
    /// Whether a finished building is one a townsperson would name when telling what the town built: a granary, a
    /// smithy, a well, a bed. Not a piece of a run laid cell by cell, a length of wall, a door in it, a stretch of
    /// fence, ditch or conduit, and not a building rebuilt in place over the one it replaces.
    ///
    /// <para/><b>Why.</b> The run's recap (<see cref="Sim.RunStory.Built"/>) counted every frame its people finished, so
    /// one ringwall of forty cells counted forty, and a long run ended on "Built 1,412", a number that told the player
    /// nothing. Real-life annals record the church and the mill, not the courses of stone. The pieces are read off what
    /// the code already knows about them (<see cref="GenConstruct.ReplaceTag"/>'s wall and door, the fence, the
    /// irrigation channel, and anything that is not an edifice, which is what a conduit laid under a wall is), rather
    /// than a new content field.
    /// </summary>
    public static class NamedBuildings
    {
        /// <summary>Whether finishing <paramref name="def"/> counts as a building raised. <paramref name="replacedOne"/>
        /// is whether it went up over a building it replaces (<see cref="GenConstruct.ThingToReplace"/>).</summary>
        public static bool Counts(ThingDef? def, bool replacedOne)
        {
            if (def == null || replacedOne || def.category != ThingCategory.Building) return false;
            return !IsPieceOfARun(def);
        }

        /// <summary>A wall, a door, a fence, an irrigation channel, or a building that is no edifice (a conduit): laid
        /// a cell at a time, and named, if at all, as the whole it makes.</summary>
        public static bool IsPieceOfARun(ThingDef def)
        {
            if (def == null) return false;
            if (!def.IsEdifice) return true;
            string? tag = GenConstruct.ReplaceTag(def);
            if (tag == "Wall" || tag == "Door") return true;
            return ReferenceEquals(def, FenceDefOf.Fence) || ReferenceEquals(def, Farming.IrrigationDefOf.IrrigationChannel);
        }
    }
}
