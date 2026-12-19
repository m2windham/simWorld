using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CorpseThing = SimWorld.Things.Corpse;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Burial made real (status item building.graves.open): a grave is dug for one named person, a citizen carries
    /// that body to it, lays it in and fills the earth back (<see cref="JobDriver_BuryCorpse"/>), and the view says
    /// whose grave it is and whether it is filled. Strangers' dead go to a common pit, or in the ages that burned
    /// their dead to a pyre a citizen lights (<see cref="Building_Pyre"/>). Asserted as behaviour: a body ends where
    /// it should, after work, and not before; never the literal hour.
    /// </summary>
    public class BurialTests : ContentTestBase
    {
        public BurialTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            Ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Theirs = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Theirs", "F_Theirs");
        }

        private Faction Ours { get; }

        private Faction Theirs { get; }

        private static CoreMap NewMap() => new CoreMap(60, 60, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 15f };

        private Settlement Town() => new Settlement(WorldObjectDefOf.Settlement, 0, Ours, "Ashford", 0);

        private static Building_Grave NewGrave(CoreMap map, IntVec3 cell)
        {
            var grave = (Building_Grave)ThingMaker.MakeThing(GraveDefOf.Grave);
            GenSpawn.Spawn(grave, cell, map);
            return grave;
        }

        private static Building_Pyre NewPyre(CoreMap map, IntVec3 cell)
        {
            var pyre = (Building_Pyre)ThingMaker.MakeThing(PyreDefOf.FuneralPyre);
            GenSpawn.Spawn(pyre, cell, map);
            return pyre;
        }

        private static CorpseThing Dead(CoreMap map, IntVec3 cell, Faction? faction, string name)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            GenSpawn.Spawn(p, cell, map);
            p.health.Kill(null, null);
            Assert.NotNull(p.corpse);
            return p.corpse!;
        }

        private Pawn Citizen(CoreMap map, IntVec3 cell, string name = "Digger")
        {
            Pawn p = NewHuman(name);
            p.faction = Ours;
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        // ---- a grave dug for one named person ----

        [Fact]
        public void A_finished_grave_is_set_aside_for_the_longest_dead_and_refuses_anyone_else()
        {
            CoreMap map = NewMap();
            Building_Grave grave = NewGrave(map, new IntVec3(10, 0, 10));
            CorpseThing first = Dead(map, new IntVec3(30, 0, 30), Ours, "Ada");
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 100);
            CorpseThing second = Dead(map, new IntVec3(32, 0, 30), Ours, "Bram");
            Assert.True(first.timeOfDeath < second.timeOfDeath);

            GraveyardInitiative.Run(Town(), map, StrangersRite.Pit);

            Assert.True(grave.IsAssigned);
            Assert.Equal(first.InnerPawn!.thingIDNumber, grave.AssignedPawnId);
            Assert.Equal("grave dug for Ada", grave.Label);
            Assert.True(grave.Accepts(first));
            Assert.False(grave.Accepts(second), "A grave dug for Ada is not Bram's.");
            Assert.True(grave.AcceptsAnyoneLike(second), "It is still a grave the settlement's own can have.");
        }

        [Fact]
        public void A_grave_dug_for_someone_whose_body_is_gone_is_freed_for_the_next()
        {
            CoreMap map = NewMap();
            Building_Grave grave = NewGrave(map, new IntVec3(10, 0, 10));
            CorpseThing ada = Dead(map, new IntVec3(30, 0, 30), Ours, "Ada");
            GraveyardInitiative.Run(Town(), map, StrangersRite.Pit);
            Assert.Equal("Ada", grave.AssignedName);

            ada.Destroy();
            CorpseThing bram = Dead(map, new IntVec3(32, 0, 30), Ours, "Bram");
            GraveyardInitiative.Run(Town(), map, StrangersRite.Pit);

            Assert.Equal(bram.InnerPawn!.thingIDNumber, grave.AssignedPawnId);
            Assert.True(grave.Accepts(bram));
        }

        [Fact]
        public void Graves_dug_for_the_dead_lying_here_count_as_graves_and_are_not_dug_twice()
        {
            CoreMap map = NewMap();
            NewGrave(map, new IntVec3(10, 0, 10));
            Dead(map, new IntVec3(30, 0, 30), Ours, "Ada");
            Dead(map, new IntVec3(32, 0, 30), Ours, "Bram");

            GraveyardInitiative.Run(Town(), map, StrangersRite.Pit);

            int planned = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint)
                .Count(t => t is Blueprint bp && ReferenceEquals(bp.EntityToBuild, GraveDefOf.Grave));
            Assert.Equal(1, planned);
        }

        // ---- the burial itself ----

        [Fact]
        public void A_citizen_carries_the_body_in_and_fills_the_grave_after_a_while_not_at_once()
        {
            CoreMap map = NewMap();
            Building_Grave grave = NewGrave(map, new IntVec3(20, 0, 20));
            CorpseThing ada = Dead(map, new IntVec3(24, 0, 20), Ours, "Ada");
            GraveyardInitiative.Run(Town(), map, StrangersRite.Pit);
            Pawn digger = Citizen(map, new IntVec3(22, 0, 22));

            Job? job = new WorkGiver_HaulCorpses().JobOnThing(digger, ada);
            Assert.NotNull(job);
            Assert.Same(BurialJobDefOf.BuryCorpse, job!.def);
            digger.jobs!.StartJob(job);

            for (int i = 0; i < 600 && !grave.HasCorpse; i++) RunTicks(1, digger);
            Assert.True(grave.HasCorpse, "The body is laid in.");
            Assert.False(grave.IsFilled, "Laid in is not yet buried: the earth goes back after.");
            Assert.Equal("grave of Ada", grave.Label);

            for (int i = 0; i < BurialTuning.FillGraveTicks * 2 && !grave.IsFilled; i++) RunTicks(1, digger);
            Assert.True(grave.IsFilled);
            Assert.True(grave.BuriedTick >= 0);

            RestingPlaces view = MapViewSnapshot.CaptureRestingPlaces(map);
            GraveView g = view.GraveById(grave.thingIDNumber)!;
            Assert.NotNull(g);
            Assert.Equal("Ada", g.PersonName);
            Assert.Equal(ada.InnerPawn!.thingIDNumber, g.PersonId);
            Assert.True(g.IsOccupied);
            Assert.True(g.IsFilled);
            Assert.NotNull(g.BuriedDay);
            Assert.Equal("grave of Ada", g.Label);
            Assert.Equal("Grave", g.DefName);
        }

        [Fact]
        public void A_grave_left_open_is_finished_by_somebody_else()
        {
            CoreMap map = NewMap();
            Building_Grave grave = NewGrave(map, new IntVec3(20, 0, 20));
            CorpseThing ada = Dead(map, new IntVec3(24, 0, 20), Ours, "Ada");
            Assert.True(grave.TryAcceptThing(ada));
            Assert.False(grave.IsFilled);
            Pawn digger = Citizen(map, new IntVec3(22, 0, 22));
            var giver = (WorkGiver_FillGrave)DefDatabase<WorkGiverDef>.GetNamed("FillGraves").Worker;

            Assert.True(giver.HasJobOnThing(digger, grave));
            digger.jobs!.StartJob(giver.JobOnThing(digger, grave)!);
            for (int i = 0; i < BurialTuning.FillGraveTicks * 3 && !grave.IsFilled; i++) RunTicks(1, digger);

            Assert.True(grave.IsFilled);
            Assert.False(giver.HasJobOnThing(digger, grave), "A filled grave is no more work.");
        }

        [Fact]
        public void A_grave_round_trips_whose_it_is_and_whether_it_is_filled_and_an_old_save_loads_filled()
        {
            CoreMap map = NewMap();
            Building_Grave dugFor = NewGrave(map, new IntVec3(10, 0, 10));
            Pawn living = NewHuman("Cora");
            Assert.True(dugFor.AssignTo(living));
            // Factionless bodies (a faction is saved elsewhere than this map), so the graves are set to take strangers.
            Building_Grave open = NewGrave(map, new IntVec3(14, 0, 10));
            open.GetStoreSettings().disallowedSpecialFilters.Remove(SpecialThingFilter.CorpsesStranger);
            Assert.True(open.TryAcceptThing(Dead(map, new IntVec3(30, 0, 30), null, "Open")));
            Building_Grave filled = NewGrave(map, new IntVec3(18, 0, 10));
            filled.GetStoreSettings().disallowedSpecialFilters.Remove(SpecialThingFilter.CorpsesStranger);
            Assert.True(filled.TryAcceptThing(Dead(map, new IntVec3(32, 0, 30), null, "Filled")));
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 3 * GenDate.TicksPerDay);
            Assert.True(filled.FillIn());
            int buried = filled.BuriedTick;

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            List<Building_Grave> graves = loaded.listerThings.ThingsOfDef(GraveDefOf.Grave).Cast<Building_Grave>().ToList();

            Building_Grave a = graves.Single(g => g.Position == new IntVec3(10, 0, 10));
            Assert.Equal(living.thingIDNumber, a.AssignedPawnId);
            Assert.Equal("grave dug for Cora", a.Label);
            Building_Grave b = graves.Single(g => g.Position == new IntVec3(14, 0, 10));
            Assert.True(b.HasCorpse);
            Assert.False(b.IsFilled);
            Building_Grave c = graves.Single(g => g.Position == new IntVec3(18, 0, 10));
            Assert.True(c.IsFilled);
            Assert.Equal(buried, c.BuriedTick);

            // A save from before graves were filled by hand: a body in, no word on filling. It was buried.
            string old = xml.Replace("<filled>False</filled>", "").Replace("<filled>false</filled>", "");
            CoreMap fromOld = Scribe.Load<CoreMap>(old, "map", out errors);
            Assert.Empty(errors);
            Assert.All(fromOld.listerThings.ThingsOfDef(GraveDefOf.Grave).Cast<Building_Grave>().Where(g => g.HasCorpse),
                g => Assert.True(g.IsFilled));
        }

        // ---- strangers: the age's rite ----

        [Fact]
        public void The_cremating_ages_burn_strangers_and_the_others_bury_them_in_a_pit()
        {
            EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);
            Assert.Equal(StrangersRite.Pyre, GraveyardInitiative.RiteFor(Era("Bronze")));
            Assert.Equal(StrangersRite.Pyre, GraveyardInitiative.RiteFor(Era("Classical")));
            Assert.Equal(StrangersRite.Pit, GraveyardInitiative.RiteFor(Era("SticksAndStones")));
            Assert.Equal(StrangersRite.Pit, GraveyardInitiative.RiteFor(Era("Medieval")));
            Assert.Equal(StrangersRite.Pit, GraveyardInitiative.RiteFor(Era("Industrial")));
            Assert.Equal(StrangersRite.Pit, GraveyardInitiative.RiteFor(null));
        }

        [Fact]
        public void In_a_cremating_age_a_pyre_is_planned_away_from_the_homes_and_the_pit_waits_for_it()
        {
            CoreMap map = NewMap();
            CorpseThing raider = Dead(map, new IntVec3(5, 0, 5), Theirs, "Raider");

            GraveyardInitiative.Run(Town(), map, StrangersRite.Pyre);

            Assert.True(GraveyardInitiative.PyreAwaitsBodies(map), "A pyre is planned for the stranger's body.");
            Blueprint plan = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Single(bp => ReferenceEquals(bp.EntityToBuild, PyreDefOf.FuneralPyre));
            Assert.NotNull(plan);
            Zone_Stockpile dump = GraveyardInitiative.DumpOf(map)!;
            Assert.NotNull(dump);
            Assert.Equal(GraveyardTuning.DumpLabel, dump.label);

            // A second pass plans no second pyre.
            GraveyardInitiative.Run(Town(), map, StrangersRite.Pyre);
            Assert.Single(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>(),
                bp => ReferenceEquals(bp.EntityToBuild, PyreDefOf.FuneralPyre));

            // A body laid in the pit is not shovelled over while the pyre is coming.
            CorpseThing inPit = Dead(map, dump.Cells[0], Theirs, "In the pit");
            Assert.False(WorkGiver_CoverDumpedBody.IsCoverable(inPit, map));
        }

        [Fact]
        public void In_an_age_of_pits_no_pyre_is_planned()
        {
            CoreMap map = NewMap();
            Dead(map, new IntVec3(5, 0, 5), Theirs, "Raider");
            GraveyardInitiative.Run(Town(), map, StrangersRite.Pit);
            Assert.False(GraveyardInitiative.PyreAwaitsBodies(map));
        }

        [Fact]
        public void A_pyre_takes_strangers_up_to_its_bound_and_never_the_settlements_own()
        {
            CoreMap map = NewMap();
            Building_Pyre pyre = NewPyre(map, new IntVec3(40, 0, 40));
            CorpseThing citizen = Dead(map, new IntVec3(10, 0, 10), Ours, "Ours");
            Assert.False(pyre.Accepts(citizen), "The settlement's own go to graves.");

            for (int i = 0; i < Building_Pyre.Capacity; i++)
            {
                CorpseThing raider = Dead(map, new IntVec3(10 + i, 0, 20), Theirs, "Raider " + i);
                Assert.True(pyre.Accepts(raider));
                Assert.True(pyre.TryAcceptThing(raider));
            }
            CorpseThing extra = Dead(map, new IntVec3(30, 0, 20), Theirs, "Extra");
            Assert.False(pyre.Accepts(extra), "A pyre has a bound.");
            Assert.True(pyre.ReadyToLight(), "A full pyre is ready.");
            Assert.True(pyre.GetStoreSettings().Priority > StoreUtility.StockpilePriority, "The pyre is wanted above the pit.");
        }

        [Fact]
        public void A_pyre_waits_for_more_dead_then_is_lit_by_hand_burns_a_while_and_is_gone()
        {
            CoreMap map = NewMap();
            Building_Pyre pyre = NewPyre(map, new IntVec3(40, 0, 40));
            CorpseThing first = Dead(map, new IntVec3(42, 0, 44), Theirs, "First");
            Assert.True(pyre.TryAcceptThing(first));
            CorpseThing waiting = Dead(map, new IntVec3(30, 0, 30), Theirs, "Waiting");
            Assert.False(pyre.ReadyToLight(), "Another body waits to be laid on it.");

            Assert.True(pyre.TryAcceptThing(waiting));
            Assert.True(pyre.ReadyToLight(), "Nobody else waits: light it.");

            Pawn lighter = Citizen(map, new IntVec3(38, 0, 38), "Lighter");
            var giver = (WorkGiver_LightPyre)DefDatabase<WorkGiverDef>.GetNamed("LightPyres").Worker;
            Assert.True(giver.HasJobOnThing(lighter, pyre));
            lighter.jobs!.StartJob(giver.JobOnThing(lighter, pyre)!);
            RunTicks(PyreTuning.LightTicks / 2, lighter);
            Assert.False(pyre.IsLit, "Kindling takes a while.");
            for (int i = 0; i < PyreTuning.LightTicks * 3 && !pyre.IsLit; i++) RunTicks(1, lighter);
            Assert.True(pyre.IsLit);
            Assert.False(pyre.Accepts(Dead(map, new IntVec3(20, 0, 20), Theirs, "Late")), "A burning pyre takes nobody.");

            RestingPlaces view = MapViewSnapshot.CaptureRestingPlaces(map);
            PyreView p = view.Pyres.Single();
            Assert.True(p.IsBurning);
            Assert.Equal(2, p.Bodies);

            pyre.TickRare();
            Assert.False(pyre.Destroyed, "It burns for hours.");
            Find.TickManager.DebugSetTicksGame(pyre.LitTick + PyreTuning.BurnTicks);
            pyre.TickRare();
            Assert.True(pyre.Destroyed);
            Assert.True(first.Destroyed);
            Assert.True(waiting.Destroyed);
        }

        [Fact]
        public void A_pyre_is_lit_after_half_a_day_even_if_bodies_still_lie_unclaimed()
        {
            CoreMap map = NewMap();
            Building_Pyre pyre = NewPyre(map, new IntVec3(40, 0, 40));
            Assert.True(pyre.TryAcceptThing(Dead(map, new IntVec3(42, 0, 44), Theirs, "First")));
            Dead(map, new IntVec3(30, 0, 30), Theirs, "Unclaimed");
            Assert.False(pyre.ReadyToLight());

            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + PyreTuning.LongestWaitTicks);
            Assert.True(pyre.ReadyToLight());
        }

        [Fact]
        public void A_pyre_round_trips_its_bodies_and_its_fire()
        {
            CoreMap map = NewMap();
            Building_Pyre pyre = NewPyre(map, new IntVec3(40, 0, 40));
            Assert.True(pyre.TryAcceptThing(Dead(map, new IntVec3(42, 0, 44), null, "Drifter")));
            Assert.True(pyre.TryAcceptThing(Dead(map, new IntVec3(43, 0, 44), null, "Wanderer")));
            Assert.True(pyre.Ignite());
            int lit = pyre.LitTick;

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            var back = (Building_Pyre)loaded.listerThings.ThingsOfDef(PyreDefOf.FuneralPyre).Single();
            Assert.Equal(2, back.BodyCount);
            Assert.True(back.IsLit);
            Assert.Equal(lit, back.LitTick);
            Assert.Same(back, back.GetStoreSettings().Owner);
        }

        // ---- the pit draws back from a growing town ----

        [Fact]
        public void A_bed_raised_near_the_pit_moves_the_pit_further_out()
        {
            CoreMap map = NewMap();
            Dead(map, new IntVec3(5, 0, 5), Theirs, "Raider");
            GraveyardInitiative.Run(Town(), map, StrangersRite.Pit);
            Zone_Stockpile dump = GraveyardInitiative.DumpOf(map)!;
            Assert.NotNull(dump);
            IntVec3 pitCell = dump.Cells.First(c => HaulAIUtility.ExistingStackAt(map, c) == null);

            // A house goes up beside it.
            GenSpawn.Spawn(ThingMaker.MakeThing(ConstructionThingDefOf.Bed), pitCell, map);

            GraveyardInitiative.DrawBackFromBeds(map, dump);

            Assert.Null(map.zoneManager.ZoneAt(pitCell));
            // What is left of the pit is out of reach of the new bed, or holds a body not yet covered.
            Assert.All(dump.Cells, c => Assert.True(
                System.Math.Max(System.Math.Abs(c.x - pitCell.x), System.Math.Abs(c.z - pitCell.z)) >= GraveyardTuning.DumpBedClearance
                || HaulAIUtility.ExistingStackAt(map, c) != null));
        }
    }
}
