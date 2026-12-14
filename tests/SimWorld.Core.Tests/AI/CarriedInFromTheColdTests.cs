using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Conditions;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Building;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    [Collection("GlobalDefs")]
    public class CarriedInFromTheColdTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public CarriedInFromTheColdTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private sealed class Village
        {
            public Game Game = null!;
            public Settlement Settlement = null!;
            public CoreMap Map = null!;
            public int Family;
            public Dwelling House = null!;
        }

        private static Village NewWinterVillage(string seed, int days)
        {
            var v = new Village
            {
                Game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true,
                    startTile: global::SimWorld.Tests.Content.WrittenOnSite.Of(seed), bandSize: 20),
            };
            v.Settlement = v.Game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(v.Settlement.tile);
            v.Map = v.Settlement.InteriorMap!;
            // Food put by while the village is set up, so the storyteller's opening wanderer settles here
            // (Economy.TownIntake, backlog 123) rather than turning on a coin weighted by a fresh band's empty
            // stores: the village is the same people whatever that rule's dice say. The famine is laid on below,
            // and it clears every crumb of this, so the child still starves in a town with nothing to eat.
            v.Settlement.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 200);
            Run(v.Game, 2 * ConstructionInitiativeTuning.IntervalTicks);
            v.Family = DwellingUtility.Households(v.Settlement).Keys.First();
            v.House = ShelterKit.RaiseOnPlot(v.Map, ShelterKit.Rung("House_Meso"), v.Family, v.Settlement.faction)!;
            Assert.NotNull(v.House);
            foreach (IntVec3 spot in v.House.Spots(DwellingPartKind.HearthSpot))
            {
                Thing hearth = ThingMaker.MakeThing(ShelterThingDefOf.Campfire);
                hearth.SetFaction(v.Settlement.faction);
                GenSpawn.Spawn(hearth, spot, v.Map, Rot4.North);
                ((ThingWithComps)hearth).GetComp<CompRefuelable>()!.Refuel(1000f);
            }
            int lerp = GameCondition_TemperatureOffset.LerpTicks;
            v.Map.gameConditionManager.RegisterCondition(
                GameConditionMaker.MakeCondition(DefDatabase<GameConditionDef>.GetNamed("ColdSnap"), days * GenDate.TicksPerDay + 2 * lerp));
            Run(v.Game, lerp);
            return v;
        }

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private static float Hypothermia(Pawn p) => p.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Hypothermia)?.Severity ?? 0f;

        private static IEnumerable<IntVec3> OpenGround(Village v)
        {
            IntVec3 near = new IntVec3(v.House.footprint.minX, 0, v.House.footprint.minZ);
            Pawn walker = v.Settlement.Citizens.First(p => p.Spawned && !p.Downed);
            return v.Map.AllCells.OrderBy(c => (c - near).LengthHorizontalSquared).Where(c => GenGrid.Standable(c, v.Map)
                && v.Map.roomTracker.RoomAt(c)?.Group.UsesOutdoorTemperature != false
                && DwellingUtility.DwellingAt(v.Map, c) == null && v.Map.thingGrid.ThingsListAt(c).Count == 0
                && Reachability.CanReach(walker, new LocalTargetInfo(c), PathEndMode.Touch));
        }

        /// <summary>
        /// Backlog 122: in a militarist town's famine, a cold snap killed small children, read lying in the open at
        /// about -1 C and in roofed rooms colder than the air outside. The merged warmth work (a hungry keeper still
        /// keeps a freezing child warm, body heat in an occupied room, feeding babies first, keeping small children
        /// warm) is meant to have closed it. This pins the famine case end to end on a real village: nothing to eat
        /// anywhere, every grown-up hungry, and a starving three-year-old standing on frozen open ground through a
        /// day and a half of a cold snap. The child gets cold (the pose is real), but never reaches the serious stage,
        /// is warmed back to nothing at least once, and lives.
        /// </summary>
        [Fact]
        public void A_starving_small_child_in_a_cold_snap_famine_is_warmed_before_the_cold_turns_serious()
        {
            Village v = NewWinterVillage("baby-warmth-ground", 3);
            foreach (Thing t in v.Map.listerThings.AllThings.ToList()) if (t.Spawned && t.def.IsNutritionGivingIngestible && !(t is Pawn)) t.Destroy();
            foreach (ThingDef d in v.Settlement.Stores.Keys.ToList()) if (d.IsNutritionGivingIngestible) v.Settlement.SetStoreCount(d, 0);
            foreach (Pawn p in v.Settlement.Citizens) if (p.needs?.food != null) p.needs.food.CurLevel = 0.05f;
            Pawn child = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: v.Settlement.faction);
            child.ageTracker.DebugSetAge(3f);
            child.relations.familyId = v.Family;
            v.Settlement.AddCitizen(child);
            GenSpawn.Spawn(child, OpenGround(v).First(), v.Map);
            Hediff starving = HediffMaker.MakeHediff(HediffDefOf.Malnutrition!, child);
            starving.Severity = 0.9f;
            child.health.AddHediff(starving);
            child.needs.food!.CurLevel = 0f;

            float peak = 0f;
            bool warmedThrough = false;
            for (int hour = 0; hour < 36 && !child.Dead; hour++)
            {
                Run(v.Game, GenDate.TicksPerHour);
                float h = Hypothermia(child);
                peak = System.Math.Max(peak, h);
                if (peak > 0f && h <= 0f) warmedThrough = true;
                output.WriteLine("h" + hour + " out " + v.Map.outdoorTemperature.ToString("0.0")
                    + " air " + (child.Spawned ? TemperatureInjuryUtility.AmbientTemperature(child).ToString("0.0") : "carried")
                    + " job " + (child.jobs?.curJob?.def.defName ?? "-") + " inbed " + child.InBed() + " hyp " + h.ToString("0.00"));
            }

            Assert.False(child.Dead);
            Assert.True(peak >= 0.04f, "the child should have got cold at all; peak " + peak);
            Assert.True(peak < 0.35f, "the cold should never reach the serious stage; peak " + peak);
            Assert.True(warmedThrough, "the child should have been warmed back to no hypothermia at least once");
        }
    }
}
