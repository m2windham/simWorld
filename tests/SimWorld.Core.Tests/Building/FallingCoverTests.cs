using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Crafting;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// In an earthquake a grown-up within reach of a baby covers it, and what falls on the baby falls on them
    /// (<see cref="FallingCover"/>, backlog 94). The Dec 18 round-6 playtest lost 14 babies to quakes and almost nobody
    /// else; real quakes spare infants, because the nearest adult throws themselves over the child.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FallingCoverTests : ContentTestBase
    {
        public FallingCoverTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
            NameUseChecker.Clear();
        }

        private static RoofDef Roof => SimWorld.Map.RoofDefOf.RoofConstructed;

        private static Faction NewFaction()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Band", "F_Band");
            Find.FactionManager.Add(f);
            return f;
        }

        private Pawn Adult(CoreMap map, Faction f, IntVec3 cell, string name)
        {
            Pawn p = NewHuman(name);
            p.faction = f;
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Pawn Baby(CoreMap map, Faction f, IntVec3 cell, Pawn? parent = null)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: f);
            baby.faction = f;
            if (parent != null) baby.relations.SetParents(parent.thingIDNumber, Pawn_RelationsTracker.None);
            GenSpawn.Spawn(baby, cell, map);
            Find.TickManager.DoSingleTick();
            Assert.True(KeptCloseUtility.IsWard(baby));
            return baby;
        }

        private static bool Hurt(Pawn p) => p.Dead || p.health.hediffSet.hediffs.Any(h => h is Hediff_Injury || h is Hediff_MissingPart);

        private static void DropRoofOn(CoreMap map, IntVec3 cell)
        {
            // Rock beside it holds the roof up until it is dropped (natural rock is no structure the quake knows).
            IntVec3 holder = cell + new IntVec3(0, 0, -1);
            if (map.edificeGrid[holder] == null) GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Sandstone")), holder, map);
            map.roofGrid.SetRoof(cell, Roof);
            Assert.True(map.roofGrid.Roofed(cell));
            RoofCollapserImmediate.DropRoofInCells(cell, map);
        }

        [Fact]
        public void A_parent_beside_a_baby_takes_the_roof_that_falls_on_it_in_a_quake()
        {
            var map = new CoreMap(14, 14, TerrainDefOf.Soil);
            Faction f = NewFaction();
            Pawn parent = Adult(map, f, new IntVec3(6, 0, 5), "Parent");
            Pawn baby = Baby(map, f, new IntVec3(5, 0, 5), parent);

            using (FallingCover.During(map, new[] { baby, parent }))
            {
                Assert.Same(parent, FallingCover.Takes(baby));
                DropRoofOn(map, baby.Position);
            }

            Assert.False(Hurt(baby));
            Assert.True(Hurt(parent));
            // Outside the shake nobody is covered.
            Assert.Same(baby, FallingCover.Takes(baby));
        }

        [Fact]
        public void A_baby_with_nobody_in_reach_is_still_struck()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Faction f = NewFaction();
            Pawn far = Adult(map, f, new IntVec3(15, 0, 15), "Far");
            Pawn baby = Baby(map, f, new IntVec3(3, 0, 3));

            using (FallingCover.During(map, new[] { baby, far }))
            {
                Assert.Same(baby, FallingCover.Takes(baby));
                DropRoofOn(map, baby.Position);
            }

            Assert.True(Hurt(baby));
            Assert.False(Hurt(far));
        }

        [Fact]
        public void One_grown_up_covers_one_child_and_kin_come_first()
        {
            var map = new CoreMap(14, 14, TerrainDefOf.Soil);
            Faction f = NewFaction();
            Pawn neighbour = Adult(map, f, new IntVec3(5, 0, 6), "Neighbour");
            Pawn mother = Adult(map, f, new IntVec3(7, 0, 5), "Mother");
            Pawn first = Baby(map, f, new IntVec3(5, 0, 5));
            Pawn second = Baby(map, f, new IntVec3(6, 0, 5), mother);
            Pawn third = Baby(map, f, new IntVec3(6, 0, 6));

            using (FallingCover.During(map, new[] { first, second, third, neighbour, mother }))
            {
                // The mother goes to her own child though the neighbour is as close; the neighbour takes the first;
                // nobody is left for the third.
                Assert.Same(mother, FallingCover.Takes(second));
                Assert.Same(neighbour, FallingCover.Takes(first));
                Assert.Same(third, FallingCover.Takes(third));
            }
        }

        [Fact]
        public void A_keeper_across_a_closed_room_reaches_the_cot()
        {
            var map = new CoreMap(16, 16, TerrainDefOf.Soil);
            Faction f = NewFaction();
            ThingDef wall = DefDatabase<ThingDef>.GetNamed("Wall");
            var room = new CellRect(2, 2, 8, 5);
            foreach (IntVec3 c in room.ExpandedBy(1).EdgeCells) GenSpawn.Spawn(ThingMaker.MakeThing(wall, GenStuff.DefaultStuffFor(wall)), c, map);
            foreach (IntVec3 c in room.ExpandedBy(1).Cells) map.roofGrid.SetRoof(c, Roof);
            map.roomTracker.RoomTrackerTick();
            Pawn parent = Adult(map, f, new IntVec3(9, 0, 6), "Parent");
            Pawn baby = Baby(map, f, new IntVec3(2, 0, 2));
            Assert.Same(map.roomTracker.RoomAt(parent.Position), map.roomTracker.RoomAt(baby.Position));

            using (FallingCover.During(map, new[] { baby, parent }))
            {
                Assert.Same(parent, FallingCover.Takes(baby));
            }
        }

        /// <summary>Through the whole quake: a roof whose only holder falls comes down on a cot with the parent's bed
        /// beside it; the baby is spared and the parent hurt.</summary>
        [Fact]
        public void In_a_quake_the_falling_roof_strikes_the_parent_not_the_baby()
        {
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Faction f = NewFaction();
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Quaketown", 0);
            var cot = new IntVec3(10, 0, 10);
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Wall")), cot + new IntVec3(-1, 0, 0), map);
            foreach (IntVec3 c in new CellRect(cot.x - 1, cot.z - 1, 4, 4).Cells) map.roofGrid.SetRoof(c, Roof);
            Pawn parent = Adult(map, f, cot + new IntVec3(1, 0, 0), "Parent");
            Pawn baby = Baby(map, f, cot, parent);
            settlement.AddCitizen(parent);
            settlement.AddCitizen(baby);

            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { settlement });
            target.Map = map;
            Find.God.Attention.Focus(settlement);
            Assert.True(DefDatabase<IncidentDef>.GetNamed("Earthquake").Worker.TryExecute(new IncidentParms { target = target }));

            Assert.True(wall.Destroyed, "the fixture must bring the wall down, or this proves nothing");
            Assert.False(map.roofGrid.Roofed(cot), "a roof with nothing left holding it must fall");
            Assert.False(Hurt(baby));
            Assert.True(Hurt(parent));
        }
    }
}
