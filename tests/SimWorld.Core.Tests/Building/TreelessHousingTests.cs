using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Backlog 115. On seed 99, a map with 1 to 5 trees, a played town that had learned Windbreak shelters built
    /// wood-walled huts and waited about 90 days on logs with two houses going up and everyone else idle, while the
    /// age's line named only an edict. These pin the line naming the pit house once the hut is known and short
    /// (<see cref="HousePlanAdvice"/>), and more houses going up when the builders and the stuff are there, but not
    /// when the stuff is not (<see cref="HouseRaising"/>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class TreelessHousingTests : ContentTestBase
    {
        public TreelessHousingTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static ThingDef Wood => DefDatabase<ThingDef>.GetNamed("WoodLog");

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        // ---- the age's line ----

        /// <summary>A generated town with every tree and log taken off its map and none in its ledger.</summary>
        private static Settlement TreelessTown()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "treeless", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "Treeless", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(99), "Bramblemarsh");
            CoreMap map = town.EnterMap(world);
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Plant)
                .Where(p => p.def.plant?.IsTree == true).Concat(map.listerThings.ThingsOfDef(Wood)).ToList()) t.Destroy();
            town.SetStoreCount(Wood, 0);
            if (DwellingUtility.Households(town).Count == 0)
            {
                List<Pawn> people = town.Citizens.Where(p => !p.Dead).ToList();
                for (int i = 0; i + 1 < people.Count; i += 2) Find.FamilyManager.FoundHousehold(people[i], people[i + 1], 0);
            }
            return town;
        }

        [Fact]
        public void A_treeless_town_that_knows_only_the_hut_is_pointed_at_the_pit_house()
        {
            Settlement town = TreelessTown();
            Learn("WindbreakShelters");
            var housed = new EraCondition_Housed { share = 0.5f };

            HousePlanAdvice.Advice? advice = HousePlanAdvice.BetterPlanToLearn(new[] { town });
            Assert.NotNull(advice);
            Assert.Equal("House_Paleo", advice!.Raised.defName);
            Assert.Same(Wood, advice.ShortOf);
            Assert.Equal(new[] { "House_Meso" }, advice.Better.Select(d => d.defName));

            IReadOnlyList<ResearchProjectDef> route = EraConditionBlockers.ResearchWaitedOn(housed, EraConditionContext.Now());
            Assert.NotEmpty(route);
            Assert.Equal("PitDwellings", route[0].defName);

            EraConditionBlocker blocker = EraConditionBlockers.Explain(housed, EraConditionContext.Now());
            Assert.NotNull(blocker.Blocker);
            Assert.Contains("pit dwellings research", blocker.Blocker!, System.StringComparison.OrdinalIgnoreCase);
            Assert.Contains("windbreak huts wait on wood", blocker.Blocker!);
            Assert.Equal("research:PitDwellings", blocker.Key);
        }

        [Fact]
        public void A_town_with_the_timber_for_its_huts_is_not_sent_elsewhere()
        {
            Settlement town = TreelessTown();
            Learn("WindbreakShelters");
            town.SetStoreCount(Wood, 100000);
            var housed = new EraCondition_Housed { share = 0.5f };

            Assert.Null(HousePlanAdvice.BetterPlanToLearn(new[] { town }));
            Assert.Empty(EraConditionBlockers.ResearchWaitedOn(housed, EraConditionContext.Now()));
            EraConditionBlocker blocker = EraConditionBlockers.Explain(housed, EraConditionContext.Now());
            Assert.True(blocker.Blocker == null || !blocker.Blocker.Contains("research"));
        }

        [Fact]
        public void Once_the_pit_house_is_known_nothing_more_is_named()
        {
            Settlement town = TreelessTown();
            Learn("WindbreakShelters");
            Learn("PitDwellings");
            var housed = new EraCondition_Housed { share = 0.5f };

            Assert.Null(HousePlanAdvice.BetterPlanToLearn(new[] { town }));
            Assert.Empty(EraConditionBlockers.ResearchWaitedOn(housed, EraConditionContext.Now()));
        }

        // ---- houses at once ----

        /// <summary>A band of <paramref name="couples"/> households of two on open soil, every one of them standing on
        /// the map but those past <paramref name="onMap"/> (away), that knows the pit house; with <paramref name="logs"/>
        /// wood lying in reach.</summary>
        private static (Settlement, CoreMap) DiggingBand(int couples, int logs, int onMap = int.MaxValue)
        {
            Learn("WindbreakShelters");
            Learn("PitDwellings");
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Bramblemarsh", 0);
            var map = new CoreMap(120, 120, TerrainDefOf.Soil);
            int spot = 0;
            for (int i = 0; i < couples; i++)
            {
                Pawn a = NewHuman("A" + i), b = NewHuman("B" + i);
                settlement.AddCitizen(a);
                settlement.AddCitizen(b);
                Find.FamilyManager.FoundHousehold(a, b, 0);
                foreach (Pawn p in new[] { a, b })
                {
                    if (spot < onMap) GenSpawn.Spawn(p, new IntVec3(5 + spot % 20, 0, 5 + spot / 20), map);
                    spot++;
                }
            }
            for (int i = 0; i * 75 < logs; i++)
            {
                Thing stack = ThingMaker.MakeThing(Wood);
                stack.stackCount = System.Math.Min(75, logs - i * 75);
                GenSpawn.Spawn(stack, new IntVec3(100 + i % 10, 0, 100 + i / 10), map);
            }
            return (settlement, map);
        }

        private static void Pass(Settlement settlement, CoreMap map, int pass)
        {
            Find.TickManager.DebugSetTicksGame(pass * ConstructionInitiativeTuning.IntervalTicks);
            SettlementConstructionInitiative.TickSettlement(settlement, map);
        }

        /// <summary>The most houses going up at once over <paramref name="passes"/> planning passes.</summary>
        private static int PeakUnderway(Settlement settlement, CoreMap map, int passes = 40)
        {
            int peak = 0;
            for (int pass = 0; pass < passes; pass++)
            {
                Pass(settlement, map, pass);
                peak = System.Math.Max(peak, DwellingUtility.CountUnderway(map));
            }
            return peak;
        }

        [Fact]
        public void A_band_with_idle_hands_and_the_stuff_raises_more_than_two_houses_at_once()
        {
            (Settlement band, CoreMap map) = DiggingBand(couples: 12, logs: 3000);
            int builders = HouseRaising.Builders(band, map);
            Assert.Equal(24, builders);

            int peak = PeakUnderway(band, map);
            Assert.InRange(peak, DwellingTuning.MaxUnderway + 1, HouseRaising.MaxUnderway(builders));
        }

        [Fact]
        public void A_band_without_the_stuff_keeps_to_two_houses_whatever_its_hands()
        {
            (Settlement band, CoreMap map) = DiggingBand(couples: 12, logs: 0);
            Assert.Equal(24, HouseRaising.Builders(band, map));

            Assert.InRange(PeakUnderway(band, map), 1, DwellingTuning.MaxUnderway);
        }

        [Fact]
        public void More_builders_raise_more_houses_at_once_and_children_are_not_builders()
        {
            // The same twelve households and the same stuff, but only eight of the people at home to build.
            (Settlement few, CoreMap fewMap) = DiggingBand(couples: 12, logs: 3000, onMap: 8);
            Assert.Equal(8, HouseRaising.Builders(few, fewMap));
            Assert.InRange(PeakUnderway(few, fewMap), 1, DwellingTuning.MaxUnderway);

            foreach (Pawn p in few.Citizens) p.ageTracker.DebugSetAge(6f);
            Assert.Equal(0, HouseRaising.Builders(few, fewMap));

            Assert.True(HouseRaising.MaxUnderway(40) > HouseRaising.MaxUnderway(12));
            Assert.Equal(DwellingTuning.MaxUnderway, HouseRaising.MaxUnderway(0));
        }

        /// <summary>A house raised past the old cap is a house like any other in a save, and a pass after the load
        /// plans no more than the hands and stuff allow.</summary>
        [Fact]
        public void Houses_raised_together_round_trip_through_Scribe()
        {
            (Settlement band, CoreMap map) = DiggingBand(couples: 12, logs: 3000);
            PeakUnderway(band, map);
            List<Dwelling> records = map.settlementCompound!.dwellings;
            int before = DwellingUtility.CountUnderway(map);
            Assert.True(before > DwellingTuning.MaxUnderway);

            for (int i = 0; i < records.Count; i++)
            {
                string xml = Scribe.SaveToString(records[i], "dwelling");
                Dwelling back = Scribe.Load<Dwelling>(xml, "dwelling", out IReadOnlyList<string> errors, Content.Database);
                Assert.Empty(errors);
                Assert.Same(records[i].def, back.def);
                Assert.Equal(records[i].id, back.id);
                Assert.Equal(records[i].bedsRequired, back.bedsRequired);
                records[i] = back;
            }
            Assert.Equal(before, DwellingUtility.CountUnderway(map));
            Pass(band, map, 41);
            Assert.InRange(DwellingUtility.CountUnderway(map), before, HouseRaising.MaxUnderway(HouseRaising.Builders(band, map)));
        }
    }
}
