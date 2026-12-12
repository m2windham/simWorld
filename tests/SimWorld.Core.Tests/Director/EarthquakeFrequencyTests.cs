using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A quake that brings down a sixth to nearly half of a settlement is a major disaster, rare in real life even
    /// where the ground moves most. A play-style playtest saw one every 30 to 60 days. These pin the gap, not the
    /// numbers: a settlement that has just been shaken is not shaken again within years.
    /// </summary>
    public class EarthquakeFrequencyTests : ContentTestBase
    {
        public EarthquakeFrequencyTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
        }

        private static IncidentDef Quake => DefDatabase<IncidentDef>.GetNamed("Earthquake");

        [Fact]
        public void A_settlement_shaken_once_is_not_shaken_again_for_years()
        {
            var map = new CoreMap(24, 24, SimWorld.Map.TerrainDefOf.Soil);
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Faultline", 0);
            SpawnWalls(map, 30);
            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { settlement });
            target.Map = map;
            Find.God.Attention.Focus(settlement);
            // No quake in a town's first two months (earliestDay); start the clock after that.
            int first = (Quake.earliestDay + 1) * GenDate.TicksPerDay;
            Find.TickManager.DebugSetTicksGame(first);

            var parms = new IncidentParms { target = target };
            Assert.True(Quake.Worker.CanFireNow(parms));
            Assert.True(Find.Storyteller.TryFire(new FiringIncident(Quake, null, parms)));

            foreach (int years in new[] { 1, 2 })
            {
                Find.TickManager.DebugSetTicksGame(first + years * GenDate.TicksPerYear);
                Assert.False(Quake.Worker.CanFireNow(new IncidentParms { target = target }),
                    "shaken again " + years + " year(s) later");
            }

            Find.TickManager.DebugSetTicksGame(first + (int)(Quake.minRefireDays * GenDate.TicksPerDay));
            Assert.True(Quake.Worker.CanFireNow(new IncidentParms { target = target }));
        }

        [Fact]
        public void An_earthquake_is_among_the_rarest_misc_events()
        {
            float total = 0f, count = 0f;
            foreach (IncidentDef def in DefDatabase<IncidentDef>.AllDefsListForReading)
            {
                if (def.category?.defName != "Misc") continue;
                total += def.baseChance;
                count++;
            }

            Assert.True(count > 3);
            Assert.True(Quake.baseChance <= total / count / 3f,
                "an earthquake should be picked far less often than an ordinary misc event");
        }

        private static void SpawnWalls(CoreMap map, int count)
        {
            ThingDef wall = DefDatabase<ThingDef>.GetNamed("Wall");
            int placed = 0;
            foreach (IntVec3 c in map.AllCells)
            {
                if (placed >= count) break;
                if (!GenGrid.Standable(c, map) || GenGrid.GetThingList(c, map).Count != 0) continue;
                GenSpawn.Spawn(ThingMaker.MakeThing(wall), c, map);
                placed++;
            }
            Assert.Equal(count, placed);
        }
    }
}
