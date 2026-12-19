using System.Linq;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// A child born in the settlement is dressed as warmly as the founders (exposure4 lane), on a real generated map.
    /// The tailor made only shirts, so in the 600-day arc on 40/201 every child grew up in one shirt (comfortable from
    /// 12 C) while the founders kept the robes and pants they were generated in; a quake opened the houses at -11 C and
    /// eleven children died and no adult. RimWorld's tailor makes tribalwear and pants, and Biotech's children wear
    /// child-sized versions of them (rimworldwiki.com Children page, read).
    /// </summary>
    [Collection("GlobalDefs")]
    public class WarmClothesTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public WarmClothesTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        /// <summary>
        /// Everyone's work switched off but the tailor's tailoring, as a player sets it: each work type set by hand
        /// (<see cref="Pawn_WorkSettings.SetPriority"/>), which a standing role never overrides. A bare
        /// <see cref="Pawn_WorkSettings.DisableAll"/> is not a hand setting, so a role the generated world handed
        /// out brought the work back: this world's tailor is the founding council's elder, whose role re-enabled
        /// hunting and research and took the tailor away from the bench.
        /// </summary>
        private static void OnlyTheTailorSews(Settlement settlement, Pawn tailor, Pawn child)
        {
            foreach (Pawn p in settlement.Citizens.Where(p => p.Spawned && p.workSettings != null && p != child))
            {
                foreach (WorkTypeDef work in DefDatabase<WorkTypeDef>.AllDefsListForReading) p.workSettings!.SetPriority(work, 0);
            }
            tailor.workSettings!.SetPriority(WorkTypeDefOf.Tailoring, 1);
        }

        [Fact]
        public void The_tailor_and_armoury_dress_a_child_in_a_shirt_in_a_warm_coat_pants_and_a_parka()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "warm-clothes", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(settlement.tile);
            CoreMap map = settlement.InteriorMap!;
            Run(game, 2 * ConstructionInitiativeTuning.IntervalTicks);
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("Tanning"));

            Pawn tailor = settlement.Citizens.First(p => p.Spawned && !p.Downed && !p.WorkTypeIsDisabled(WorkTypeDefOf.Tailoring));
            IntVec3 near = tailor.Position;
            IntVec3[] open = map.AllCells.OrderBy(c => (c - near).LengthHorizontalSquared)
                .Where(c => GenGrid.Standable(c, map) && map.thingGrid.ThingsListAt(c).Count == 0 && DwellingUtility.DwellingAt(map, c) == null)
                .Take(40).ToArray();
            ThingDef benchDef = DefDatabase<ThingDef>.GetNamed("TableTailor");
            IntVec3 benchCell = open.First(c => GenConstruct.CanPlaceBlueprintAt(benchDef, c, map, out _));
            Thing bench = ThingMaker.MakeThing(benchDef, GenStuff.DefaultStuffFor(benchDef));
            bench.SetFaction(settlement.faction);
            GenSpawn.Spawn(bench, benchCell, map, Rot4.North);
            foreach ((string def, IntVec3 cell) in new[] { ("Leather_Plain", 0), ("Cloth", 1), ("Leather_Plain", 2) }.Select(x => (x.Item1, open.Where(c => !bench.OccupiedRect().Contains(c)).ElementAt(10 + x.Item2))))
            {
                Thing stack = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(def));
                stack.stackCount = 75;
                GenSpawn.Spawn(stack, cell, map);
            }

            Pawn child = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: settlement.faction);
            child.ageTracker.DebugSetAge(5f);
            child.relations.familyId = tailor.relations.familyId;
            child.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Apparel_Shirt"), DefDatabase<ThingDef>.GetNamed("Cloth")));
            settlement.AddCitizen(child);
            GenSpawn.Spawn(child, open[5], map);
            float shirtOnly = TemperatureInjuryUtility.ComfortableTemperatureRange(child).min;
            float founder = TemperatureInjuryUtility.ComfortableTemperatureRange(tailor).min;

            OnlyTheTailorSews(settlement, tailor, child);
            OutfittingInitiative.Run(map);
            CompBillGiver bills = ((ThingWithComps)bench).GetComp<CompBillGiver>()!;
            // The robe is sewn only for somebody the armoury is not putting in a hide coat (ClothesUnderArmour, backlog
            // item 38); here the hide coat is coming for the child, so the coat is its warm middle layer.
            Assert.Contains(bills.BillStack.Bills, b => b.recipe.defName == "Make_Apparel_HideArmor");
            Assert.Contains(bills.BillStack.Bills, b => b.recipe.defName == "Make_Apparel_Pants");
            Assert.Contains(bills.BillStack.Bills, b => b.recipe.defName == "Make_Apparel_Parka");

            // A child takes one garment per look, and looks again after RimWorld's 6000-9000 ticks: give it two days.
            static bool Has(Pawn c, string d) => c.apparel.WornApparel.Any(a => a.def.defName == d);
            static bool Dressed(Pawn c) => (Has(c, "Apparel_TribalRobe") || Has(c, "Apparel_HideArmor"))
                && Has(c, "Apparel_Pants") && Has(c, "Apparel_Parka");
            int ticks = 0;
            for (; ticks < 2 * GenDate.TicksPerDay && !Dressed(child); ticks += GenDate.TicksPerHour) Run(game, GenDate.TicksPerHour);
            output.WriteLine("dressed after " + (ticks / (float)GenDate.TicksPerHour).ToString("0") + " h; parkas made "
                + map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("Apparel_Parka")).Count + "; leather left "
                + map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("Leather_Plain")).Sum(t => t.stackCount) + "; bills "
                + string.Join(", ", bills.BillStack.Bills.Select(b => b.recipe.defName + (b is Bill_Production bp ? " " + bp.repeatMode + " " + bp.targetCount + " made " + bills.CountProducts(bp) : "") + (b.suspended ? " suspended" : ""))));

            string worn = string.Join(",", child.apparel.WornApparel.Select(a => a.def.defName));
            float dressed = TemperatureInjuryUtility.ComfortableTemperatureRange(child).min;
            output.WriteLine("child wears " + worn + "; comfortable from " + dressed.ToString("0.0") + " (shirt only "
                + shirtOnly.ToString("0.0") + ", the founder " + founder.ToString("0.0") + " in "
                + string.Join(",", tailor.apparel.WornApparel.Select(a => a.def.defName)) + ")");
            Assert.Contains(child.apparel.WornApparel, a => a.def.defName is "Apparel_TribalRobe" or "Apparel_HideArmor");
            Assert.Contains(child.apparel.WornApparel, a => a.def.defName == "Apparel_Pants");
            Assert.Contains(child.apparel.WornApparel, a => a.def.defName == "Apparel_Parka");
            Assert.True(dressed <= founder, "the dressed child still feels the cold before the founder does");
        }

        [Fact]
        public void The_parka_takes_hide_cloth_or_wool()
        {
            // Health check after batch 2: on hide alone the parka was never made again once gear wore it out, while
            // cloth piled up in store. A coat is sewn from what the town has.
            CoreRecipeDef parka = DefDatabase<CoreRecipeDef>.GetNamed("Make_Apparel_Parka");
            ThingFilter filter = Assert.Single(parka.ingredients!).filter!;
            foreach (string stuff in new[] { "Leather_Plain", "Cloth", "WoolAnimal" })
            {
                Assert.True(filter.Allows(DefDatabase<ThingDef>.GetNamed(stuff)), "a parka cannot be made of " + stuff);
            }
            Assert.False(filter.Allows(DefDatabase<ThingDef>.GetNamed("WoodLog")));
        }

        [Fact]
        public void With_no_hide_on_the_map_the_tailor_makes_a_parka_of_cloth_and_the_child_wears_it()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "warm-clothes-cloth", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(settlement.tile);
            CoreMap map = settlement.InteriorMap!;
            Run(game, 2 * ConstructionInitiativeTuning.IntervalTicks);
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("Tanning"));
            foreach (Thing hide in map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("Leather_Plain")).ToList()) hide.Destroy();

            Pawn tailor = settlement.Citizens.First(p => p.Spawned && !p.Downed && !p.WorkTypeIsDisabled(WorkTypeDefOf.Tailoring));
            IntVec3 near = tailor.Position;
            IntVec3[] open = map.AllCells.OrderBy(c => (c - near).LengthHorizontalSquared)
                .Where(c => GenGrid.Standable(c, map) && map.thingGrid.ThingsListAt(c).Count == 0 && DwellingUtility.DwellingAt(map, c) == null)
                .Take(40).ToArray();
            ThingDef benchDef = DefDatabase<ThingDef>.GetNamed("TableTailor");
            IntVec3 benchCell = open.First(c => GenConstruct.CanPlaceBlueprintAt(benchDef, c, map, out _));
            Thing bench = ThingMaker.MakeThing(benchDef, GenStuff.DefaultStuffFor(benchDef));
            bench.SetFaction(settlement.faction);
            GenSpawn.Spawn(bench, benchCell, map, Rot4.North);
            IntVec3[] free = open.Where(c => !bench.OccupiedRect().Contains(c)).Skip(10).Take(2).ToArray();
            foreach (IntVec3 cell in free)
            {
                Thing stack = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Cloth"));
                stack.stackCount = 100;
                GenSpawn.Spawn(stack, cell, map);
            }

            Pawn child = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: settlement.faction);
            child.ageTracker.DebugSetAge(5f);
            child.relations.familyId = tailor.relations.familyId;
            child.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Apparel_Shirt"), DefDatabase<ThingDef>.GetNamed("Cloth")));
            settlement.AddCitizen(child);
            GenSpawn.Spawn(child, open[5], map);

            OnlyTheTailorSews(settlement, tailor, child);
            OutfittingInitiative.Run(map);

            int ticks = 0;
            for (; ticks < 2 * GenDate.TicksPerDay && !child.apparel.WornApparel.Any(a => a.def.defName == "Apparel_Parka"); ticks += GenDate.TicksPerHour)
            {
                Run(game, GenDate.TicksPerHour);
            }
            output.WriteLine("child wears " + string.Join(",", child.apparel.WornApparel.Select(a => a.def.defName)) + " after "
                + (ticks / (float)GenDate.TicksPerHour).ToString("0") + " h; cloth left "
                + map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("Cloth")).Sum(t => t.stackCount));
            Assert.Contains(child.apparel.WornApparel, a => a.def.defName == "Apparel_Parka");
        }
    }
}
