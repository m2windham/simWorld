using System.Collections.Generic;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// <see cref="WorkGiver_ConstructDeliverResourcesToShells"/> offers nothing, without walking a single house, when
    /// the map's blueprint and frame groups are both empty. That is the walk's own answer only if every blueprint and
    /// frame lands in one of those groups, which the lister decides by the def's category: so every def built as a
    /// blueprint or a frame must carry that category. These tests pin the content, and the shortcut both ways.
    /// </summary>
    public class ConstructionSiteGroupTests : ContentTestBase
    {
        public ConstructionSiteGroupTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void Every_blueprint_and_frame_def_is_of_its_own_category()
        {
            int blueprints = 0, frames = 0;
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs)
            {
                if (def.thingClass != null && typeof(Blueprint).IsAssignableFrom(def.thingClass))
                {
                    Assert.True(def.category == ThingCategory.Blueprint, def.defName + " is a blueprint of category " + def.category);
                    blueprints++;
                }
                if (def.thingClass != null && typeof(Frame).IsAssignableFrom(def.thingClass))
                {
                    Assert.True(def.category == ThingCategory.Frame, def.defName + " is a frame of category " + def.category);
                    frames++;
                }
            }
            Assert.True(blueprints > 0 && frames > 0);
        }

        [Fact]
        public void With_no_site_on_the_map_the_shell_delivery_offers_nothing_and_a_site_joins_the_blueprint_group()
        {
            var map = new CoreMap(12, 12, SimWorld.Map.TerrainDefOf.Soil);
            Pawn pawn = NewHuman("Builder");
            GenSpawn.Spawn(pawn, new IntVec3(1, 0, 1), map);
            var giver = (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("ConstructDeliverResourcesToShells").Worker;
            Assert.Empty(giver.PotentialWorkThingsGlobal(pawn));
            Assert.Empty(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint));
            Assert.Empty(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame));

            ThingDef? wallBlueprint = GenConstruct.BlueprintDefFor(DefDatabase<ThingDef>.GetNamed("Wall"));
            Assert.NotNull(wallBlueprint);
            Thing site = GenSpawn.Spawn(ThingMaker.MakeThing(wallBlueprint!), new IntVec3(5, 0, 5), map);
            Assert.Contains(site, map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint));
        }
    }
}
