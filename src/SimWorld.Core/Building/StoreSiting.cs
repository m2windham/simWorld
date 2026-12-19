using System;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// Where the town raises a store larger than one cell (works lane). The storage hut is the one store sized to the
    /// strip of ground the compound keeps against its ring (<see cref="SettlementCompound.StorageCells"/>); every later
    /// form is a building of its own (<c>Buildings_StorageForms.xml</c>): a granary on posts, a storeroom, a Roman
    /// horreum, a tithe barn the length of four houses, a railway goods shed. None of those fits a one-cell strip, and
    /// none was ever built against a dormitory wall, so each goes on its own open ground at the edge of the village,
    /// nearest the door (<see cref="TownSiting"/>).
    /// <para/>
    /// Before, every form was one cell and the ladder only changed the label and the figure: a "tithe barn" stood a
    /// pace wide in a row of forty of them round the dormitory.
    /// </summary>
    public static class StoreSiting
    {
        /// <summary>Whether <paramref name="form"/> is a store that is sited on its own ground rather than in the
        /// compound's storage strip: any store more than one cell.</summary>
        public static bool HasOwnSite(ThingDef form) =>
            StorageForms.IsStorage(form) && (form.size.x > 1 || form.size.z > 1);

        /// <summary>The site the next store of <paramref name="form"/> would go on, if the map has one.</summary>
        public static bool TryFindSite(Map.Map map, ThingDef form, out TownSiting.Site site)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            return TownSiting.TryFindSite(map, form, TownSiting.Origin(map), out site);
        }

        /// <summary>Plans a store of <paramref name="form"/> in <paramref name="stuff"/> (or what the town can afford,
        /// when null) on its own site, claiming the site's ground as home; null when the map has no site for it.</summary>
        public static Blueprint? TryPlace(Map.Map map, ThingDef form, ThingDef? stuff)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (form == null) throw new ArgumentNullException(nameof(form));
            if (!TryFindSite(map, form, out TownSiting.Site site)) return null;
            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(form);
            if (blueprintDef == null) return null;
            TownSiting.ClaimHome(map, site.Rect);
            var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
            blueprint.stuffToUse = stuff ?? GenStuff.AffordableStuffFor(map, form);
            GenSpawn.Spawn(blueprint, site.Cell, map, site.Rot);
            return blueprint;
        }
    }
}
