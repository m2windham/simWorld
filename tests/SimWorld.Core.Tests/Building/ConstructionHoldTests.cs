using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// A building site says what is holding it (<see cref="ConstructionHold"/>, read through
    /// <see cref="MapViewSnapshot.WhyNotBuilt(CoreMap, int)"/>): nobody to build it, nothing to build it with,
    /// somebody in the way — or, when nothing is, who is on it now.
    ///
    /// <para/>Each test sets up exactly one cause and checks that the hold names that cause and no other, and
    /// that asking changed nothing about what happens next.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ConstructionHoldTests : ContentTestBase
    {
        public ConstructionHoldTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Find.FactionManager.Add(ours);
        }

        private readonly Faction ours;

        /// <summary>The hut's cost in content: what <see cref="Waiting_for_more_wood_than_there_is_says_how_much_there_is"/>
        /// is short of.</summary>
        private const int HutWood = 25;

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static CoreMap NewMap() => new CoreMap(14, 14, SimWorld.Map.TerrainDefOf.Soil);

        private static Blueprint SpawnBlueprint(CoreMap map, IntVec3 cell, string defName = "StorageHut")
        {
            var bp = (Blueprint)ThingMaker.MakeThing(Def("Blueprint_" + defName));
            GenSpawn.Spawn(bp, cell, map);
            return bp;
        }

        private Pawn SpawnBuilder(CoreMap map, string name = "Kel")
        {
            Pawn builder = NewHuman(name);
            builder.faction = ours;
            builder.skills!.GetSkill(SkillDefOf.Construction)!.Level = 20;
            GenSpawn.Spawn(builder, new IntVec3(1, 0, 1), map);
            return builder;
        }

        private static void SpawnWood(CoreMap map, int count)
        {
            Thing wood = ThingMaker.MakeThing(Def("WoodLog"));
            wood.stackCount = count;
            GenSpawn.Spawn(wood, new IntVec3(2, 0, 1), map);
        }

        [Fact]
        public void A_site_with_nobody_on_the_map_says_nobody_is_here_to_build_it()
        {
            CoreMap map = NewMap();
            Blueprint hut = SpawnBlueprint(map, new IntVec3(6, 0, 6));

            ConstructionHold hold = ConstructionHold.For(hut);
            Assert.Equal(ConstructionHoldKind.NobodyBuilds, hold.Kind);
            Assert.True(hold.IsHeld);
            Assert.Contains("Nobody", hold.Text);
        }

        [Fact]
        public void A_site_whose_only_builder_has_building_switched_off_says_so()
        {
            CoreMap map = NewMap();
            Blueprint hut = SpawnBlueprint(map, new IntVec3(6, 0, 6));
            Pawn kel = SpawnBuilder(map);
            SpawnWood(map, 60);
            kel.workSettings.SetPriority(WorkTypeDefOf.Construction, 0);

            ConstructionHold hold = ConstructionHold.For(hut);
            Assert.Equal(ConstructionHoldKind.NobodyBuilds, hold.Kind);
            Assert.Contains("switched on", hold.Text);
        }

        [Fact]
        public void A_site_with_no_wood_anywhere_names_the_wood_it_waits_for()
        {
            CoreMap map = NewMap();
            Blueprint hut = SpawnBlueprint(map, new IntVec3(6, 0, 6));
            SpawnBuilder(map);

            ConstructionHold hold = ConstructionHold.For(hut);
            Assert.Equal(ConstructionHoldKind.MaterialsMissing, hold.Kind);
            Assert.Contains(Def("WoodLog").label!, hold.Text);
            Assert.Contains("none", hold.Text);
        }

        [Fact]
        public void Waiting_for_more_wood_than_there_is_says_how_much_there_is()
        {
            CoreMap map = NewMap();
            Blueprint hut = SpawnBlueprint(map, new IntVec3(6, 0, 6));
            SpawnBuilder(map);
            SpawnWood(map, 3);

            ConstructionHold hold = ConstructionHold.For(hut);
            Assert.Equal(ConstructionHoldKind.MaterialsMissing, hold.Kind);
            Assert.Contains(HutWood.ToString(), hold.Text);
            Assert.Contains("only 3", hold.Text);
        }

        [Fact]
        public void A_person_lying_where_it_goes_is_named()
        {
            CoreMap map = NewMap();
            var cell = new IntVec3(6, 0, 6);
            Blueprint hut = SpawnBlueprint(map, cell);
            SpawnBuilder(map);
            SpawnWood(map, 60);
            Pawn lying = NewHuman("Ona");
            GenSpawn.Spawn(lying, cell, map);
            lying.health.ForceDowned = true;

            ConstructionHold hold = ConstructionHold.For(hut);
            Assert.Equal(ConstructionHoldKind.SomeoneInTheWay, hold.Kind);
            Assert.Contains(lying.Label, hold.Text);
        }

        [Fact]
        public void With_a_builder_and_the_wood_nothing_is_holding_it()
        {
            CoreMap map = NewMap();
            Blueprint hut = SpawnBlueprint(map, new IntVec3(6, 0, 6));
            SpawnBuilder(map);
            SpawnWood(map, 60);

            ConstructionHold hold = ConstructionHold.For(hut);
            Assert.Equal(ConstructionHoldKind.None, hold.Kind);
            Assert.False(hold.IsHeld);
        }

        /// <summary>Once somebody has taken it up, the hold says who, which is the most a player can be told.</summary>
        [Fact]
        public void A_site_somebody_is_working_on_names_them()
        {
            CoreMap map = NewMap();
            Blueprint hut = SpawnBlueprint(map, new IntVec3(6, 0, 6));
            Pawn kel = SpawnBuilder(map);
            SpawnWood(map, 60);

            bool sawThemOnIt = false;
            for (int t = 0; t < 2000 && !sawThemOnIt; t += 10)
            {
                RunTicks(10, kel);
                Thing? site = (Thing?)FirstSite(map);
                if (site == null) break;
                ConstructionHold hold = ConstructionHold.For(site);
                if (hold.Text.StartsWith(kel.Label))
                {
                    Assert.Equal(ConstructionHoldKind.None, hold.Kind);
                    sawThemOnIt = true;
                }
            }
            Assert.True(sawThemOnIt, "the builder never showed as working on the site");
        }

        /// <summary>Asking is free: it moves no random stream and changes nothing about what happens next.</summary>
        [Fact]
        public void Asking_why_draws_nothing_from_the_random_stream()
        {
            CoreMap map = NewMap();
            Blueprint hut = SpawnBlueprint(map, new IntVec3(6, 0, 6));
            SpawnBuilder(map);

            uint before = Rand.Current.Iterations;
            ConstructionHold.For(hut);
            Assert.Equal(before, Rand.Current.Iterations);
        }

        [Fact]
        public void The_map_view_answers_by_thing_id_and_says_when_nothing_is_there()
        {
            CoreMap map = NewMap();
            Blueprint hut = SpawnBlueprint(map, new IntVec3(6, 0, 6));

            ConstructionHoldView view = MapViewSnapshot.WhyNotBuilt(map, hut.thingIDNumber);
            Assert.True(view.Found);
            Assert.True(view.IsHeld);
            Assert.Equal(ConstructionHold.For(hut).Kind, view.Kind);
            Assert.Equal(ConstructionHold.For(hut).Text, view.Text);

            ConstructionHoldView missing = MapViewSnapshot.WhyNotBuilt(map, hut.thingIDNumber + 100000);
            Assert.False(missing.Found);
            Assert.False(missing.IsHeld);
            Assert.False(string.IsNullOrEmpty(missing.Text));
        }

        private static Thing? FirstSite(CoreMap map)
        {
            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            if (frames.Count > 0) return frames[0];
            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            return blueprints.Count > 0 ? blueprints[0] : null;
        }
    }
}
