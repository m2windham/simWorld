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
    /// <summary>
    /// The seed-99 cold snap, rebuilt on a real generated village: every hearth drained and every log taken away, and a
    /// baby in its bed in a house a quake has opened. In the hands-off run on seed 99 such babies froze in their beds while
    /// their robed parents lived. Here a robed adult goes to the baby by the village's own think trees and keeps it
    /// close while it lies cold (the rescue still carries it to any room that has warmed meanwhile), and it lives the
    /// day without reaching minor hypothermia. Stripped of their clothes, the same village keeps nobody warm: the
    /// warmth is the clothing, not the rule.
    /// </summary>
    [Collection("GlobalDefs")]
    public class KeptCloseVillageTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public KeptCloseVillageTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private sealed class Village
        {
            public Game Game = null!;
            public Settlement Settlement = null!;
            public CoreMap Map = null!;
            public int Family;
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
            Run(v.Game, 2 * ConstructionInitiativeTuning.IntervalTicks);
            v.Family = DwellingUtility.Households(v.Settlement).Keys.First();
            int lerp = GameCondition_TemperatureOffset.LerpTicks;
            v.Map.gameConditionManager.RegisterCondition(
                GameConditionMaker.MakeCondition(DefDatabase<GameConditionDef>.GetNamed("ColdSnap"), days * GenDate.TicksPerDay + 2 * lerp));
            Run(v.Game, lerp);
            return v;
        }

        /// <summary>Every refuelable on the map drained and every log taken away, as on seed 99. Wood cut later may
        /// still light a fire.</summary>
        private static void NoFuel(Village v)
        {
            foreach (Thing t in v.Map.listerThings.AllThings.ToList())
            {
                if (t is ThingWithComps twc && twc.GetComp<CompRefuelable>() is CompRefuelable tank) tank.ConsumeFuel(tank.Fuel);
                else if (t.def.defName == "WoodLog" && t.Spawned) t.Destroy();
            }
        }

        /// <summary>A house of the family with a wall down, a baby of the family in its bed.</summary>
        private static Pawn BabyInOpenedHouse(Village v)
        {
            Dwelling house = ShelterKit.RaiseOnPlot(v.Map, ShelterKit.Rung("House_Meso"), v.Family, v.Settlement.faction)!;
            Assert.NotNull(house);
            IntVec3 wall = house.Parts.First(p => p.Kind == DwellingPartKind.Wall).Cell;
            v.Map.edificeGrid[wall]!.Destroy();
            Run(v.Game, 1);
            Thing bed = house.Beds(v.Map).First();
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: v.Settlement.faction);
            baby.relations.familyId = v.Family;
            v.Settlement.AddCitizen(baby);
            GenSpawn.Spawn(baby, bed.GetSleepingSlotPos(), v.Map);
            Run(v.Game, 1);
            Assert.True(baby.Downed && baby.InBed());
            return baby;
        }

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private static float Hypothermia(Pawn p) => p.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Hypothermia)?.Severity ?? 0f;

        /// <summary>Runs <paramref name="hours"/> hours; returns the hours in which somebody was keeping the baby warm.</summary>
        private int KeptHours(Village v, Pawn baby, int hours) => KeptHours(v, baby, hours, out _);

        private int KeptHours(Village v, Pawn baby, int hours, out float worst)
        {
            int kept = 0;
            worst = 0f;
            for (int hour = 0; hour < hours && !baby.Dead; hour++)
            {
                bool keptThisHour = false;
                for (int step = 0; step < 10; step++)
                {
                    Run(v.Game, GenDate.TicksPerHour / 10);
                    if (!baby.Dead && KeptCloseUtility.WarmthFromKeeper(baby) > 0f) keptThisHour = true;
                    if (Hypothermia(baby) > worst) worst = Hypothermia(baby);
                }
                if (keptThisHour) kept++;
                if (hour % 6 == 0)
                {
                    output.WriteLine("h" + hour + " out " + v.Map.outdoorTemperature.ToString("0.0")
                        + (baby.Spawned ? " air " + TemperatureInjuryUtility.AmbientTemperature(baby).ToString("0.0") : " carried")
                        + " kept " + keptThisHour + " hypothermia " + Hypothermia(baby).ToString("0.00") + " dead " + baby.Dead);
                }
            }
            return kept;
        }

        [Fact]
        public void In_a_cold_snap_with_the_hearths_drained_a_robed_adult_keeps_the_cold_baby_close_and_a_naked_village_does_not()
        {
            // Robed: a keeper comes, and the baby lives the night.
            Village robed = NewWinterVillage("baby-warmth-opened", 2);
            NoFuel(robed);
            Pawn baby = BabyInOpenedHouse(robed);
            List<Pawn> adults = robed.Settlement.Citizens.Where(p => p.Spawned && !p.Downed && p.ageTracker.AgeBiologicalYears >= 13).ToList();
            foreach (Pawn adult in adults)
            {
                if (KeptCloseUtility.WornColdInsulation(adult) <= 0f)
                {
                    ThingDef robe = DefDatabase<ThingDef>.GetNamed("Apparel_TribalRobe");
                    adult.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(robe, global::SimWorld.Crafting.GenStuff.DefaultStuffFor(robe)));
                }
            }
            Assert.True(KeptCloseUtility.IsInHarmfulCold(baby, 0f), "the snap does not harm the baby: air " + TemperatureInjuryUtility.AmbientTemperature(baby));
            int kept = KeptHours(robed, baby, 24, out float worst);
            output.WriteLine("robed village: kept " + kept + " of 24 h, hypothermia " + Hypothermia(baby).ToString("0.00"));
            Assert.False(baby.Dead, "the baby froze with robed adults all about it");
            Assert.True(kept > 0, "nobody kept the cold baby warm");
            Assert.True(worst < 0.2f, "the baby reached minor hypothermia (" + worst + ") with robed adults all about it");

            // Naked: the same village with nothing on keeps nobody warm.
            Village naked = NewWinterVillage("baby-warmth-opened", 2);
            NoFuel(naked);
            Pawn bare = BabyInOpenedHouse(naked);
            foreach (Pawn p in naked.Settlement.Citizens.Where(p => p.Spawned).ToList())
            {
                foreach (ThingWithComps worn in p.apparel.WornApparel.ToList()) p.apparel.RemoveApparel(worn);
            }
            int bareKept = KeptHours(naked, bare, 6);
            Assert.Equal(0, bareKept);
        }
    }
}
