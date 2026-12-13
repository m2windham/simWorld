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
    /// A band without timber digs (<see cref="DwellingMaterials"/>). On the playstyle bench's seed 99, a nearly treeless
    /// map, the played styles learned Windbreak shelters on day 66 and Pit dwellings on day 72, started two windbreak
    /// huts whose walls waited on logs for the rest of the first age, and left it on days 194 to 249; the pit house was
    /// known the whole time. These pin the hut given up for the pit house, and the huts that must not be: one whose
    /// timber is in reach, and one mostly built.
    /// </summary>
    [Collection("GlobalDefs")]
    public class StalledDwellingReplanTests : ContentTestBase
    {
        public StalledDwellingReplanTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Wood => DefDatabase<ThingDef>.GetNamed("WoodLog");

        private static void Learn(string project) =>
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(project));

        /// <summary>A band of <paramref name="couples"/> households of two that knows windbreaks, on open soil with no
        /// tree and no log anywhere.</summary>
        private static (Settlement, CoreMap) TreelessBand(int couples)
        {
            Learn("WindbreakShelters");
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Bramblemarsh", 0);
            for (int i = 0; i < couples; i++)
            {
                Pawn a = NewHuman("A" + i), b = NewHuman("B" + i);
                settlement.AddCitizen(a);
                settlement.AddCitizen(b);
                Find.FamilyManager.FoundHousehold(a, b, 0);
            }
            return (settlement, new CoreMap(120, 120, TerrainDefOf.Soil));
        }

        private static void Pass(Settlement settlement, CoreMap map, int pass)
        {
            Find.TickManager.DebugSetTicksGame(pass * ConstructionInitiativeTuning.IntervalTicks);
            SettlementConstructionInitiative.TickSettlement(settlement, map);
        }

        /// <summary>Passes until the band has windbreak huts going up, none of them built: their walls wait on logs.</summary>
        private static List<Dwelling> HutsWaitingOnWood(Settlement settlement, CoreMap map)
        {
            for (int pass = 0; pass < 40; pass++) Pass(settlement, map, pass);
            List<Dwelling> huts = DwellingUtility.DwellingsOn(map).ToList();
            Assert.NotEmpty(huts);
            Assert.All(huts, h => Assert.Equal("House_Paleo", h.def.defName));
            Assert.All(huts, h => Assert.False(h.IsComplete(map)));
            Assert.All(huts, h => Assert.True(DwellingMaterials.StillNeeded(map, h).TryGetValue(Wood, out int w) && w > 0));
            return huts;
        }

        private static IEnumerable<Thing> SitesOn(CoreMap map, Dwelling d) =>
            d.footprint.Cells.SelectMany(c => map.thingGrid.ThingsListAt(c)).Where(t => t is Blueprint || t is Frame).Distinct();

        private static void BuildWalls(CoreMap map, Dwelling d, float share)
        {
            Pawn builder = NewHuman("Builder");
            var walls = d.Parts.Where(p => p.Kind == DwellingPartKind.Wall).ToList();
            int target = (int)System.Math.Ceiling(walls.Count * share);
            int built = 0;
            foreach ((DwellingPartKind _, IntVec3 cell, Rot4 _) in walls)
            {
                if (built >= target) break;
                Blueprint? bp = map.thingGrid.ThingsListAt(cell).OfType<Blueprint>().FirstOrDefault();
                if (bp == null) continue;
                bp.ReplaceWithFrame().CompleteConstruction(builder);
                built++;
            }
            Assert.Equal(target, built);
        }

        [Fact]
        public void A_treeless_band_that_learns_pit_houses_gives_up_its_unfinished_windbreak_huts_and_digs()
        {
            (Settlement band, CoreMap map) = TreelessBand(couples: 10);
            List<Dwelling> huts = HutsWaitingOnWood(band, map);

            // Without another plan there is nothing better to raise: the huts wait, as before.
            Pass(band, map, 40);
            Assert.All(huts, h => Assert.False(h.beingDemolished));
            Assert.All(huts, h => Assert.Contains(h, DwellingUtility.DwellingsOn(map)));

            Learn("PitDwellings");
            Assert.Same(ShelterKit.Rung("House_Meso"), DwellingMaterials.PlanToRaise(map));
            Pass(band, map, 41);

            // The huts are struck off, nothing of them left waiting on a log, and pit houses are going up instead.
            IReadOnlyList<Dwelling> now = DwellingUtility.DwellingsOn(map);
            Assert.All(huts, h => Assert.DoesNotContain(h, now));
            Assert.DoesNotContain(now, d => d.def.defName == "House_Paleo");
            Assert.All(huts, h => Assert.DoesNotContain(SitesOn(map, h), s => DwellingUtility.DwellingAt(map, s.Position) == null));
            Assert.InRange(DwellingUtility.CountUnderway(map), 1, DwellingTuning.MaxUnderway);
            Assert.All(now, d => Assert.Equal("House_Meso", d.def.defName));
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.Contains("gives up") && e.incidentDefName.Contains("pit house"));

            // And the pit houses are not given up in turn: no churn.
            List<Dwelling> pits = now.ToList();
            for (int pass = 42; pass < 50; pass++) Pass(band, map, pass);
            Assert.All(pits, p => Assert.Contains(p, DwellingUtility.DwellingsOn(map)));
            Assert.All(pits, p => Assert.False(p.beingDemolished));
        }

        [Fact]
        public void A_hut_whose_timber_is_in_reach_is_kept()
        {
            (Settlement band, CoreMap map) = TreelessBand(couples: 10);
            List<Dwelling> huts = HutsWaitingOnWood(band, map);
            for (int i = 0; i < 40; i++)
            {
                Thing logs = ThingMaker.MakeThing(Wood);
                logs.stackCount = 75;
                GenSpawn.Spawn(logs, new IntVec3(100 + i % 10, 0, 100 + i / 10), map);
            }

            Learn("PitDwellings");
            Assert.Equal(0, DwellingMaterials.GiveUpStalled(band, map));
            Pass(band, map, 40);
            Assert.All(huts, h => Assert.Contains(h, DwellingUtility.DwellingsOn(map)));
            Assert.All(huts, h => Assert.False(h.beingDemolished));
        }

        [Fact]
        public void A_hut_mostly_built_is_kept_though_its_last_logs_are_nowhere()
        {
            (Settlement band, CoreMap map) = TreelessBand(couples: 10);
            List<Dwelling> huts = HutsWaitingOnWood(band, map);
            foreach (Dwelling hut in huts) BuildWalls(map, hut, DwellingMaterials.MostlyBuiltWallShare);
            Assert.All(huts, h => Assert.True(DwellingMaterials.StillNeeded(map, h)[Wood] > 0));

            Learn("PitDwellings");
            Pass(band, map, 40);
            Assert.All(huts, h => Assert.Contains(h, DwellingUtility.DwellingsOn(map)));
            Assert.All(huts, h => Assert.False(h.beingDemolished));
        }

        [Fact]
        public void A_hut_with_one_wall_up_is_still_given_up()
        {
            (Settlement band, CoreMap map) = TreelessBand(couples: 10);
            List<Dwelling> huts = HutsWaitingOnWood(band, map);
            Pawn builder = NewHuman("Builder");
            Dwelling first = huts[0];
            IntVec3 wallCell = first.Parts.First(p => p.Kind == DwellingPartKind.Wall).Cell;
            map.thingGrid.ThingsListAt(wallCell).OfType<Blueprint>().Single().ReplaceWithFrame().CompleteConstruction(builder);

            Learn("PitDwellings");
            uint draws = Rand.Current.Iterations;
            Assert.Equal(huts.Count, DwellingMaterials.GiveUpStalled(band, map));
            Assert.Equal(draws, Rand.Current.Iterations);
            Assert.True(first.beingDemolished);

            // The standing wall is taken down for its timber, not left where the hut was.
            Pass(band, map, 40);
            Thing wall = map.edificeGrid[wallCell]!;
            Assert.NotNull(map.designationManager.DesignationOn(wall, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct));
        }

        /// <summary>A given-up hut comes back from a save still coming down, and is not planned again.</summary>
        [Fact]
        public void A_given_up_hut_round_trips_through_Scribe_still_coming_down()
        {
            (Settlement band, CoreMap map) = TreelessBand(couples: 10);
            List<Dwelling> huts = HutsWaitingOnWood(band, map);
            Learn("PitDwellings");
            DwellingMaterials.GiveUpStalled(band, map);
            Dwelling hut = huts[0];

            string xml = Scribe.SaveToString(hut, "dwelling");
            Dwelling back = Scribe.Load<Dwelling>(xml, "dwelling", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Assert.True(back.beingDemolished);
            Assert.Equal(global::SimWorld.Building.Building.UnknownBuiltTick, back.completedTick);
            Assert.Same(hut.def, back.def);
            Assert.Equal(hut.footprint.minX, back.footprint.minX);
            Assert.Equal(hut.id, back.id);

            List<Dwelling> records = map.settlementCompound!.dwellings;
            records[records.IndexOf(hut)] = back;
            Pass(band, map, 40);
            Assert.DoesNotContain(back, DwellingUtility.DwellingsOn(map));
            Assert.DoesNotContain(DwellingUtility.DwellingsOn(map), d => d.def.defName == "House_Paleo");
        }

        /// <summary>Before any plan is known, a treeless town is pointed at the pit house, which it could dig, rather
        /// than the windbreak hut, whose research is no dearer and whose walls would wait on logs; a wooded one is
        /// pointed as before.</summary>
        [Fact]
        public void The_stall_names_the_plan_the_town_could_raise_with_what_it_has()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "huts", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "Huts", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(99), "Bramblemarsh");
            CoreMap map = town.EnterMap(world);
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Plant)
                .Where(p => p.def.plant?.IsTree == true).Concat(map.listerThings.ThingsOfDef(Wood)).ToList()) t.Destroy();
            town.SetStoreCount(Wood, 0);

            DwellingDef hut = ShelterKit.Rung("House_Paleo"), pit = ShelterKit.Rung("House_Meso");
            var plans = new List<DwellingDef> { hut, pit };
            Assert.Equal(new[] { pit }, DwellingMaterials.LeastShort(plans, new[] { town }));

            var housed = new EraCondition_Housed { share = 0.5f };
            IReadOnlyList<ResearchProjectDef> route = EraConditionBlockers.ResearchWaitedOn(housed, EraConditionContext.Now());
            Assert.NotEmpty(route);
            Assert.Equal("PitDwellings", route[0].defName);

            // With timber to spare in the ledger, both plans can be raised, and the cheapest route is named as before.
            town.SetStoreCount(Wood, 100000);
            Assert.Equal(plans, DwellingMaterials.LeastShort(plans, new[] { town }));
        }
    }
}
