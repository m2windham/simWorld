using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;

namespace SimWorld.Economy
{
    /// <summary>
    /// How heavy a kind of good is to cart for what it is worth, against grain: what a town's neighbour weighs when it
    /// is offered the good in kind (<see cref="PaymentInKind"/>). Content, not code, so a new bulk good says so in its
    /// own file. A good no cartage names is light for its worth (metal, tools, cloth, hides, worked goods) and rides
    /// home in the carts that brought the grain.
    ///
    /// <para/>RimWorld has no counterpart: its traders take anything at its price, carried off by drop pod or pack
    /// animal with no thought for the road. Overland carting before the railway was the great cost of anything heavy
    /// and cheap, and how far a good could go was set by its worth against its weight.
    /// </summary>
    public class CartageDef : Def
    {
        /// <summary>The goods this cartage applies to, by name.</summary>
        public List<ThingDef> things = new List<ThingDef>();

        /// <summary>Every good in these categories (listed directly in a good's <c>thingCategories</c>).</summary>
        public List<ThingCategoryDef> thingCategories = new List<ThingCategoryDef>();

        /// <summary>
        /// What carting a silver's worth of the good costs, in multiples of what carting a silver's worth of grain
        /// costs over the same road. 1 is as bulky as grain; building stone is some twenty-five times bulkier.
        /// </summary>
        public float bulk;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (things.Count == 0 && thingCategories.Count == 0) yield return "CartageDef " + defName + " names no goods.";
            if (bulk <= 0f) yield return "CartageDef " + defName + " has no bulk.";
        }
    }
}
