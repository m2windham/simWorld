using SimWorld.Defs;

namespace SimWorld.Building
{
    /// <summary>
    /// Whether a finished building is one a townsperson would name when telling what the town built: a house, a
    /// granary, a smithy, a well, a mill, a gun emplacement. Not a piece of a run laid cell by cell (a length of wall,
    /// a door in it, a stretch of fence, ditch or conduit), not the furniture and fixtures inside a room (a bed, a
    /// table, a hearth, a cooler, a sculpture), not a grave or a trap, and not a building rebuilt in place over the one
    /// it replaces.
    ///
    /// <para/><b>Why.</b> The run's recap (<see cref="Sim.RunStory.Built"/>) counted every frame its people finished, so
    /// one ringwall of forty cells counted forty, and a long run ended on "Built 1,412", a number that told the player
    /// nothing. Taking out the runs still left every bed, table and hearth: a town of forty-five read 400 to 650
    /// "buildings raised" by day 600, four or five beds to a house. Real-life annals record the church, the mill and
    /// the new houses, not the courses of stone or the bedsteads.
    ///
    /// <para/><b>How it is read.</b> Off the build list's own headings (<see cref="DesignationCategoryDef"/>) rather than
    /// a new content field: storage, production and farmland (a well, a pump) are buildings; a power entry counts when
    /// it makes power (a generator, a wind turbine), not a battery; a defence counts when it is a gun emplacement
    /// (<see cref="CompProperties_TurretGun"/>). Furniture, temperature, art and misc (graves, pyres, traps) do not.
    /// A house is a plan of walls, a door and beds, not one building, so it counts once, when it first stands whole
    /// (<see cref="DwellingPlanner"/>): the town's houses are in the count and their beds are not.
    /// </summary>
    public static class NamedBuildings
    {
        /// <summary>Whether finishing <paramref name="def"/> counts as a building raised. <paramref name="replacedOne"/>
        /// is whether it went up over a building it replaces (<see cref="GenConstruct.ThingToReplace"/>).</summary>
        public static bool Counts(ThingDef? def, bool replacedOne)
        {
            if (def == null || replacedOne || def.category != ThingCategory.Building) return false;
            return !IsPieceOfARun(def) && IsStructure(def);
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

        /// <summary>A building in its own right (a store, a workshop, a well, a power plant, a gun emplacement), as
        /// against furniture or a fixture inside a room, a grave or a trap.</summary>
        public static bool IsStructure(ThingDef def)
        {
            if (def == null) return false;
            if (def.GetCompProperties<CompProperties_TurretGun>() != null) return true;
            DesignationCategoryDef heading = DesignationCategoryDef.Of(def);
            if (ReferenceEquals(heading, StructureHeadingDefOf.Power)) return def.GetCompProperties<CompProperties_PowerPlant>() != null;
            return ReferenceEquals(heading, StructureHeadingDefOf.Storage)
                || ReferenceEquals(heading, StructureHeadingDefOf.Production)
                || ReferenceEquals(heading, StructureHeadingDefOf.Farmland);
        }
    }

    /// <summary>The build headings whose members are buildings in their own right (<see cref="NamedBuildings"/>).</summary>
    [DefOf]
    public static class StructureHeadingDefOf
    {
        public static DesignationCategoryDef Storage = null!;
        public static DesignationCategoryDef Production = null!;
        public static DesignationCategoryDef Power = null!;
        public static DesignationCategoryDef Farmland = null!;
    }
}
