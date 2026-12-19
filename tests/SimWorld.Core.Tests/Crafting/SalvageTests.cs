using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;
using CoreWorld = SimWorld.World.World;
using IntVec3 = SimWorld.Map.IntVec3;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// Metal for a town at war (crafting.materialladder): raiders carry their age's metal (<see cref="GearStuff"/>),
    /// and a town melts down the captured arms and armour it can spare for the metal it wants (<see cref="Salvage"/>,
    /// <see cref="SalvageInitiative"/>). Measured: the Dec 18 militarist run on seed 99 stood in the bronze age from
    /// day 39 to day 600 with no ore in reach and every neighbour at war, and every bronze age raider it beat carried
    /// a spear made of nothing, which fights as steel.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SalvageTests : ContentTestBase
    {
        public SalvageTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Bronze => Def("Bronze");

        private static ThingDef Spear => Def("MeleeWeapon_Spear");

        private static CoreRecipeDef MeltDown => SalvageDefOf.Salvage_MeltDown;

        private static void Learn(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private static readonly string[] Ores = { "CopperOre", "Tin", "IronOre" };

        /// <summary>A founded town on a generated map with no copper, tin or iron in its ground or lying loose.</summary>
        private static (CoreWorld World, Settlement Town, CoreMap Map) OrelessTown()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "salvage", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "Salvage", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(41), "Spoilsford");
            CoreMap map = town.EnterMap(world);

            var ores = new HashSet<ThingDef>(Ores.Select(Def));
            foreach (Thing t in map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.Building).ToList())
            {
                if (t.def.mineableThing != null && ores.Contains(t.def.mineableThing)) t.Destroy();
            }
            foreach (ThingDef ore in ores)
            {
                foreach (Thing t in map.listerThings.ThingsOfDef(ore).ToList()) t.Destroy();
            }
            foreach (Thing site in map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.Blueprint)
                .Concat(map.listerThings.ThingsInGroup(SimWorld.Map.ThingRequestGroup.BuildingFrame)).ToList()) site.Destroy();
            return (world, town, map);
        }

        private static ThingWithComps Furnace(CoreMap map)
        {
            ThingDef def = Def("SmeltingFurnace");
            var built = (ThingWithComps)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            GenSpawn.Spawn(built, SettlementReach.BandCell(map)!.Value + new IntVec3(2, 0, 2), map);
            return built;
        }

        /// <summary>More bronze spears than the town has people, so some are spare whoever would carry one.</summary>
        private static List<Thing> LaySpears(CoreMap map, Settlement town, ThingDef stuff, int extra)
        {
            var laid = new List<Thing>();
            IntVec3 at = SettlementReach.BandCell(map)!.Value;
            int count = town.Citizens.Count(p => !p.Dead) + extra;
            for (int i = 0; i < count; i++)
            {
                Thing spear = ThingMaker.MakeThing(Spear, stuff);
                GenSpawn.Spawn(spear, at + new IntVec3(i % 5 - 2, 0, -2 - i / 5), map);
                laid.Add(spear);
            }
            return laid;
        }

        private static int Wanted(CoreMap map, ThingDef metal) => MaterialLadder.MetalWanted(map).TryGetValue(metal, out int n) ? n : 0;

        // ---- raiders carry their age's metal ----

        [Theory]
        [InlineData("Raider_Spearman", "Bronze")]
        [InlineData("Raider_Legionary", "Iron")]
        [InlineData("Raider_ManAtArms", "Steel")]
        public void Each_ages_raider_carries_that_ages_metal(string kindName, string metal)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed(kindName);
            for (int seed = 0; seed < 5; seed++)
            {
                Rand.PushState(seed);
                Pawn raider = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, fixedBiologicalAge: 30f));
                Rand.PopState();
                ThingWithComps? weapon = raider.equipment.Primary;
                Assert.NotNull(weapon);
                Assert.Equal(metal, weapon!.Stuff?.defName);
                foreach (ThingWithComps worn in raider.apparel.WornApparel)
                {
                    if (worn.Stuff != null && Salvage.IsMetal(worn.Stuff)) Assert.Equal(metal, worn.Stuff.defName);
                }
            }
        }

        [Fact]
        public void A_kind_with_no_gear_stuff_or_no_fit_leaves_the_stuff_unset()
        {
            Assert.Null(GearStuff.For(DefDatabase<PawnKindDef>.GetNamed("Tribesperson"), Spear));
            Assert.Null(GearStuff.For(DefDatabase<PawnKindDef>.GetNamed("Raider_Spearman"), Def("Apparel_Shirt")));
        }

        // ---- what a piece is made of, and what melting gives back ----

        [Fact]
        public void A_pieces_metal_is_what_its_recipe_takes_and_melting_gives_back_most_of_it()
        {
            IReadOnlyDictionary<ThingDef, int> spear = Salvage.MetalContent(Spear, Bronze);
            Assert.Equal(new[] { Bronze }, spear.Keys);
            Assert.Equal(25, spear[Bronze]);
            Assert.Equal(30, Salvage.MetalContent(Def("Apparel_ChainShirt"), Def("Iron"))[Def("Iron")]);
            // A gun's steel is a fixed ingredient, not its stuff.
            Assert.True(Salvage.MetalContent(Def("Gun_AssaultRifle"), null).TryGetValue(Def("Steel"), out int rifle) && rifle > 0);
            // Nothing to give back from a stuff-less blade or cloth.
            Assert.Empty(Salvage.MetalContent(Spear, null));
            Assert.Empty(Salvage.MetalContent(Def("Apparel_Shirt"), Def("Cloth")));

            ItemStack back = Salvage.SmeltProducts(new ItemStack(Spear, 1, Bronze)).Single();
            Assert.Same(Bronze, back.Def);
            Assert.InRange(back.Count, 13, 24);
        }

        [Fact]
        public void The_recipe_takes_every_weapon_and_armour_that_can_hold_metal()
        {
            ThingFilter filter = MeltDown.ingredients!.Single().filter;
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.IsWeapon || d.IsApparel))
            {
                bool metallicStuff = def.MadeFromStuff && def.stuffCategories != null && def.stuffCategories.Contains(MaterialLadderDefOf.Metallic);
                bool metalRecipe = DefDatabase<CoreRecipeDef>.AllDefsListForReading.Any(r => MaterialLadder.ProductCount(r, def) > 0
                    && r.ingredients != null && r.ingredients.Any(i => i.filter.AllowedThingDefs.Any(Salvage.IsMetal) && !def.MadeFromStuff));
                if (metallicStuff || metalRecipe) Assert.True(filter.Allows(def), def.defName + " holds metal but cannot be melted down.");
            }
            Assert.Empty(MeltDown.ConfigErrors());
        }

        [Fact]
        public void A_bronze_age_furnace_recasts_bronze_but_not_steel()
        {
            Learn("Copper", "Bronze");
            ThingDef furnace = Def("SmeltingFurnace");
            Assert.True(Salvage.CanMeltAt(furnace, Salvage.MetalContent(Spear, Bronze)));
            Assert.False(Salvage.CanMeltAt(furnace, Salvage.MetalContent(Spear, Def("Steel"))));
            Assert.False(Salvage.CanMeltAt(furnace, Salvage.MetalContent(Spear, null)));
        }

        // ---- the town melts down what it can spare ----

        [Fact]
        public void A_town_with_no_ore_wants_bronze_once_it_holds_spare_bronze_arms_and_the_furnace_melts_them()
        {
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            ThingWithComps furnace = Furnace(map);
            Assert.False(MaterialLadder.CanGet(map, Bronze));
            Assert.Equal(0, Wanted(map, Bronze));
            Assert.Equal(0, SalvageInitiative.Run(map));

            List<Thing> spears = LaySpears(map, town, Bronze, extra: 3);
            Thing steel = ThingMaker.MakeThing(Spear, Def("Steel"));
            GenSpawn.Spawn(steel, SettlementReach.BandCell(map)!.Value + new IntVec3(3, 0, 3), map);

            Assert.True(MaterialLadder.CanGet(map, Bronze));
            Assert.True(Wanted(map, Bronze) > 0, "The town's store wants the bronze the captured spears hold.");
            Assert.Equal(1, SalvageInitiative.Run(map));
            Bill bill = furnace.GetComp<CompBillGiver>()!.BillStack.Bills.First();
            Assert.Same(MeltDown, bill.recipe);

            List<Thing> takes = WorkGiver_DoBill.IngredientCandidates(bill, furnace, _ => true);
            Assert.NotEmpty(takes);
            Assert.All(takes, t => Assert.Same(Bronze, t.Stuff));
            Assert.DoesNotContain(steel, takes);
            Assert.True(takes.Count < spears.Count, "The spears a citizen would carry are not melted.");
        }

        [Fact]
        public void Nothing_is_melted_while_every_piece_has_a_taker_or_the_town_wants_none_of_its_metal()
        {
            (CoreWorld _, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            ThingWithComps furnace = Furnace(map);
            LaySpears(map, town, Bronze, extra: 3);
            Assert.Equal(1, SalvageInitiative.Run(map));

            // Bronze enough for the store and every smith's bill, come from elsewhere: the bill goes.
            Thing bars = ThingMaker.MakeThing(Bronze);
            bars.stackCount = 2000;
            GenSpawn.Spawn(bars, SettlementReach.BandCell(map)!.Value + new IntVec3(-3, 0, 3), map);
            Assert.Equal(0, Wanted(map, Bronze));
            Assert.Equal(0, SalvageInitiative.Run(map));
            Assert.DoesNotContain(furnace.GetComp<CompBillGiver>()!.BillStack.Bills, b => ReferenceEquals(b.recipe, MeltDown));
        }

        [Fact]
        public void A_bill_melts_a_spear_into_bronze_the_town_counts_as_cast()
        {
            (CoreWorld _, Settlement town, CoreMap _) = OrelessTown();
            Pawn smith = town.Citizens.First(p => !p.Dead);
            var products = GenRecipe.MakeRecipeProducts(MeltDown, smith, new List<ItemStack> { new ItemStack(Spear, 1, Bronze), new ItemStack(Def("Apparel_ChainShirt"), 1, Def("Iron")) });
            Assert.Equal(new[] { "Bronze", "Iron" }, products.Select(p => p.Def.defName).OrderBy(n => n).ToArray());
            Assert.All(products, p => Assert.True(p.Count > 0));
        }

        [Fact]
        public void Metal_arms_in_the_stores_stay_on_the_map_where_their_metal_is_known_and_stuffless_gear_still_banks()
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Armoury", 0);
            var map = new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil);
            var zone = new Zone_Stockpile();
            map.zoneManager.RegisterZone(zone);
            zone.filter.SetAllowAll(null);
            map.zoneManager.AddCell(zone, new IntVec3(5, 0, 5));
            map.zoneManager.AddCell(zone, new IntVec3(6, 0, 5));
            Thing bronze = ThingMaker.MakeThing(Spear, Bronze);
            Thing nothing = ThingMaker.MakeThing(Spear);
            GenSpawn.Spawn(bronze, new IntVec3(5, 0, 5), map);
            GenSpawn.Spawn(nothing, new IntVec3(6, 0, 5), map);

            Assert.Equal(1, SettlementStockInitiative.BankStoredGoods(settlement, map));
            Assert.True(bronze.Spawned, "A bronze spear stays where its bronze is known.");
            Assert.Same(Bronze, bronze.Stuff);
            Assert.Equal(1, settlement.StoreCountOf(Spear));
        }

        [Fact]
        public void The_melting_bill_and_the_captured_arms_round_trip_through_Scribe()
        {
            (CoreWorld world, Settlement town, CoreMap map) = OrelessTown();
            Learn("Copper", "Bronze");
            ThingWithComps furnace = Furnace(map);
            int laid = LaySpears(map, town, Bronze, extra: 3).Count;
            Assert.Equal(1, SalvageInitiative.Run(map));

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;
            CoreMap back = loaded.Settlements.Single(s => s.name == "Spoilsford").InteriorMap!;
            Thing again = back.listerThings.ThingsOfDef(furnace.def).Single();
            Assert.Contains(((ThingWithComps)again).GetComp<CompBillGiver>()!.BillStack.Bills, b => ReferenceEquals(b.recipe, MeltDown));
            List<Thing> spears = back.listerThings.ThingsOfDef(Spear).ToList();
            Assert.Equal(laid, spears.Count);
            Assert.All(spears, s => Assert.Same(Bronze, s.Stuff));
        }
    }
}
