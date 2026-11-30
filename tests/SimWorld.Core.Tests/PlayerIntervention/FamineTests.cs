using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.PlayerIntervention
{
    /// <summary>The player switching off every job that brings in food.</summary>
    [Collection("GlobalDefs")]
    public class FamineTests : ContentTestBase
    {
        public FamineTests(CoreContentFixture content) : base(content)
        {
        }

        /// <summary>
        /// A player-intervention run put every citizen on one job that was not food and the whole settlement
        /// starved, wandering, beside ripe berries. Work settings say what a person does with their day, not
        /// whether they eat: a starving citizen with nothing to eat now picks what grows, whatever they were set
        /// to. Here every citizen is starving, every job is off, there is no food item on the map and a ripe
        /// berry patch stands nearby; within a day each of them has eaten.
        /// </summary>
        [Fact]
        public void Starving_citizens_with_every_job_off_pick_food_rather_than_wander_until_they_die()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "famine-forage", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            GodCommands.OpenSettlement(home.tile);
            CoreMap map = home.InteriorMap!;

            // The band's founding provisions reach the stores on the first pass after founding; let that happen
            // first, so taking the food away below is not undone by its arrival.
            int settle = 0;
            while (!home.Stores.Any(kv => kv.Key.IsNutritionGivingIngestible && kv.Value > 0) && settle++ < GenDate.TicksPerDay)
            {
                game.TickManager.DoSingleTick();
            }
            Assert.True(home.Stores.Any(kv => kv.Key.IsNutritionGivingIngestible && kv.Value > 0), "the band's provisions never arrived");

            // Nothing to eat anywhere: not on the ground, and not in the settlement's stores, which the map draws
            // back onto the ground on its own pass.
            foreach (ThingDef def in home.Stores.Keys.Where(d => d.IsNutritionGivingIngestible).ToList())
            {
                home.SetStoreCount(def, 0);
            }
            foreach (Thing food in map.listerThings.AllThings.Where(t => t.def.IsNutritionGivingIngestible).ToList())
            {
                food.Destroy(DestroyMode.Vanish);
            }
            List<Pawn> people = home.Citizens.Where(p => p.Spawned && !p.Dead && p.needs.food != null).ToList();
            Assert.NotEmpty(people);
            int bushes = 0;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(people[0].Position, 12, true))
            {
                if (bushes >= people.Count) break;
                if (!GenGrid.InBounds(cell, map) || !GenGrid.Standable(cell, map) || map.thingGrid.ThingsListAt(cell).Any()) continue;
                var bush = (Plant)ThingMaker.MakeThing(WildFoodDefOf.Plant_Berry);
                bush.Growth = 1f;
                GenSpawn.Spawn(bush, cell, map);
                bushes++;
            }
            Assert.Equal(people.Count, bushes);
            foreach (Pawn p in people)
            {
                p.workSettings!.DisableAll();
                p.needs.food!.CurLevelPercentage = 0f;
            }

            var ate = new HashSet<Pawn>();
            for (int i = 0; i < GenDate.TicksPerDay && ate.Count < people.Count; i++)
            {
                game.TickManager.DoSingleTick();
                foreach (Pawn p in people)
                {
                    if (p.needs.food != null && p.needs.food.CurLevelPercentage > 0.1f) ate.Add(p);
                }
            }

            Assert.True(ate.Count == people.Count,
                (people.Count - ate.Count) + " of " + people.Count + " starving citizens never ate in a day: "
                + string.Join(", ", people.Except(ate).Select(p => p.thingIDNumber + " " + (p.jobs.curJob?.def.defName ?? "no job"))));
            Assert.Empty(SimInvariants.Check(map, home));
        }
    }
}
