namespace SimWorld.Map.View
{
    /// <summary>
    /// One thing a field can be told to grow on the open settlement — a row of the crop picker
    /// (<see cref="LeverCatalogue.SowableCrops"/>), for <see cref="MapCommands.SetZonePlant"/> and
    /// <see cref="MapCommands.MarkGrowingZone"/>.
    /// </summary>
    public sealed class SowableCrop
    {
        internal SowableCrop(string defName, string label, bool isTree, bool canSowNow, string? reason)
        {
            DefName = defName;
            Label = label;
            IsTree = isTree;
            CanSowNow = canSowNow;
            Reason = reason;
        }

        /// <summary>The handle to pass to <see cref="MapCommands.SetZonePlant"/> or
        /// <see cref="MapCommands.MarkGrowingZone"/>.</summary>
        public string DefName { get; }

        /// <summary>Content's label, capitalised ("Comfrey", "Cotton crop"). Show this, never the defName.</summary>
        public string Label { get; }

        /// <summary>A tree, sown for its wood (<c>PlantProperties.IsTree</c>) rather than a field crop; a picker
        /// may list these apart.</summary>
        public bool IsTree { get; }

        /// <summary>Whether somebody on the map could sow it today, by the rule the sowers themselves apply
        /// (<c>WorkGiver_GrowerSow.CanSow</c>, the crop's Plants skill). False does not mean the command refuses
        /// it: a field may be planned for a sower who comes later, as in RimWorld, and stays unsown till then.</summary>
        public bool CanSowNow { get; }

        /// <summary>Why nobody can sow it yet, in the words <see cref="MapCommands.SetZonePlant"/>'s own result
        /// uses ("Nobody here can sow Comfrey yet: it needs Plants 8."); null when <see cref="CanSowNow"/>.</summary>
        public string? Reason { get; }
    }
}
