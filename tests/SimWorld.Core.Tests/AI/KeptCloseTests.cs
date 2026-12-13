using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A small child kept warm against a clothed adult (<see cref="KeptCloseUtility"/>,
    /// <see cref="WorkGiver_KeepChildWarm"/>). In the hands-off run on seed 99 every cold snap killed babies and only
    /// babies: they wore nothing and lay alone in unheated beds while their robed parents lived. Pinned as
    /// behaviour: a held baby is as warm as the robe holding it, and no warmer; a naked keeper adds nothing; kin go
    /// first; a keeper with food to eat eats before settling down, and a hungry one with none still keeps the child; the keeping ends with the cold.
    /// </summary>
    [Collection("GlobalDefs")]
    public class KeptCloseTests : ContentTestBase
    {
        public KeptCloseTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap(float outdoor)
        {
            var map = new CoreMap(14, 14, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = outdoor };
            map.MapTick();
            return map;
        }

        private static Faction NewFaction()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Band", "F_Band");
            Find.FactionManager.Add(f);
            return f;
        }

        private static Pawn Adult(CoreMap map, Faction f, IntVec3 cell, bool robed, string name = "Keeper")
        {
            Pawn p = NewHuman(name);
            p.faction = f;
            if (robed)
            {
                ThingDef robe = DefDatabase<ThingDef>.GetNamed("Apparel_TribalRobe");
                p.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(robe, GenStuff.DefaultStuffFor(robe)));
            }
            p.needs.food!.CurLevel = p.needs.food.MaxLevel;
            p.needs.rest!.CurLevel = 1f;
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Pawn Baby(CoreMap map, Faction f, IntVec3 cell, Pawn? parent = null)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: f);
            baby.faction = f;
            if (parent != null) baby.relations.SetParents(parent.thingIDNumber, Pawn_RelationsTracker.None);
            GenSpawn.Spawn(baby, cell, map);
            Find.TickManager.DoSingleTick(); // the health tick reads the life stage and lays it down
            Assert.True(baby.Downed, "a newborn is downed by its life stage");
            Assert.True(KeptCloseUtility.IsWard(baby));
            return baby;
        }

        private static float Hypothermia(Pawn p) => p.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Hypothermia)?.Severity ?? 0f;

        private static WorkGiver_KeepChildWarm Giver() =>
            (WorkGiver_KeepChildWarm)DefDatabase<WorkGiverDef>.GetNamed("KeepChildWarm").Worker;

        /// <summary>Starts the keeping job and runs until the keeper is holding the child.</summary>
        private static void StartKeeping(Pawn keeper, Pawn baby)
        {
            Job? job = Giver().JobOnThing(keeper, baby);
            Assert.NotNull(job);
            keeper.jobs.StartJob(job!);
            for (int i = 0; i < 400 && !Holding(keeper); i++) RunTicks(1, keeper, baby);
            Assert.True(Holding(keeper), "the keeper never reached the child");
        }

        private static bool Holding(Pawn keeper) => keeper.jobs.curDriver is JobDriver_KeepChildWarm d && d.Holding;

        [Fact]
        public void The_keeping_job_and_its_emergency_giver_load_from_content()
        {
            Assert.Empty(Content.Result.Errors);
            Assert.NotNull(KeptCloseDefOf.KeepChildWarm);
            Assert.NotNull(KeptCloseDefOf.Insulation_Cold);
            WorkGiverDef def = DefDatabase<WorkGiverDef>.GetNamed("KeepChildWarm");
            Assert.True(def.emergency, "a sleeping parent must be woken for a freezing child");
            Assert.IsType<WorkGiver_KeepChildWarm>(def.Worker);
        }

        /// <summary>
        /// In a frost a robed adult shrugs off, a baby held against that adult takes no hypothermia, while a baby left
        /// alone in the same air does. The warmth is the robe: a naked keeper beside it changes nothing.
        /// </summary>
        [Fact]
        public void A_baby_held_by_a_robed_adult_is_spared_a_frost_and_one_held_by_a_naked_adult_is_not()
        {
            CoreMap map = NewMap(0f);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2), robed: true, "Mother");
            Pawn held = Baby(map, f, new IntVec3(6, 0, 6), mother);
            Pawn alone = Baby(map, f, new IntVec3(11, 0, 11));
            Pawn nakedFather = Adult(map, f, new IntVec3(2, 0, 11), robed: false, "Father");
            Pawn heldByNaked = Baby(map, f, new IntVec3(3, 0, 11), nakedFather);

            float air = TemperatureInjuryUtility.AmbientTemperature(held);
            Assert.True(air < TemperatureInjuryUtility.SafeTemperatureRange(held).min, "the frost does not harm a baby");
            Assert.True(air >= TemperatureInjuryUtility.SafeTemperatureRange(mother).min, "the frost harms the robed mother");

            StartKeeping(mother, held);
            Assert.True(KeptCloseUtility.WarmthFromKeeper(held) > 0f);

            // The naked father is not even offered the job: holding a child naked adds no warmth here.
            Assert.True(Giver().ShouldSkip(nakedFather));
            Assert.False(Giver().HasJobOnThing(nakedFather, heldByNaked));
            Assert.Equal(0f, KeptCloseUtility.WornColdInsulation(nakedFather));

            // Measured from here: the walk to the child took a few intervals of its own.
            float held0 = Hypothermia(held), alone0 = Hypothermia(alone), naked0 = Hypothermia(heldByNaked);
            for (int i = 0; i < 30; i++)
            {
                TemperatureInjuryUtility.TemperatureInterval(held);
                TemperatureInjuryUtility.TemperatureInterval(alone);
                TemperatureInjuryUtility.TemperatureInterval(heldByNaked);
            }
            Assert.True(Hypothermia(held) <= held0, "the held baby took harm in a frost its keeper shrugs off");
            Assert.True(Hypothermia(alone) > alone0, "the baby left alone took no harm");
            Assert.Equal(Hypothermia(alone) - alone0, Hypothermia(heldByNaked) - naked0, 5);
        }

        /// <summary>
        /// In cold that harms the robed keeper too, a held baby takes hypothermia no faster than its keeper does, and
        /// slower than a baby left alone: kept close it is as warm as the adult, never warmer. Exposure is not made
        /// harmless, only shared.
        /// </summary>
        [Fact]
        public void In_bitter_cold_a_held_baby_freezes_as_its_keeper_does_and_no_slower()
        {
            CoreMap map = NewMap(-20f);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2), robed: true, "Mother");
            Pawn held = Baby(map, f, new IntVec3(6, 0, 6), mother);
            Pawn alone = Baby(map, f, new IntVec3(11, 0, 11));
            StartKeeping(mother, held);
            float before = Hypothermia(mother);
            float heldBefore = Hypothermia(held), aloneBefore = Hypothermia(alone);

            for (int i = 0; i < 50; i++)
            {
                TemperatureInjuryUtility.TemperatureInterval(mother);
                TemperatureInjuryUtility.TemperatureInterval(held);
                TemperatureInjuryUtility.TemperatureInterval(alone);
            }
            float motherGain = Hypothermia(mother) - before;
            float heldGain = Hypothermia(held) - heldBefore;
            float aloneGain = Hypothermia(alone) - aloneBefore;
            Assert.True(motherGain > 0f, "the bitter cold spares the robed mother");
            Assert.True(heldGain >= motherGain - 1e-5f, "the held baby froze slower than the adult holding it: " + heldGain + " vs " + motherGain);
            Assert.True(heldGain < aloneGain, "holding did not help: " + heldGain + " vs " + aloneGain);
        }

        /// <summary>A parent asleep in the bed its baby lies in keeps it warm with no job at all, as a family sleeps.</summary>
        [Fact]
        public void A_parent_asleep_in_the_babys_bed_keeps_it_warm()
        {
            CoreMap map = NewMap(0f);
            Faction f = NewFaction();
            IntVec3 cell = new IntVec3(6, 0, 6);
            Thing bed = ThingMaker.MakeThing(ConstructionThingDefOf.Bed,
                ConstructionThingDefOf.Bed.MadeFromStuff ? GenStuff.DefaultStuffFor(ConstructionThingDefOf.Bed) : null);
            bed.SetFaction(f);
            GenSpawn.Spawn(bed, cell, map, Rot4.North);
            Pawn mother = Adult(map, f, bed.GetSleepingSlotPos(), robed: true, "Mother");
            Pawn baby = Baby(map, f, bed.GetSleepingSlotPos(), mother);
            Assert.Same(bed, baby.CurrentBed());

            Assert.Equal(0f, KeptCloseUtility.WarmthFromKeeper(baby)); // awake in the bed is not keeping it
            mother.Asleep = true;
            Assert.True(KeptCloseUtility.WarmthFromKeeper(baby) > 0f);
            // Kept as warmly as she could keep it already: nobody is sent to do it again.
            Assert.False(Giver().HasJobOnThing(mother, baby));
        }

        /// <summary>
        /// Through the think tree, unprompted: a robed mother on the map in a frost goes to her cold baby and keeps it
        /// close, and the baby takes no hypothermia while she does.
        /// </summary>
        [Fact]
        public void A_mother_goes_to_her_cold_baby_by_herself()
        {
            CoreMap map = NewMap(0f);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2), robed: true, "Mother");
            Pawn baby = Baby(map, f, new IntVec3(9, 0, 9), mother);
            for (int i = 0; i < 600 && !Holding(mother); i++) RunTicks(1, mother, baby);
            Assert.True(Holding(mother), "the mother left her baby in the frost: " + mother.jobs.curJob?.def?.defName);
            Assert.Same(baby, mother.jobs.curJob!.GetTarget(TargetIndex.A).Thing);
            float held = Hypothermia(baby);
            RunTicks(1200, mother, baby);
            Assert.True(Hypothermia(baby) <= held, "the held baby went on freezing");
        }

        /// <summary>
        /// Kin go first: a neighbour is offered the keeping of a child whose family is not at hand only once the child
        /// already shows hypothermia. A hungry keeper eats first. One keeper to a child.
        /// </summary>
        [Fact]
        public void Kin_go_first_a_hungry_keeper_eats_first_and_one_keeper_is_enough()
        {
            CoreMap map = NewMap(0f);
            Faction f = NewFaction();
            Pawn neighbour = Adult(map, f, new IntVec3(2, 0, 11), robed: true, "Neighbour");
            Pawn other = Adult(map, f, new IntVec3(11, 0, 2), robed: true, "Other");
            Pawn mother = NewHuman("Mother, away");
            Pawn baby = Baby(map, f, new IntVec3(6, 0, 6), mother);
            Assert.False(KeptCloseUtility.IsKin(neighbour, baby));

            Assert.True(KeptCloseUtility.IsInHarmfulCold(baby, 0f));
            Assert.False(Giver().HasJobOnThing(neighbour, baby), "a neighbour went before the family had its chance");
            Hediff cold = HediffMaker.MakeHediff(TemperatureDefOf.Hypothermia, baby);
            cold.Severity = 0.25f; // minor
            baby.health.AddHediff(cold);
            Assert.True(Giver().HasJobOnThing(neighbour, baby));

            neighbour.needs.food!.CurLevel = 0.1f * neighbour.needs.food.MaxLevel;
            Thing meal = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("MealSimple")), new IntVec3(1, 0, 11), map);
            Assert.False(Giver().HasJobOnThing(neighbour, baby), "a hungry keeper settled down without eating");
            meal.Destroy();
            neighbour.needs.food.CurLevel = neighbour.needs.food.MaxLevel;

            StartKeeping(neighbour, baby);
            Assert.False(Giver().HasJobOnThing(other, baby), "a second keeper was sent");
        }

        /// <summary>
        /// Backlog 94 and 122: in a famine a hungry parent still holds a freezing child. Hunger sends a keeper to eat
        /// first only when there is food to eat; with the stores empty, the hungry mother is offered the keeping and the
        /// held baby takes less hypothermia than one left alone. On seed 99 every cold snap that killed small children
        /// struck a town with no food, and no hungry adult was ever sent.
        /// </summary>
        [Fact]
        public void A_hungry_parent_with_nothing_to_eat_still_keeps_a_freezing_child_warm()
        {
            CoreMap map = NewMap(0f);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2), robed: true, "Mother");
            Pawn baby = Baby(map, f, new IntVec3(6, 0, 6), mother);
            Pawn alone = Baby(map, f, new IntVec3(11, 0, 11));
            mother.needs.food!.CurLevel = 0f;
            Assert.True(mother.needs.food.Starving);

            Assert.False(Giver().ShouldSkip(mother), "a starving mother with nothing to eat was skipped");
            Assert.True(Giver().HasJobOnThing(mother, baby));

            // With a meal at hand she eats first, as before.
            Thing meal = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("MealSimple")), new IntVec3(1, 0, 2), map);
            Assert.True(Giver().ShouldSkip(mother), "a hungry mother settled down beside food without eating");
            meal.Destroy();

            StartKeeping(mother, baby);
            float held0 = Hypothermia(baby), alone0 = Hypothermia(alone);
            for (int i = 0; i < 60; i++)
            {
                TemperatureInjuryUtility.TemperatureInterval(baby);
                TemperatureInjuryUtility.TemperatureInterval(alone);
            }
            Assert.True(Hypothermia(baby) - held0 < Hypothermia(alone) - alone0, "the held baby froze as fast as the one alone");
        }

        /// <summary>
        /// The keeping ends with the cold: once the air no longer harms the child, the keeper lets go and the think tree
        /// takes over. Not given at all in air that does not harm the child.
        /// </summary>
        [Fact]
        public void The_keeping_ends_when_the_cold_does()
        {
            CoreMap map = NewMap(0f);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2), robed: true, "Mother");
            Pawn baby = Baby(map, f, new IntVec3(6, 0, 6), mother);
            StartKeeping(mother, baby);

            map.outdoorTemperature = 20f;
            map.MapTick();
            Assert.False(KeptCloseUtility.IsInHarmfulCold(baby, 0f));
            RunTicks(120, mother, baby);
            Assert.NotEqual(KeptCloseDefOf.KeepChildWarm, mother.jobs.curJob?.def);
            Assert.False(Giver().HasJobOnThing(mother, baby));
        }

        /// <summary>
        /// A save taken while a mother holds her baby loads with the job in hand, and she goes back to holding it: the
        /// driver keeps no state of its own, so the walk back to the child rebuilds it.
        /// </summary>
        [Fact]
        public void Scribe_round_trip_of_a_child_being_kept_warm()
        {
            CoreMap map = NewMap(0f);
            Faction f = NewFaction();
            Pawn mother = Adult(map, f, new IntVec3(2, 0, 2), robed: true, "Mother");
            Pawn baby = Baby(map, f, new IntVec3(6, 0, 6), mother);
            StartKeeping(mother, baby);

            string xml = Scribe.SaveToString(map, "map");
            Find.TickManager.DeRegisterAllTickabilityFor(mother);
            Find.TickManager.DeRegisterAllTickabilityFor(baby);
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            // A Faction round-trips through the world's save, never a lone map's (FoodDeliverCarryTests records the
            // same): it is set again here as the world's load would.
            Assert.All(errors, e => Assert.Contains("Pawn.faction", e));
            Pawn loadedMother = loaded.mapPawns.AllPawns.Single(p => p.thingIDNumber == mother.thingIDNumber);
            Pawn loadedBaby = loaded.mapPawns.AllPawns.Single(p => p.thingIDNumber == baby.thingIDNumber);
            loadedMother.faction = f;
            loadedBaby.faction = f;

            Assert.Equal(KeptCloseDefOf.KeepChildWarm, loadedMother.jobs.curJob?.def);
            Assert.Same(loadedBaby, loadedMother.jobs.curJob!.GetTarget(TargetIndex.A).Thing);
            loaded.MapTick();
            for (int i = 0; i < 400 && !Holding(loadedMother); i++) RunTicks(1, loadedMother, loadedBaby);
            Assert.True(Holding(loadedMother), "the loaded mother did not take her baby up again");
            Assert.True(KeptCloseUtility.WarmthFromKeeper(loadedBaby) > 0f);
        }
    }
}
