using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Farming
{
    /// <summary>
    /// Irrigation (<see cref="IrrigationWorks"/>): once the research is known, a town short of ground digs channels out
    /// from open water, sand beside a channel that carries water becomes ground the fields can be sown in, a year's silt
    /// left two years stops the water and the ground dries back. Pinned as behaviour (beside or away from a channel,
    /// before or after the research, cleared or not), never as the tuning figures.
    /// </summary>
    public class IrrigationTests : ContentTestBase
    {
        public IrrigationTests(CoreContentFixture content) : base(content)
        {
        }

        private const int Size = 60;

        private static ThingDef Channel => IrrigationDefOf.IrrigationChannel;

        private static readonly IntVec3 East = new IntVec3(1, 0, 0);

        private static readonly IntVec3 North = new IntVec3(0, 0, 1);

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        /// <summary>The oasis: a pond of shallow water at x 5..10, z 25..34.</summary>
        private static readonly CellRect Pond = new CellRect(5, 25, 6, 10);

        /// <summary>The only soil, already all under the food field: x 40..45, z 40..45.</summary>
        private static readonly CellRect Patch = new CellRect(40, 40, 6, 6);

        /// <summary>A sand map with a pond and one small patch of soil the food field already holds.</summary>
        private static CoreMap Desert(out Zone_Growing field)
        {
            var map = new CoreMap(Size, Size, TerrainDefOf.Sand);
            foreach (IntVec3 c in Pond.Cells) map.terrainGrid.SetTerrain(c, TerrainDefOf.WaterShallow);
            foreach (IntVec3 c in Patch.Cells) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
            field = new Zone_Growing { label = FarmingInitiative.FieldLabel, plantDefToGrow = Def("Plant_Rice") };
            map.zoneManager.RegisterZone(field);
            foreach (IntVec3 c in Patch.Cells) map.zoneManager.AddCell(field, c);
            return map;
        }

        private static Settlement Town(CoreMap map, int citizens)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Oasis", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = new Pawn(Human, "Farmer" + i);
                settlement.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(30 + i, 0, 30), map);
            }
            return settlement;
        }

        private static void LearnIrrigation() => Find.ResearchManager.FinishProject(IrrigationDefOf.Irrigation);

        private static Thing DigChannel(CoreMap map, IntVec3 cell) => GenSpawn.Spawn(ThingMaker.MakeThing(Channel), cell, map);

        private static List<Thing> Planned(CoreMap map) => IrrigationWorks.PlannedChannels(map).ToList();

        // ---- content ----

        [Fact]
        public void Irrigated_ground_lies_between_sand_and_soil_and_takes_the_crops_sand_will_not()
        {
            TerrainDef irrigated = IrrigationDefOf.IrrigatedSand;
            Assert.Same(TerrainDefOf.Sand, irrigated.underTerrain);
            Assert.True(TerrainDefOf.Sand.fertility < irrigated.fertility);
            Assert.True(irrigated.fertility < TerrainDefOf.Soil.fertility);
            foreach (string crop in new[] { "Plant_Rice", "Plant_Potato" })
            {
                float min = Def(crop).plant!.sowMinFertility;
                Assert.True(TerrainDefOf.Sand.fertility < min, crop + " grows in dry sand already");
                Assert.True(irrigated.fertility >= min, crop + " cannot be sown in irrigated ground");
            }
        }

        [Fact]
        public void A_channel_costs_labour_and_no_material_and_waits_on_the_research()
        {
            Assert.True(Channel.costList == null || Channel.costList.Count == 0);
            Assert.True(Channel.GetStatValueAbstract(StatDefOf.WorkToBuild) > Def("Wall").GetStatValueAbstract(StatDefOf.WorkToBuild),
                "digging a ditch is less work than raising a wall");
            Assert.Contains(IrrigationDefOf.Irrigation, Channel.researchPrerequisites!);
        }

        // ---- the water ----

        [Fact]
        public void Sand_beside_a_channel_that_reaches_water_becomes_sowable_and_sand_away_from_it_does_not()
        {
            CoreMap map = Desert(out _);
            Settlement town = Town(map, 4);
            var mouth = new IntVec3(Pond.maxX + 1, 0, 30); // beside the pond
            DigChannel(map, mouth);
            DigChannel(map, mouth + East);

            (int irrigated, int dried) = IrrigationWorks.Water(map, town);

            Assert.True(irrigated > 0);
            Assert.Equal(0, dried);
            ThingDef rice = Def("Plant_Rice");
            IntVec3 beside = mouth + East + North * 2;
            Assert.Same(IrrigationDefOf.IrrigatedSand, map.terrainGrid.TerrainAt(beside));
            Assert.True(FarmingInitiative.CanSowIn(map, beside, rice));
            IntVec3 far = mouth + East * 15;
            Assert.Same(TerrainDefOf.Sand, map.terrainGrid.TerrainAt(far));
            Assert.False(FarmingInitiative.CanSowIn(map, far, rice));
            // The channel's own cell stays a ditch, not a field.
            Assert.Same(TerrainDefOf.Sand, map.terrainGrid.TerrainAt(mouth));
        }

        [Fact]
        public void A_channel_that_does_not_reach_open_water_carries_none()
        {
            CoreMap map = Desert(out _);
            Settlement town = Town(map, 4);
            DigChannel(map, new IntVec3(25, 0, 10));
            DigChannel(map, new IntVec3(26, 0, 10));

            Assert.Equal((0, 0), IrrigationWorks.Water(map, town));
            Assert.Same(TerrainDefOf.Sand, map.terrainGrid.TerrainAt(new IntVec3(25, 0, 12)));
        }

        [Fact]
        public void Water_runs_no_further_than_the_run_limit()
        {
            CoreMap map = Desert(out _);
            var cells = new HashSet<int>();
            int length = IrrigationTuning.MaxRun + 6;
            for (int i = 0; i < length; i++)
            {
                IntVec3 c = new IntVec3(Pond.maxX + 1 + i, 0, 28);
                if (c.x >= Size) break;
                cells.Add(map.cellIndices.CellToIndex(c));
            }
            Dictionary<int, int> runs = IrrigationWorks.RunsFromWater(map, cells);
            Assert.True(runs.Count > 0);
            Assert.True(runs.Values.Max() <= IrrigationTuning.MaxRun);
            Assert.True(runs.Count < cells.Count || cells.Count <= IrrigationTuning.MaxRun);
        }

        [Fact]
        public void A_channel_left_two_years_uncleared_stops_carrying_water_and_its_ground_dries_out_of_the_field()
        {
            CoreMap map = Desert(out Zone_Growing field);
            Settlement town = Town(map, 4);
            var mouth = new IntVec3(Pond.maxX + 1, 0, 30);
            Thing channel = DigChannel(map, mouth);
            IrrigationWorks.Water(map, town);
            IntVec3 beside = mouth + East * 2;
            Assert.Same(IrrigationDefOf.IrrigatedSand, map.terrainGrid.TerrainAt(beside));
            map.zoneManager.AddCell(field, beside);

            IrrigationWorks.SiltUp(map);
            Assert.True(IrrigationWorks.IsClear(channel), "one year's silt stopped the water");
            Assert.Equal(0, IrrigationWorks.Water(map, town).dried);

            IrrigationWorks.SiltUp(map);
            Assert.False(IrrigationWorks.IsClear(channel), "two years' silt left the water running");
            Assert.False(channel.Destroyed);
            (int _, int dried) = IrrigationWorks.Water(map, town);

            Assert.True(dried > 0);
            Assert.Same(TerrainDefOf.Sand, map.terrainGrid.TerrainAt(beside));
            Assert.Null(map.zoneManager.ZoneAt(beside));
            Letter letter = Find.LetterStack.LettersListForReading.Last();
            Assert.Contains("dried back to sand", letter.text);
            Assert.Contains("choked with silt", letter.text);

            // Cleared, it carries water again.
            channel.HitPoints = channel.MaxHitPoints;
            Assert.True(IrrigationWorks.Water(map, town).irrigated > 0);
            Assert.Same(IrrigationDefOf.IrrigatedSand, map.terrainGrid.TerrainAt(beside));
        }

        [Fact]
        public void A_builder_clears_a_silted_channel_by_the_ordinary_repair_work()
        {
            CoreMap map = Desert(out _);
            var mouth = new IntVec3(Pond.maxX + 1, 0, 30);
            Thing channel = DigChannel(map, mouth);
            foreach (IntVec3 c in CellRect.CenteredOn(mouth, 3).ClipInsideMap(map).Cells) map.areaManager.Home[c] = true;
            IrrigationWorks.SiltUp(map);
            IrrigationWorks.SiltUp(map);
            Assert.False(IrrigationWorks.IsClear(channel));
            Pawn builder = NewHuman("Builder");
            builder.skills!.GetSkill(SkillDefOf.Construction)!.Level = 10;
            GenSpawn.Spawn(builder, mouth + East * 3, map);

            RunTicks(3000, builder);

            Assert.True(IrrigationWorks.IsClear(channel), "nobody cleared the channel");
        }

        [Fact]
        public void The_first_water_on_a_towns_ground_is_told_in_a_letter()
        {
            CoreMap map = Desert(out _);
            Settlement town = Town(map, 4);
            DigChannel(map, new IntVec3(Pond.maxX + 1, 0, 30));

            int made = IrrigationWorks.Water(map, town).irrigated;

            Letter letter = Find.LetterStack.LettersListForReading.Last();
            Assert.Contains("Water reaches the fields", letter.label);
            Assert.Contains(made + " cells", letter.text);
            // A second pass with nothing new says nothing more.
            int count = Find.LetterStack.LettersListForReading.Count;
            IrrigationWorks.Water(map, town);
            Assert.Equal(count, Find.LetterStack.LettersListForReading.Count);
        }

        // ---- the plan ----

        [Fact]
        public void Nothing_is_dug_before_the_research_is_known()
        {
            CoreMap map = Desert(out Zone_Growing field);
            Settlement town = Town(map, 6);
            int wanted = field.CellCount * 4;
            Assert.True(IrrigationWorks.GroundShortfall(map, wanted) > 0);

            Assert.Equal(0, IrrigationWorks.Run(map, town, wanted));
            Assert.Empty(Planned(map));
        }

        [Fact]
        public void A_town_short_of_ground_lays_out_channels_from_the_water_a_few_at_a_time()
        {
            CoreMap map = Desert(out Zone_Growing field);
            Settlement town = Town(map, 6);
            LearnIrrigation();
            int wanted = field.CellCount * 4;

            int placed = IrrigationWorks.Run(map, town, wanted);

            Assert.InRange(placed, 1, IrrigationWorks.ChannelsUnderwayAllowed(6));
            List<Thing> planned = Planned(map);
            Assert.Equal(placed, planned.Count);
            Assert.Contains(planned, t => IrrigationWorks.BesideWater(map, t.Position));
            // Every channel joins the water through the others.
            var cells = new HashSet<int>(planned.Select(t => map.cellIndices.CellToIndex(t.Position)));
            Assert.Equal(cells.Count, IrrigationWorks.RunsFromWater(map, cells).Count);
            // While those are being dug, no more are laid out.
            Assert.Equal(0, IrrigationWorks.Run(map, town, wanted));
        }

        [Fact]
        public void A_town_with_ground_to_spare_digs_nothing()
        {
            CoreMap map = Desert(out Zone_Growing field);
            Settlement town = Town(map, 6);
            LearnIrrigation();

            Assert.Equal(0, IrrigationWorks.Run(map, town, field.CellCount));
            Assert.Empty(Planned(map));
        }

        [Fact]
        public void A_map_with_no_open_water_digs_nothing()
        {
            var map = new CoreMap(Size, Size, TerrainDefOf.Sand);
            foreach (IntVec3 c in Patch.Cells) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
            var field = new Zone_Growing { label = FarmingInitiative.FieldLabel, plantDefToGrow = Def("Plant_Rice") };
            map.zoneManager.RegisterZone(field);
            foreach (IntVec3 c in Patch.Cells) map.zoneManager.AddCell(field, c);
            Settlement town = Town(map, 6);
            LearnIrrigation();

            Assert.Equal(0, IrrigationWorks.Run(map, town, field.CellCount * 4));
        }

        [Fact]
        public void Builders_dig_the_planned_channels_and_the_field_spreads_onto_the_ground_they_water()
        {
            CoreMap map = Desert(out Zone_Growing field);
            Settlement town = Town(map, 3);
            LearnIrrigation();
            foreach (Pawn p in town.Citizens) p.skills!.GetSkill(SkillDefOf.Construction)!.Level = 12;
            int wanted = field.CellCount * 4;
            int placed = IrrigationWorks.Run(map, town, wanted);
            Assert.True(placed > 0);

            RunTicks(12000, town.Citizens.ToArray());

            Assert.True(map.listerThings.ThingsOfDef(Channel).Count > 0, "no channel was dug");
            Assert.True(IrrigationWorks.Water(map, town).irrigated > 0);
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label.Contains("Water reaches the fields"));
            ThingDef rice = Def("Plant_Rice");
            int sowable = FarmingInitiative.SowableGround(map, rice).Count(i => FarmingInitiative.CanSowIn(map, map.cellIndices.IndexToCell(i), rice));
            Assert.True(sowable > 0, "the watered ground cannot be sown");
            Assert.True(IrrigationWorks.GroundShortfall(map, wanted) < wanted - field.CellCount);
        }

        // ---- saved ----

        [Fact]
        public void Channels_their_silt_and_the_irrigated_ground_round_trip_through_scribe()
        {
            CoreMap map = Desert(out _);
            Settlement town = Town(map, 2);
            var mouth = new IntVec3(Pond.maxX + 1, 0, 30);
            Thing channel = DigChannel(map, mouth);
            IrrigationWorks.Water(map, town);
            IrrigationWorks.SiltUp(map);
            int hp = channel.HitPoints;
            IntVec3 beside = mouth + East * 2;
            var before = IrrigationWorks.Census(map);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Thing back = Assert.Single(loaded.listerThings.ThingsOfDef(Channel));
            Assert.Equal(hp, back.HitPoints);
            Assert.Same(IrrigationDefOf.IrrigatedSand, loaded.terrainGrid.TerrainAt(beside));
            Assert.Equal(before, IrrigationWorks.Census(loaded));
            // The loaded channel still carries water: a pass dries nothing.
            Assert.Equal(0, IrrigationWorks.Water(loaded, null).dried);
        }
    }
}
