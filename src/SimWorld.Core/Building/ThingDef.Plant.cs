using System.Collections.Generic;

namespace SimWorld.Defs
{
    /// <summary>
    /// What makes a ThingDef a growable plant (RimWorld: <c>RimWorld.PlantProperties</c>), trimmed to what
    /// <see cref="Building.Plant"/>'s growth tick and harvest actually use — no growth stages, no wind
    /// exposure/visual size. A <see cref="Building.Zone_Growing"/> names a plant def directly; <see cref="sowTags"/>
    /// only says whether a plant may be sown at all.
    /// </summary>
    public partial class PlantProperties
    {
        /// <summary>Real days (<see cref="Sim.GenDate.TicksPerDay"/> each) to grow from freshly sown to fully
        /// mature at a growth-rate factor of exactly 1 (perfect fertility × light × temperature). RimWorld's
        /// own per-species values are not sourced here — content picks and documents a number per species.</summary>
        public float growDays = 10f;

        /// <summary>What harvesting a mature plant of this def spawns; null means never harvestable for yield
        /// (RimWorld: decorative/wild growth that can only ever be cut, not harvested).</summary>
        public ThingDef? harvestedThingDef;

        /// <summary>Units of <see cref="harvestedThingDef"/> a fully-grown (Growth == 1) plant yields — scaled
        /// down by the plant's actual <see cref="Building.Plant.Growth"/> at harvest time.</summary>
        public int harvestYield;

        /// <summary>
        /// Minimum <see cref="Building.Plant.Growth"/> before a harvest job will target this plant at all.
        /// <b>Deviation:</b> defaults to 1 (fully grown only), where RimWorld harvests a plant from 65% growth (wiki, Plants); content
        /// sets RimWorld's 0.65 on the crops and the berry bush and 0.4 on trees. Ripeness is
        /// <see cref="Building.Plant.FullyGrown"/>: the growers wait for it, and take a food plant between
        /// this and ripe only while the settlement is short of food (<see cref="Building.WorkGiver_GrowerHarvest"/>).
        /// </summary>
        public float harvestMinGrowth = 1f;

        /// <summary>Minimum terrain fertility (<see cref="Map.TerrainDef.fertility"/>) a cell needs before a
        /// growing zone will sow this def there at all.</summary>
        public float sowMinFertility;

        /// <summary>Plants skill a pawn needs before it will sow this def (RimWorld:
        /// <c>PlantProperties.sowMinSkill</c>, checked by <c>WorkGiver_GrowerSow</c>). 0, the default, means
        /// anyone may sow it.</summary>
        public int sowMinSkill;

        /// <summary>Where this plant may be sown (RimWorld: <c>PlantProperties.sowTags</c>; its crops carry
        /// <c>Ground</c>). None, as on a wild berry bush, means nobody sows it — "they can't be grown by the
        /// player" (rimworldwiki.com/wiki/Berry_bush).</summary>
        public List<string>? sowTags;

        /// <summary>Sowable in open ground (RimWorld: <c>sowTags</c> contains <c>"Ground"</c>).</summary>
        public bool SowableInGround => sowTags != null && sowTags.Contains("Ground");

        /// <summary>
        /// What kind of harvest this plant gives (RimWorld: <c>PlantProperties.harvestTag</c>). RimWorld's
        /// content uses <c>"Standard"</c> for crops and <c>"Wood"</c> for trees; only the second is read here,
        /// through <see cref="IsTree"/>. Unset means an ordinary plant.
        /// </summary>
        public string? harvestTag;

        /// <summary>A plant whose harvest is wood (RimWorld: <c>PlantProperties.IsTree</c>, the same test on
        /// the same tag). A tree is felled for its wood by
        /// <see cref="Building.WorkGiver_ConstructChopWood"/>, never foraged by
        /// <see cref="Building.WorkGiver_GrowerHarvest"/> outside a growing zone.</summary>
        public bool IsTree => harvestTag == "Wood";

        /// <summary>A plant tall enough that a roof cannot go over it (RimWorld: <c>PlantProperties.interferesWithRoof</c>,
        /// true on RimWorld's trees). Read by <see cref="RoofUtility.FirstBlockingThing"/>: a builder fells it before the
        /// roof goes on, as anyone roofing over a sapling would. Backlog item 54, from main's #94.</summary>
        public bool interferesWithRoof;
    }

    /// <summary>
    /// Plant-layer half of <see cref="ThingDef"/> (system 16: Building — plant growth). Kept in its own
    /// partial file, matching the split <c>ThingDef.Things.cs</c>/<c>ThingDef.Building.cs</c> already use.
    /// </summary>
    public partial class ThingDef
    {
        /// <summary>Present only on Defs whose <c>thingClass</c> derives from <see cref="Building.Plant"/>.</summary>
        public PlantProperties? plant;
    }
}
