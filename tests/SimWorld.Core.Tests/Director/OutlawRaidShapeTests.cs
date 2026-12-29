using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Outlaws never come to burn the crops (<see cref="RaidStrategyWorker_BurnFields"/>). Burning a harvest is war,
    /// done to hurt an enemy people; brigands live off what they can carry away. An outlaw band outnumbered at the town
    /// goes for the herd or for anyone working out alone, and a raiding people still burns fields as before.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawRaidShapeTests : ContentTestBase
    {
        public OutlawRaidShapeTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
        }

        private static RaidStrategyDef Strategy(string defName) => DefDatabase<RaidStrategyDef>.GetNamed(defName);

        private static RaidStrategyDef Assault => Strategy("ImmediateAttack");

        private (CoreMap Map, Settlement Town, Faction Ours) Town(int citizens)
        {
            var map = new CoreMap(60, 60, SimWorld.Map.TerrainDefOf.Soil);
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Find.FactionManager.Add(ours);
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, ours, "Ashford", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = NewHuman("Ashford" + i);
                p.faction = ours;
                town.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(50 + i % 5, 0, 50 + i / 5), map);
            }
            // Standing crops, enough to burn.
            var zone = new Zone_Growing { plantDefToGrow = DefDatabase<ThingDef>.GetNamed("Plant_Rice") };
            map.zoneManager.RegisterZone(zone);
            for (int i = 0; i < RaidShapes.MinCropsToBurn + 4; i++)
            {
                IntVec3 c = new IntVec3(20 + i % 6, 0, 10 + i / 6);
                map.zoneManager.AddCell(zone, c);
                var plant = (Plant)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Plant_Rice"));
                plant.Growth = 0.8f;
                GenSpawn.Spawn(plant, c, map);
            }
            return (map, town, ours);
        }

        private List<Pawn> Count(int n) => Enumerable.Range(0, n).Select(i => NewHuman("Counted" + i)).ToList();

        [Fact]
        public void An_outlaw_band_never_comes_to_burn_the_crops_but_a_raiding_people_still_does()
        {
            (CoreMap map, Settlement town, Faction ours) = Town(8);
            Assert.True(RaidShapes.StandingCropCount(map, unburntOnly: true) >= RaidShapes.MinCropsToBurn);
            Faction outlaws = OutlawBand.GetOrMake();
            var tribe = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(tribe);

            Assert.False(Strategy("BurnFields").Worker.CanUseWith(outlaws));
            Assert.Contains(Strategy("BurnFields"), RaidShapes.SoftTargets(tribe, town, map));
            Assert.DoesNotContain(Strategy("BurnFields"), RaidShapes.SoftTargets(outlaws, town, map));

            // Outnumbered, the outlaws go for something they can take, or come at the town, never for the fields.
            for (int i = 0; i < 20; i++)
            {
                Assert.NotSame(Strategy("BurnFields"), RaidShapes.Choose(Assault, outlaws, Count(2), town, map, Rand.Current));
            }

            // A herd in reach: they come for the herd.
            for (int i = 0; i < 6; i++)
            {
                var beast = new Pawn(DefDatabase<ThingDef>.GetNamed("Muffalo"), "Muffalo" + i) { faction = ours };
                GenSpawn.Spawn(beast, new IntVec3(30 + i, 0, 30), map);
            }
            List<RaidStrategyDef> soft = RaidShapes.SoftTargets(outlaws, town, map);
            Assert.Contains(Strategy("CattleRaid"), soft);
            Assert.DoesNotContain(Strategy("BurnFields"), soft);
            for (int i = 0; i < 20; i++)
            {
                Assert.NotSame(Strategy("BurnFields"), RaidShapes.Choose(Assault, outlaws, Count(2), town, map, Rand.Current));
            }
        }
    }
}
