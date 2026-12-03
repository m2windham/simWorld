namespace SimWorld.Defs
{
    public partial class ThingDef
    {
        /// <summary>
        /// Whether this is plain rock rather than an ore vein (RimWorld: <c>BuildingProperties.isNaturalRock</c>).
        /// <see cref="SimWorld.AI.JobDriver_Mine"/> reads it for the one thing it decides: a pick hit does 80 damage to
        /// plain rock and 40 to anything else, so rock gives way twice as fast per hit point as a vein of the
        /// same toughness. True on Sandstone, Granite and Limestone; off, the default, on every vein and on
        /// collapsed rock, whose own comment says clearing it is meant to cost work.
        /// </summary>
        public bool isNaturalRock;
    }
}
