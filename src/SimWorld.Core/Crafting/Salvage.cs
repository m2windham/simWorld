using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>How a recipe's products are worked out when it lists none (RimWorld: <c>SpecialProductType</c>).</summary>
    public enum SpecialProductType
    {
        /// <summary>Each ingredient gives back the metal it was made of (RimWorld: <c>Smeltables</c>).</summary>
        Smeltables,
    }

    /// <summary>The melting-down recipe, bound from <c>Recipes_Salvage.xml</c>. Its own class (CLAUDE.md).</summary>
    [DefOf]
    public static class SalvageDefOf
    {
        public static RecipeDef Salvage_MeltDown = null!;
    }

    /// <summary>
    /// Metal from captured arms and armour (system: crafting.materialladder): what a piece is made of, whether the
    /// town can spare it, and what melting it down gives back.
    ///
    /// <para/><b>The problem.</b> A town's metal came from its own ore, from prospecting, or from trade
    /// (<see cref="MaterialLadder.CanGet"/>, <c>Economy.MetalImport</c>). A town with no ore in reach and every
    /// neighbour at war had none of the three: the Dec 18 militarist run on seed 99 stood in the bronze age from day
    /// 39 to day 600 while raiders it had beaten lay buried in their bronze.
    ///
    /// <para/><b>Real-life analogue.</b> Metal was always worked again. Bronze age founders' hoards are mostly
    /// broken tools and weapons gathered to be recast; the victors stripped the fallen of arms and armour after a
    /// battle, and captured weapons were melted for their metal as often as they were carried. So the enemy dead's
    /// arms come into the town (<c>Building.SpoilsOfBattle</c>), a citizen who would fight better with one takes it
    /// up, and the rest goes to the furnace when the town wants its metal.
    ///
    /// <para/><b>Only what the furnace can work.</b> A piece goes to a bench only if that bench makes every metal in
    /// it with a recipe the town has learned: a bronze age furnace recasts bronze and copper, but steel only melts
    /// at the heat of a later age, and it needs the bloomery to rework it. So a town gets back the metal of its
    /// own age and the ones before, never a jump ahead.
    ///
    /// <para/>Stateless: the bill saves with its bench, and every count here is read off the map each pass.
    /// Translation, recorded in <c>docs/status.json</c> (crafting.materialladder): RimWorld's player smelts weapons
    /// and apparel at the electric smelter by hand.
    /// </summary>
    public static class Salvage
    {
        /// <summary>
        /// Share of a piece's metal that melting it down gives back. Not sourced as one figure: recasting bronze
        /// scrap loses a few percent to dross, and reworking iron scrap at a smith's hearth loses up to a third to
        /// scale; one figure stands for both. RimWorld's smelter gives back a quarter, which is a game's number, not
        /// a founder's. Pinned by tests as "most of it, not all of it", not by this value.
        /// </summary>
        public const float Yield = 0.75f;

        // ---------------------------------------------------------------------------------------------------
        // What a piece is made of.
        // ---------------------------------------------------------------------------------------------------

        private static readonly Dictionary<(ThingDef def, ThingDef? stuff), Dictionary<ThingDef, int>> contentCache =
            new Dictionary<(ThingDef, ThingDef?), Dictionary<ThingDef, int>>();
        private static DefDatabase? contentDatabase;

        /// <summary>
        /// The metal in one <paramref name="def"/> made of <paramref name="stuff"/>, by metal: what the recipe that
        /// makes it takes in metal (its stuff, for a recipe that takes its product's stuff from an ingredient, and
        /// any fixed metal ingredient), else its building cost list's metal. Empty for a piece of no known metal,
        /// such as a stuff-less blade or a hide coat.
        /// </summary>
        public static IReadOnlyDictionary<ThingDef, int> MetalContent(ThingDef def, ThingDef? stuff)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (!ReferenceEquals(contentDatabase, DefDatabase.Global))
            {
                contentCache.Clear();
                contentDatabase = DefDatabase.Global;
            }
            if (contentCache.TryGetValue((def, stuff), out Dictionary<ThingDef, int>? cached)) return cached;

            var content = new Dictionary<ThingDef, int>();
            if (def.MadeFromStuff && (stuff == null || !IsMetal(stuff)))
            {
                // A piece made of no stuff, or of wood, stone or leather, holds no metal to give back.
            }
            else if (MakingRecipe(def) is RecipeDef recipe)
            {
                int per = Math.Max(1, MaterialLadder.ProductCount(recipe, def));
                foreach (IngredientCount ingredient in recipe.ingredients!)
                {
                    int units = (int)Math.Ceiling(ingredient.GetBaseCount());
                    ThingDef? fixedDef = Guild.FixedDefOf(ingredient);
                    ThingDef? metal = recipe.productHasIngredientStuff && stuff != null && ingredient.filter.Allows(stuff)
                        ? stuff
                        : fixedDef != null && IsMetal(fixedDef) ? fixedDef : null;
                    if (metal == null) continue;
                    content[metal] = (content.TryGetValue(metal, out int had) ? had : 0) + units / per;
                }
            }
            else
            {
                foreach (ThingDefCountClass cost in def.CostListAdjusted(stuff))
                {
                    if (cost.thingDef != null && IsMetal(cost.thingDef)) content[cost.thingDef] = cost.count;
                }
            }
            contentCache[(def, stuff)] = content;
            return content;
        }

        /// <summary>Whether <paramref name="thing"/> is a piece of arms or armour the melting-down recipe takes that holds
        /// metal: a bronze spear, an iron mail shirt; not a bar of metal, a stuff-less blade or a cloth shirt.</summary>
        public static bool HoldsMetal(Thing thing)
        {
            if (thing == null) throw new ArgumentNullException(nameof(thing));
            List<IngredientCount>? slots = SalvageDefOf.Salvage_MeltDown?.ingredients;
            if (slots == null || slots.Count == 0 || !slots[0].filter.Allows(thing.def)) return false;
            return MetalContent(thing.def, thing.Stuff).Count > 0;
        }

        /// <summary>A smelted metal: Metallic stuff.</summary>
        public static bool IsMetal(ThingDef def) =>
            def?.stuffProps?.categories != null && def.stuffProps.categories.Contains(MaterialLadderDefOf.Metallic);

        private static RecipeDef? MakingRecipe(ThingDef def)
        {
            IReadOnlyList<RecipeDef> all = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].ingredients != null && MaterialLadder.ProductCount(all[i], def) > 0) return all[i];
            }
            return null;
        }

        /// <summary>
        /// What melting down <paramref name="stack"/> gives back: <see cref="Yield"/> of each metal in it, rounded,
        /// at least one unit of a metal it holds (RimWorld: <c>Thing.SmeltProducts</c>).
        /// </summary>
        public static List<ItemStack> SmeltProducts(ItemStack stack)
        {
            if (stack == null) throw new ArgumentNullException(nameof(stack));
            var products = new List<ItemStack>();
            foreach (KeyValuePair<ThingDef, int> metal in Sorted(MetalContent(stack.Def, stack.Stuff)))
            {
                int units = Math.Max(1, (int)Math.Round(metal.Value * Yield, MidpointRounding.AwayFromZero)) * stack.Count;
                if (metal.Value > 0 && units > 0) products.Add(new ItemStack(metal.Key, units));
            }
            return products;
        }

        private static List<KeyValuePair<ThingDef, int>> Sorted(IReadOnlyDictionary<ThingDef, int> content)
        {
            var list = new List<KeyValuePair<ThingDef, int>>(content);
            list.Sort((a, b) => string.CompareOrdinal(a.Key.defName, b.Key.defName));
            return list;
        }

        // ---------------------------------------------------------------------------------------------------
        // Which bench can work it.
        // ---------------------------------------------------------------------------------------------------

        /// <summary>The researched recipes that make <paramref name="metal"/>, by defName: how the town knows how to work it.</summary>
        public static List<RecipeDef> MakersOf(ThingDef metal)
        {
            var makers = new List<RecipeDef>();
            IReadOnlyList<RecipeDef> all = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (MaterialLadder.IsMetallurgy(all[i]) && all[i].AvailableNow && MaterialLadder.ProductCount(all[i], metal) > 0) makers.Add(all[i]);
            }
            makers.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
            return makers;
        }

        /// <summary>Whether a bench of <paramref name="benchDef"/> works every metal in <paramref name="content"/> by a
        /// researched recipe of its own: a bronze age furnace recasts bronze, not steel.</summary>
        public static bool CanMeltAt(ThingDef benchDef, IReadOnlyDictionary<ThingDef, int> content)
        {
            if (content.Count == 0) return false;
            foreach (ThingDef metal in content.Keys)
            {
                bool works = false;
                foreach (RecipeDef maker in MakersOf(metal))
                {
                    if (maker.recipeUsers != null && maker.recipeUsers.Contains(benchDef)) { works = true; break; }
                }
                if (!works) return false;
            }
            return true;
        }

        // ---------------------------------------------------------------------------------------------------
        // What the town can spare.
        // ---------------------------------------------------------------------------------------------------

        [ThreadStatic] private static Map.Map? spareMap;
        [ThreadStatic] private static int spareTick;
        [ThreadStatic] private static int spareSeen;
        [ThreadStatic] private static List<Thing>? spare;

        /// <summary>
        /// The arms and armour lying on <paramref name="map"/> that hold metal and that no citizen would take up:
        /// for each kind of piece (def and stuff), the ones beyond what the citizens who would trade up to it could
        /// carry or wear, the most worn first. A spear a citizen would carry in place of a bow is not spare; the
        /// tenth spear for nine spearmen is. Cached for the tick.
        /// </summary>
        public static IReadOnlyList<Thing> SpareOnMap(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int tick = Find.TickManager?.TicksGame ?? 0;
            List<Thing> lying = Lying(map);
            if (spare != null && ReferenceEquals(spareMap, map) && spareTick == tick && spareSeen == lying.Count) return spare;

            spare = new List<Thing>();
            spareMap = map;
            spareTick = tick;
            spareSeen = lying.Count;
            if (lying.Count == 0) return spare;

            List<Pawn> citizens = OutfittingInitiative.CitizensOn(map);
            var groups = new Dictionary<(ThingDef, ThingDef?), List<Thing>>();
            var order = new List<(ThingDef, ThingDef?)>();
            for (int i = 0; i < lying.Count; i++)
            {
                (ThingDef, ThingDef?) key = (lying[i].def, lying[i].Stuff);
                if (!groups.TryGetValue(key, out List<Thing>? list))
                {
                    list = new List<Thing>();
                    groups[key] = list;
                    order.Add(key);
                }
                list.Add(lying[i]);
            }
            foreach ((ThingDef, ThingDef?) key in order)
            {
                List<Thing> pieces = groups[key];
                int takers = 0;
                for (int c = 0; c < citizens.Count; c++)
                {
                    if (WouldTakeUp(citizens[c], pieces[0])) takers++;
                }
                if (pieces.Count <= takers) continue;
                // Keep the soundest for the takers; the rest is scrap.
                pieces.Sort((a, b) =>
                {
                    int byWear = a.HitPoints.CompareTo(b.HitPoints);
                    return byWear != 0 ? byWear : a.thingIDNumber.CompareTo(b.thingIDNumber);
                });
                for (int p = 0; p < pieces.Count - takers; p++) spare.Add(pieces[p]);
            }
            return spare;
        }

        /// <summary>Spawned arms and armour on the map that the melting-down recipe takes and that hold metal, in
        /// lister order.</summary>
        private static List<Thing> Lying(Map.Map map)
        {
            var found = new List<Thing>();
            RecipeDef? recipe = SalvageDefOf.Salvage_MeltDown;
            if (recipe?.ingredients == null) return found;
            foreach (IngredientCount slot in recipe.ingredients)
            {
                foreach (ThingDef def in slot.filter.AllowedThingDefs)
                {
                    IReadOnlyList<Thing> things = map.listerThings.ThingsOfDef(def);
                    for (int i = 0; i < things.Count; i++)
                    {
                        Thing t = things[i];
                        if (!t.Spawned || t.def.category != ThingCategory.Item || MetalContent(t.def, t.Stuff).Count == 0) continue;
                        found.Add(t);
                    }
                }
            }
            return found;
        }

        /// <summary>Whether <paramref name="citizen"/> would take up <paramref name="piece"/>: a weapon they would
        /// trade up to (<see cref="JobGiver_PickUpOpportunisticWeapon"/>'s own test), or armour that would improve
        /// what they wear by enough to change into it (<see cref="JobGiver_OptimizeApparel"/>'s).</summary>
        public static bool WouldTakeUp(Pawn citizen, Thing piece)
        {
            if (citizen == null) throw new ArgumentNullException(nameof(citizen));
            if (piece == null) throw new ArgumentNullException(nameof(piece));
            // Arms and armour only for those old enough to bear them; everyday clothes for anyone who can wear them.
            bool oldEnough = ArmsBearers.OldEnough(citizen);
            if (piece.def.IsWeapon)
            {
                if (!oldEnough || citizen.equipment == null || citizen.WorkTagIsDisabled(Work.WorkTags.Violent)) return false;
                Thing? held = citizen.equipment.Primary;
                return held == null || (JobGiver_PickUpOpportunisticWeapon.MayTradeUp(citizen, held) && MaterialLadder.IsBetterWeapon(piece, held, citizen));
            }
            if (piece.def.IsApparel && piece is ThingWithComps apparel && citizen.apparel != null)
            {
                if (!oldEnough && (Armoury.IsArmour(piece.def) || citizen.health.LifeStageForcesDowned)) return false;
                return JobGiver_OptimizeApparel.ApparelScoreGain(citizen, apparel) >= JobGiver_OptimizeApparel.MinScoreGainToCare;
            }
            return false;
        }

        // ---------------------------------------------------------------------------------------------------
        // What the town wants of it.
        // ---------------------------------------------------------------------------------------------------

        /// <summary>
        /// Whether the town can come by <paramref name="metal"/> by melting down what it can spare: a spare piece
        /// holds it, the town has learned to work it, and a bench that does stands or could be raised
        /// (<see cref="MaterialLadder.BenchFor"/>). <see cref="MaterialLadder.CanGet"/> asks this beside ore and
        /// recipes, so the town's store and its smiths want the metal the captured arms will give.
        /// </summary>
        public static bool CanGetBySalvage(Map.Map map, ThingDef metal)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (metal == null || !IsMetal(metal)) return false;
            IReadOnlyList<Thing> pieces = SpareOnMap(map);
            bool held = false;
            for (int i = 0; i < pieces.Count && !held; i++)
            {
                if (MetalContent(pieces[i].def, pieces[i].Stuff).ContainsKey(metal)) held = true;
            }
            if (!held) return false;
            foreach (RecipeDef maker in MakersOf(metal))
            {
                if (MaterialLadder.BenchFor(map, maker) != MaterialLadder.BenchState.None) return true;
            }
            return false;
        }

        /// <summary>Whether melting <paramref name="piece"/> down gives some metal the town wants now.</summary>
        public static bool GivesWanted(Thing piece, IReadOnlyDictionary<ThingDef, int> wanted)
        {
            foreach (KeyValuePair<ThingDef, int> metal in MetalContent(piece.def, piece.Stuff))
            {
                if (wanted.TryGetValue(metal.Key, out int want) && want > 0) return true;
            }
            return false;
        }

        [ThreadStatic] private static Map.Map? wantedMap;
        [ThreadStatic] private static int wantedTick;
        [ThreadStatic] private static Dictionary<ThingDef, int>? wanted;

        /// <summary><see cref="MaterialLadder.MetalWanted"/>, read once per tick for the bill's ingredient checks;
        /// <paramref name="fresh"/> reads it again (<see cref="SalvageInitiative"/>'s pass, which decides the bill).</summary>
        public static IReadOnlyDictionary<ThingDef, int> WantedNow(Map.Map map, bool fresh = false)
        {
            int tick = Find.TickManager?.TicksGame ?? 0;
            if (!fresh && wanted != null && ReferenceEquals(wantedMap, map) && wantedTick == tick) return wanted;
            wanted = MaterialLadder.MetalWanted(map);
            wantedMap = map;
            wantedTick = tick;
            return wanted;
        }

        /// <summary>Whether <paramref name="piece"/> may go into the melting-down bill at <paramref name="bench"/>
        /// now: spare, holding metal the town wants, and all of it metal that bench works.</summary>
        public static bool MeltableNow(Thing piece, Thing bench)
        {
            Map.Map? map = bench.Map;
            if (map == null || piece == null) return false;
            if (!CanMeltAt(bench.def, MetalContent(piece.def, piece.Stuff))) return false;
            IReadOnlyList<Thing> pieces = SpareOnMap(map);
            bool isSpare = false;
            for (int i = 0; i < pieces.Count && !isSpare; i++) isSpare = ReferenceEquals(pieces[i], piece);
            return isSpare && GivesWanted(piece, WantedNow(map));
        }
    }

    /// <summary>The melting-down recipe's worker: a bill only takes what <see cref="Salvage.MeltableNow"/> allows.</summary>
    public class RecipeWorker_Salvage : RecipeWorker
    {
        public override bool IngredientUsable(Thing ingredient, Thing billGiver) => Salvage.MeltableNow(ingredient, billGiver);
    }
}
