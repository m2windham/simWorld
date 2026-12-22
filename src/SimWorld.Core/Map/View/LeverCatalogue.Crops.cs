using System.Collections.Generic;

using SimWorld.Defs;

namespace SimWorld.Map.View
{
    public static partial class LeverCatalogue
    {
        /// <summary>
        /// Everything a field on the open settlement can be told to grow: every plant content marks as sown in
        /// open ground (<c>PlantProperties.SowableInGround</c>, RimWorld's <c>sowTags</c> "Ground" — the crops and
        /// the trees; wild growth carries none and is never offered). Before this the host carried its own list
        /// of two crops, and cotton and comfrey, which the settlement needs for cloth and medicine, could not be
        /// chosen.
        ///
        /// <para/>Each row says whether anyone here can sow it now and, when not, the reason
        /// <see cref="MapCommands.SetZonePlant"/>'s own result gives (<see cref="MapCommands.WhyNobodyCanSow"/>,
        /// one sentence for both). Every row is accepted by <see cref="MapCommands.SetZonePlant"/> and
        /// <see cref="MapCommands.MarkGrowingZone"/>, whose only crop refusal is a def with no plant properties;
        /// a crop nobody can sow yet is planned and warned about, never refused, as in RimWorld.
        ///
        /// <para/>Field crops first, then trees, each by label (ordinal, then defName). Empty when no settlement is open: whether
        /// anyone can sow is a question about the people on a map.
        /// </summary>
        public static IReadOnlyList<SowableCrop> SowableCrops()
        {
            SimWorld.Map.Map? map = MapCommands.OpenMap();
            if (map == null) return System.Array.Empty<SowableCrop>();

            var plants = new List<ThingDef>();
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].plant != null && all[i].plant!.SowableInGround) plants.Add(all[i]);
            }
            plants.Sort(static (a, b) =>
            {
                int tree = a.plant!.IsTree.CompareTo(b.plant!.IsTree);
                if (tree != 0) return tree;
                int label = string.CompareOrdinal(a.LabelCap, b.LabelCap);
                return label != 0 ? label : string.CompareOrdinal(a.defName, b.defName);
            });

            var result = new List<SowableCrop>(plants.Count);
            for (int i = 0; i < plants.Count; i++)
            {
                ThingDef def = plants[i];
                string? reason = MapCommands.WhyNobodyCanSow(map, def);
                result.Add(new SowableCrop(def.defName, def.LabelCap, def.plant!.IsTree, reason == null, reason));
            }
            return result;
        }
    }
}
