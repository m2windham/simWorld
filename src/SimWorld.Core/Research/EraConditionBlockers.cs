using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Research
{
    /// <summary>
    /// What stands between an unmet <see cref="EraCondition"/> and its first step, and which lever the player holds
    /// that starts it (engagement blueprint lane L2: goals C1, feedback A).
    ///
    /// <para/><b>The problem.</b> In every Dec 11 play-style run the era line read "0 so far" for 60 to 138 days with
    /// no cause given. The Industrial grid waited on Electricity, learned 138 days after the era began; the iron of the
    /// Classical age waited on Iron research; the Bronze smithy waited on nobody needing a tool. The sim knew each
    /// cause, and the line said none of them.
    ///
    /// <para/><b>Real-life analogue.</b> A Board of Trade inspector refused a new railway in writing and listed each
    /// defect to put right before it opened; a TPS andon board names the station and the cause, not just "line
    /// stopped". So the sentence here names the research, the building, the material or the edict, and stops there.
    ///
    /// <para/><b>Facts, not advice.</b> A blocker says "waits on Electricity research", never "research
    /// Electricity": the player decides. A lever is a fact about a control that exists and carries through the sim's
    /// own machinery (an edict the god may issue now, a building the player may order built, the research focus). A
    /// lever this cannot honestly name is left out rather than guessed.
    ///
    /// <para/>Read-only: nothing here changes what the town does. The town does not chase its era's asks by itself
    /// (blueprint design call; pacing P2 is parked), so a named lever is a real decision.
    /// </summary>
    public static class EraConditionBlockers
    {
        /// <summary>The cause of an unmet condition and the lever that starts it, for
        /// <paramref name="condition"/> read against <paramref name="context"/>. <see cref="EraConditionBlocker.None"/>
        /// for a met condition, an unmeasurable context, or one whose work is under way.</summary>
        public static EraConditionBlocker Explain(EraCondition condition, EraConditionContext context)
        {
            if (condition == null) throw new ArgumentNullException(nameof(condition));
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (!context.Measurable || condition.IsMet(context)) return EraConditionBlocker.None;

            return condition switch
            {
                EraCondition_Building b => ForBuilding(b, context),
                EraCondition_Made m => ForMade(m, context),
                EraCondition_PoweredDays => ForPower(context),
                EraCondition_Housed => ForHoused(context),
                EraCondition_FoodStores => FoodLever(),
                _ => EraConditionBlocker.None,
            };
        }

        /// <summary>
        /// The research an unmet <paramref name="condition"/> waits on: the cheapest route of unfinished projects to
        /// the thing it asks for (what <see cref="Explain"/> names as "waits on X research"), nearest first. Empty
        /// when the condition is met, the context unmeasurable, or the knowledge is already in hand. What the research
        /// agenda keeps open past its one-era cap (<see cref="ResearchAgenda.AsksOfTheAge"/>).
        /// </summary>
        public static IReadOnlyList<ResearchProjectDef> ResearchWaitedOn(EraCondition condition, EraConditionContext context)
        {
            if (condition == null) throw new ArgumentNullException(nameof(condition));
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (!context.Measurable || condition.IsMet(context)) return Array.Empty<ResearchProjectDef>();
            List<List<ResearchProjectDef>>? routes = condition switch
            {
                EraCondition_Building b => BuildingRoutes(b),
                EraCondition_Made m => MadeRoutes(MakersOf(m)),
                EraCondition_PoweredDays => PowerRoutes(PowerPlants()),
                EraCondition_Housed => HouseRoutes(context),
                _ => null,
            };
            ResearchWait? wait = routes == null ? null : Cheapest(routes);
            return wait == null ? Array.Empty<ResearchProjectDef>() : (IReadOnlyList<ResearchProjectDef>)wait.Route;
        }

        // ------------------------------------------------------------------------------------------------
        // Buildings: research first, then whether one is planned, then who raises it.
        // ------------------------------------------------------------------------------------------------

        private static List<List<ResearchProjectDef>> BuildingRoutes(EraCondition_Building condition)
        {
            var routes = new List<List<ResearchProjectDef>>();
            for (int i = 0; i < condition.things.Count; i++) routes.Add(Route(condition.things[i].researchPrerequisites));
            return routes;
        }

        private static EraConditionBlocker ForBuilding(EraCondition_Building condition, EraConditionContext context)
        {
            ResearchWait? wait = Cheapest(BuildingRoutes(condition));
            if (wait != null) return new EraConditionBlocker(wait.Text(), null, "research:" + wait.Target.defName);

            ThingDef thing = condition.things[0];
            string name = condition.label ?? Article(thing);
            int built = (int)condition.Current(context);
            int planned = 0;
            for (int s = 0; s < context.Settlements.Count; s++)
            {
                Map.Map map = context.Settlements[s].InteriorMap!;
                for (int t = 0; t < condition.things.Count; t++) planned += SettlementWorksInitiative.CountBuiltOrPlanned(map, condition.things[t]);
            }
            if (planned > built) return new EraConditionBlocker(GoingUp(name, context, condition.things), null, "building:planned");

            string lever = name + " can be placed from the town's build menu";
            if (thing.defName == SettlementWorkshops.SmithyDefName)
            {
                // SettlementWorkshops lays out the smithy the age asks for (AgeAsksFor, backlog 114) the next time
                // it plans the town's workshops, so "none is planned" lasts only until then.
                return new EraConditionBlocker(
                    "none is planned yet: the town lays out the age's smithy when it next plans its workshops",
                    lever, "building:unwanted");
            }
            return new EraConditionBlocker("none is planned", lever, "building:unplanned");
        }

        // ------------------------------------------------------------------------------------------------
        // Made: research, then whether the furnaces are at work, then ore, then demand.
        // ------------------------------------------------------------------------------------------------

        private static List<RecipeDef> MakersOf(EraCondition_Made condition)
        {
            var makers = new List<RecipeDef>();
            IReadOnlyList<RecipeDef> recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int r = 0; r < recipes.Count; r++)
            {
                if (Makes(recipes[r], condition.things)) makers.Add(recipes[r]);
            }
            return makers;
        }

        private static List<List<ResearchProjectDef>> MadeRoutes(List<RecipeDef> makers)
        {
            var routes = new List<List<ResearchProjectDef>>();
            for (int r = 0; r < makers.Count; r++) routes.Add(RecipeRoute(makers[r]));
            return routes;
        }

        private static EraConditionBlocker ForMade(EraCondition_Made condition, EraConditionContext context)
        {
            List<RecipeDef> makers = MakersOf(condition);
            ResearchWait? wait = Cheapest(MadeRoutes(makers));
            if (wait != null) return new EraConditionBlocker(wait.Text(), null, "research:" + wait.Target.defName);

            ThingDef thing = condition.things[0];
            string label = thing.label ?? thing.defName;
            bool ordered = false;
            for (int s = 0; s < context.Settlements.Count && !ordered; s++)
            {
                Map.Map map = context.Settlements[s].InteriorMap!;
                foreach (RecipeDef step in SmeltingInitiative.Plan(map).Keys)
                {
                    // The furnaces have a standing order for it.
                    if (Makes(step, condition.things)) ordered = true;
                }
            }

            // Ore before the order: a furnace's bill stands as long as anything wants the metal, and with nine copper
            // ore in the ledger and a batch taking twenty-five it stood from day 95 to day 180 on seed 102 while the
            // line read "40 made so far" and named nothing (bronze lane). The work is under way only if a batch can
            // be made: from what is held, or from a vein a miner can reach.
            List<ThingDef> ores = RawInputs(makers);
            // A batch the town can buy by caravan is in reach too: round 6, builder seed 99 bought 300 iron ore every
            // 30 days while the line said no iron ore was within reach.
            if (ores.Count > 0 && !AnyBatchInReach(makers, context) && !Market(ores, context).Affordable) return OreBlocker(ores, context);
            if (ordered) return EraConditionBlocker.None;

            return new EraConditionBlocker(
                "nothing calls for " + label + ": it is " + condition.verb + " for arms, armour, buildings and the town's own store of it, and none wants more now",
                UseLever(thing), "demand");
        }

        /// <summary>Whether some settlement could work one batch of one of <paramref name="makers"/> now or from a
        /// vein in reach (<see cref="Startable"/>).</summary>
        private static bool AnyBatchInReach(List<RecipeDef> makers, EraConditionContext context)
        {
            for (int s = 0; s < context.Settlements.Count; s++)
            {
                Map.Map map = context.Settlements[s].InteriorMap!;
                for (int r = 0; r < makers.Count; r++)
                {
                    if (makers[r].AvailableNow && Startable(map, makers[r], MaterialLadder.ChainDepth)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Whether one batch of <paramref name="recipe"/> could be worked: each fixed input held, on the map and in the
        /// ledger, in a batch's worth, or dug from a vein a miner can reach, or smelted in turn by a researched recipe
        /// that is itself startable. <see cref="MaterialLadder.CanGet"/> counts a single unit as a supply, which is
        /// right for a bill to stand and wrong for saying the work goes on.
        /// </summary>
        private static bool Startable(Map.Map map, RecipeDef recipe, int depth)
        {
            if (depth <= 0 || recipe.ingredients == null) return false;
            World.Settlement? settlement = AI.HuntingInitiative.SettlementFor(map);
            IReadOnlyList<RecipeDef> all = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int g = 0; g < recipe.ingredients.Count; g++)
            {
                ThingDef? input = Guild.FixedDefOf(recipe.ingredients[g]);
                if (input == null) return false;
                int per = (int)Math.Ceiling(recipe.ingredients[g].count);
                if (MaterialLadder.OnMap(map, input) + (settlement?.StoreCountOf(input) ?? 0) >= per) continue;
                if (MaterialLadder.HasReachableVein(map, input)) continue;
                bool smelted = false;
                for (int r = 0; r < all.Count && !smelted; r++)
                {
                    if (all[r].AvailableNow && MaterialLadder.IsMetallurgy(all[r]) && MaterialLadder.ProductCount(all[r], input) > 0
                        && Startable(map, all[r], depth - 1))
                    {
                        smelted = true;
                    }
                }
                if (!smelted) return false;
            }
            return true;
        }

        /// <summary>
        /// The ore line: "no tin or copper ore lies within the town's reach to make it from", or "too little" when some
        /// is held short of a batch; then, where the town sends caravans for ore (<see cref="Economy.MetalImport"/>)
        /// and a neighbour has it to sell, whether the town can pay for a batch's worth with its silver, the food
        /// above what its fields must hold and its spare timber, which is how it pays (<see cref="Economy.MetalImport.Purse"/>). Before Pack animals research, the research that
        /// lets it send caravans is the lever.
        /// </summary>
        private static EraConditionBlocker OreBlocker(List<ThingDef> ores, EraConditionContext context)
        {
            bool someHeld = false;
            for (int s = 0; s < context.Settlements.Count && !someHeld; s++)
            {
                Map.Map map = context.Settlements[s].InteriorMap!;
                for (int i = 0; i < ores.Count; i++)
                {
                    if (MaterialLadder.OnMap(map, ores[i]) + context.Settlements[s].StoreCountOf(ores[i]) > 0) someHeld = true;
                }
            }
            string text = someHeld
                ? "too little " + Join(ores, " or ") + " lies within the town's reach to make a batch of it"
                : "no " + Join(ores, " or ") + " lies within the town's reach to make it from";

            if (!Economy.MetalImport.CanTrade())
            {
                ResearchProjectDef? packAnimals = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PackAnimals");
                string? lever = packAnimals == null ? null : packAnimals.LabelCap + " research lets the town send caravans for it";
                return new EraConditionBlocker(text, lever, "ore");
            }

            (bool sold, bool affordable, bool woodTooFar) = Market(ores, context);
            if (sold && !affordable && woodTooFar)
                text += ", and the town has no silver or food to spare to buy a batch from its neighbours, and those that sell it are too far off to take its timber: not worth the carting";
            else if (sold && !affordable) text += ", and the town has no silver, food or timber to spare to buy a batch from its neighbours";
            else if (!sold)
            {
                // A snapshot, said as one: a neighbour founded or stocked since may sell it within days, and the ore
                // caravans (Traders_Ore) still come to a town at peace with someone (round 5 blind review, trader seed 99
                // day 87, militarist seed 99 day 70: "no town has it to sell", then ore bought three days later, and a
                // caravan carrying copper and tin). A town at odds with every people gets no caravan: peace is the lever.
                text += ", and no town within trading reach has it to sell just now";
                if (AnyPeopleAtPeace())
                    text += "; an ore caravan may still bring some when one visits";
                else
                {
                    // The other way to it at war (Director.Plunder): the camps of a people whose caravans carry it.
                    string? holder = HostilePeopleTrading(ores);
                    return new EraConditionBlocker(text + "; with every people in reach hostile, no ore caravan comes to sell it, though a neighbour not at war may sell a batch once it has some to spare",
                        "Peace with a neighbour brings their caravans, and the ore they carry"
                        + (holder != null ? "; a war party that burns one of " + holder + "'s camps brings some of theirs home" : ""), "ore");
                }
            }
            return new EraConditionBlocker(text, null, "ore");
        }

        /// <summary>What the town's neighbours sell of <paramref name="ores"/>: whether any town in trading reach sells
        /// one, whether the town can pay for a batch of it (<see cref="Economy.MetalImport.Purse"/>), and whether only
        /// its timber could pay and the sellers are too far off to take it. False throughout before the town can send
        /// caravans (<see cref="Economy.MetalImport.CanTrade"/>).</summary>
        private static (bool Sold, bool Affordable, bool WoodTooFar) Market(List<ThingDef> ores, EraConditionContext context)
        {
            bool sold = false, affordable = false, woodTooFar = false;
            if (!Economy.MetalImport.CanTrade()) return (false, false, false);
            World.WorldGrid? grid = Find.World?.grid;
            for (int s = 0; grid != null && s < context.Settlements.Count; s++)
            {
                World.Settlement town = context.Settlements[s];
                Map.Map map = town.InteriorMap!;
                bool spareWood = Economy.TimberPayment.Spare(town, map) > 0;
                for (int i = 0; i < ores.Count; i++)
                {
                    if (Economy.MetalImport.CheapestSupplier(grid, town, ores[i], out Economy.TradeRouteAccess route) == null) continue;
                    sold = true;
                    float unit = route.UnitCostFor(ores[i]) * (Find.God?.EraPaths.ImportCostFactor ?? 1f);
                    if (Economy.MetalImport.Purse(town, map, route) >= unit * BatchOf(ores[i])) affordable = true;
                    else if (spareWood && Economy.TimberPayment.PriceOver(route) <= 0f) woodTooFar = true;
                }
            }
            return (sold, affordable, woodTooFar);
        }

        /// <summary>The name of a people hostile to the town that holds a camp in the world and whose caravans carry one of
        /// <paramref name="ores"/>, or null.</summary>
        private static string? HostilePeopleTrading(List<ThingDef> ores)
        {
            Factions.Faction? player = Find.FactionManager?.OfPlayer;
            World.World? world = Find.World;
            if (player == null || world == null) return null;
            foreach (World.Settlement camp in world.Settlements)
            {
                Factions.Faction? f = camp.faction;
                if (f == null || ReferenceEquals(f, player) || f.defeated || !f.HostileTo(player)) continue;
                for (int i = 0; i < ores.Count; i++)
                {
                    if (Director.Plunder.Trades(f.def, ores[i])) return f.name;
                }
            }
            return null;
        }

        /// <summary>Whether any people the town could trade with is not hostile to it.</summary>
        private static bool AnyPeopleAtPeace()
        {
            Factions.FactionManager? manager = Find.FactionManager;
            Factions.Faction? player = manager?.OfPlayer;
            if (manager == null || player == null) return true;
            IReadOnlyList<Factions.Faction> all = manager.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                Factions.Faction f = all[i];
                if (ReferenceEquals(f, player) || f.defeated || f.def == null || f.def.hidden || !f.def.humanlikeFaction) continue;
                if (!f.HostileTo(player)) return true;
            }
            return false;
        }

        /// <summary>The fewest units of <paramref name="ore"/> a researched recipe takes in one batch.</summary>
        private static int BatchOf(ThingDef ore)
        {
            int batch = int.MaxValue;
            IReadOnlyList<RecipeDef> all = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int r = 0; r < all.Count; r++)
            {
                if (!all[r].AvailableNow || !MaterialLadder.IsMetallurgy(all[r]) || all[r].ingredients == null) continue;
                foreach (IngredientCount ingredient in all[r].ingredients!)
                {
                    if (ReferenceEquals(Guild.FixedDefOf(ingredient), ore)) batch = Math.Min(batch, (int)Math.Ceiling(ingredient.count));
                }
            }
            return batch == int.MaxValue ? 1 : batch;
        }

        private static bool Makes(RecipeDef recipe, List<ThingDef> things)
        {
            if (recipe.products == null) return false;
            for (int p = 0; p < recipe.products.Count; p++)
            {
                if (things.Contains(recipe.products[p].thingDef)) return true;
            }
            return false;
        }

        /// <summary>A recipe's research and the research of the cheapest bench it can be worked at.</summary>
        private static List<ResearchProjectDef> RecipeRoute(RecipeDef recipe)
        {
            List<ResearchProjectDef> own = Route(recipe.researchPrerequisites);
            List<ResearchProjectDef>? bestBench = null;
            float bestCost = float.MaxValue;
            foreach (ThingDef bench in recipe.AllRecipeUsers)
            {
                List<ResearchProjectDef> route = Route(bench.researchPrerequisites);
                float cost = CostOf(route);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestBench = route;
                }
            }
            if (bestBench != null)
            {
                for (int i = 0; i < bestBench.Count; i++)
                {
                    if (!own.Contains(bestBench[i])) own.Add(bestBench[i]);
                }
            }
            return own;
        }

        /// <summary>The mined inputs at the bottom of the researched recipes that make the thing: copper ore for
        /// bronze, iron ore for iron and steel.</summary>
        private static List<ThingDef> RawInputs(List<RecipeDef> makers)
        {
            var raw = new List<ThingDef>();
            var seen = new HashSet<RecipeDef>();
            var open = new Queue<RecipeDef>();
            for (int i = 0; i < makers.Count; i++)
            {
                if (makers[i].AvailableNow && seen.Add(makers[i])) open.Enqueue(makers[i]);
            }
            IReadOnlyList<RecipeDef> all = DefDatabase<RecipeDef>.AllDefsListForReading;
            while (open.Count > 0)
            {
                RecipeDef recipe = open.Dequeue();
                if (recipe.ingredients == null) continue;
                for (int g = 0; g < recipe.ingredients.Count; g++)
                {
                    ThingDef? input = Guild.FixedDefOf(recipe.ingredients[g]);
                    if (input == null) continue;
                    bool smelted = false;
                    for (int r = 0; r < all.Count; r++)
                    {
                        if (!all[r].AvailableNow || !MaterialLadder.IsMetallurgy(all[r]) || MaterialLadder.ProductCount(all[r], input) <= 0) continue;
                        smelted = true;
                        if (seen.Add(all[r])) open.Enqueue(all[r]);
                    }
                    if (!smelted && !raw.Contains(input)) raw.Add(input);
                }
            }
            return raw;
        }

        /// <summary>
        /// What would give the town a use for <paramref name="thing"/>: the cheapest research that opens arms or
        /// armour made of it, or else a researched building whose cost asks for it. The town makes metal only for
        /// what needs it and for its own store (<see cref="MaterialLadder.MetalWanted"/>, <see cref="MetalStore"/>), so
        /// once the store is full a new use is the lever that starts the furnace again, and the player holds both: the
        /// research focus, and an order to build.
        /// </summary>
        private static string? UseLever(ThingDef thing)
        {
            ResearchWait? best = null;
            IReadOnlyList<RecipeDef> recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int r = 0; r < recipes.Count; r++)
            {
                RecipeDef recipe = recipes[r];
                if (recipe.AvailableNow || !OutfittingInitiative.IsOutfitting(recipe) || !TakesIngredient(recipe, thing)) continue;
                ResearchWait? wait = Cheapest(new List<List<ResearchProjectDef>> { RecipeRoute(recipe) });
                if (wait != null && (best == null || wait.Cost < best.Cost)) best = wait;
            }
            if (best != null) return best.Target.LabelCap + " research opens arms made of it";

            IReadOnlyList<ThingDef> things = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < things.Count; i++)
            {
                ThingDef def = things[i];
                if (def.category != ThingCategory.Building || def.costList == null || !def.IsResearchFinished) continue;
                if (GenConstruct.BlueprintDefFor(def) == null) continue;
                for (int c = 0; c < def.costList.Count; c++)
                {
                    if (def.costList[c].thingDef == thing) return Article(def) + " ordered built calls for it";
                }
            }
            return null;
        }

        private static bool TakesIngredient(RecipeDef recipe, ThingDef thing)
        {
            if (recipe.ingredients == null) return false;
            for (int g = 0; g < recipe.ingredients.Count; g++)
            {
                if (recipe.ingredients[g].filter.Allows(thing)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------------------------------------
        // Power: research, then a plant, then its fuel, then a load wired to it.
        // ------------------------------------------------------------------------------------------------

        private static List<ThingDef> PowerPlants()
        {
            var plants = new List<ThingDef>();
            IReadOnlyList<ThingDef> things = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i].GetCompProperties<CompProperties_PowerTrader>() is CompProperties_PowerTrader p && p.basePowerConsumption < 0f)
                {
                    plants.Add(things[i]);
                }
            }
            return plants;
        }

        private static List<List<ResearchProjectDef>> PowerRoutes(List<ThingDef> plants)
        {
            var routes = new List<List<ResearchProjectDef>>();
            for (int i = 0; i < plants.Count; i++) routes.Add(Route(plants[i].researchPrerequisites));
            return routes;
        }

        /// <summary>
        /// "a steam generator is going up", and when its site stands still, what holds it: "a steam generator is
        /// going up: waiting for 40 steel, and the settlement has only 12". Round 6 (builder 99, trader 99,
        /// rusher 101) read "a steam generator is going up" for 170 to 400 days with no word of why, while the
        /// real reason was steel or fuel the town could not get. A works clerk would say what the job waits on,
        /// not that it is under way. The site is asked the same questions a builder asks
        /// (<see cref="ConstructionHold"/>), a frame before a blueprint; a site somebody is working on, or one
        /// held only by a passer-by, adds nothing. The stall letter is keyed on the cause, not the words, so the
        /// changing figures do not re-send it.
        /// </summary>
        private static string GoingUp(string name, EraConditionContext context, IList<ThingDef> things)
        {
            string? hold = SiteHold(context, things);
            return hold == null ? name + " is going up" : name + " is going up: " + hold;
        }

        /// <summary>What holds the first site of one of <paramref name="things"/> on the town's maps, as a clause in
        /// lower case with no full stop, or null when nothing (or only someone standing in the way) holds it.</summary>
        internal static string? SiteHold(EraConditionContext context, IList<ThingDef> things)
        {
            for (int s = 0; s < context.Settlements.Count; s++)
            {
                Map.Map? map = context.Settlements[s].InteriorMap;
                if (map == null) continue;
                Thing? site = FirstSite(map.listerThings.ThingsInGroup(Map.ThingRequestGroup.BuildingFrame), things)
                    ?? FirstSite(map.listerThings.ThingsInGroup(Map.ThingRequestGroup.Blueprint), things);
                if (site == null) continue;
                ConstructionHold hold = ConstructionHold.For(site);
                if (!hold.IsHeld || hold.Kind == ConstructionHoldKind.NotASite || hold.Kind == ConstructionHoldKind.SomeoneInTheWay) return null;
                string text = hold.Text.TrimEnd('.');
                return text.Length == 0 ? null : char.ToLowerInvariant(text[0]) + text.Substring(1);
            }
            return null;
        }

        private static Thing? FirstSite(IReadOnlyList<Thing> sites, IList<ThingDef> things)
        {
            for (int i = 0; i < sites.Count; i++)
            {
                ThingDef? building = sites[i] is Frame f ? f.EntityToBuild : sites[i] is Blueprint b ? b.EntityToBuild : null;
                if (building != null && things.Contains(building)) return sites[i];
            }
            return null;
        }

        private static EraConditionBlocker ForPower(EraConditionContext context)
        {
            List<ThingDef> plants = PowerPlants();
            if (plants.Count == 0) return EraConditionBlocker.None;

            ResearchWait? wait = Cheapest(PowerRoutes(plants));
            if (wait != null) return new EraConditionBlocker(wait.Text(), null, "research:" + wait.Target.defName);

            ThingDef? cheapest = null;
            bool built = false, planned = false, fuelled = false;
            for (int i = 0; i < plants.Count; i++)
            {
                ThingDef plant = plants[i];
                if (!plant.IsResearchFinished) continue;
                cheapest ??= plant;
                for (int s = 0; s < context.Settlements.Count; s++)
                {
                    Map.Map map = context.Settlements[s].InteriorMap!;
                    IReadOnlyList<Thing> standing = map.listerThings.ThingsOfDef(plant);
                    if (SettlementWorksInitiative.CountBuiltOrPlanned(map, plant) > standing.Count) planned = true;
                    for (int t = 0; t < standing.Count; t++)
                    {
                        built = true;
                        CompRefuelable? fuel = (standing[t] as ThingWithComps)?.GetComp<CompRefuelable>();
                        if (fuel == null || fuel.HasFuel) fuelled = true;
                    }
                }
            }
            string plantName = cheapest?.label ?? "generator";
            if (!built)
            {
                return planned
                    ? new EraConditionBlocker(GoingUp("a " + plantName, context, plants), null, "power:planned")
                    : new EraConditionBlocker("no " + plantName + " stands", "a " + plantName + " can be placed from the town's build menu", "power:none");
            }
            if (!fuelled) return new EraConditionBlocker("the " + plantName + " has no fuel", null, "power:fuel");
            for (int s = 0; s < context.Settlements.Count; s++)
            {
                if (IndustryRecord.GridWorking(context.Settlements[s].InteriorMap!)) return EraConditionBlocker.None;
            }
            return new EraConditionBlocker("nothing that draws power is wired to the " + plantName, null, "power:load");
        }

        // ------------------------------------------------------------------------------------------------
        // People: the edicts that move them.
        // ------------------------------------------------------------------------------------------------

        private static EraConditionBlocker FoodLever()
        {
            EraConditionBlocker sod = EdictLever("BreakTheSod", "puts every hand in the fields");
            EraConditionBlocker lean = EdictLever("LeanRations", "makes the stores last longer, at a cost to everyone's hunger");
            if (sod.Lever != null && lean.Lever != null) return new EraConditionBlocker(null, sod.Lever + "; " + lean.Lever, null);
            return sod.Lever != null ? sod : lean;
        }

        /// <summary>The edict named <paramref name="defName"/> as a lever, when the god may issue it now or has it
        /// in force; none otherwise.</summary>
        /// <summary>Houses: no house plan is known until the research of the lowest rung is done (a band that has
        /// not learned to raise a windbreak sleeps in the open however many hands are idle). Once one is known, the
        /// cause is labour, which has no single name, so only the lever is given: the edict that puts building
        /// first; unless the land will not carry the known plan and another of its age would, which is named
        /// (<see cref="ForHousedKnown"/>, backlog 115). Real-life analogue: a housing board reports "no approved design" or "builders on other work", and
        /// only the first is a blocker it can name.</summary>
        private static EraConditionBlocker ForHoused(EraConditionContext context)
        {
            EraConditionBlocker lever = EdictLever("RaiseTheRoofs", "puts building first");
            if (DwellingUtility.PreferredDwellingDef() != null) return ForHousedKnown(context, lever);
            List<List<ResearchProjectDef>>? routes = HouseRoutes(context);
            ResearchWait? wait = routes == null ? null : Cheapest(routes);
            if (wait == null) return lever;
            return new EraConditionBlocker("no house can be raised yet: the first plan " + wait.Text(), null, "research:" + wait.Target.defName);
        }

        /// <summary>A plan is known. When the land will not carry it and an unlearned plan of its age would
        /// (<see cref="HousePlanAdvice"/>, backlog 115), the line says what the known plan waits on and which research
        /// the other plan waits on: "the windbreak huts wait on wood the land does not give: a pit house waits on Pit
        /// dwellings research (not the research focus)". Otherwise only the lever, as before.</summary>
        private static EraConditionBlocker ForHousedKnown(EraConditionContext context, EraConditionBlocker lever)
        {
            HousePlanAdvice.Advice? advice = HousePlanAdvice.BetterPlanToLearn(context.Settlements);
            if (advice == null) return lever;
            var routes = new List<List<ResearchProjectDef>>();
            for (int i = 0; i < advice.Better.Count; i++) routes.Add(Route(advice.Better[i].researchPrerequisites));
            ResearchWait? wait = Cheapest(routes);
            if (wait == null) return lever;
            DwellingDef better = advice.Better[routes.IndexOf(wait.Route)];
            return new EraConditionBlocker(
                "the " + Plural(advice.Raised) + " wait on " + (advice.ShortOf.label ?? advice.ShortOf.defName) + " the land does not give: a "
                + (better.label ?? better.defName) + " " + wait.Text(),
                lever.Lever, "research:" + wait.Target.defName);
        }

        private static string Plural(DwellingDef def)
        {
            string label = def.label ?? def.defName;
            return label.EndsWith("s", StringComparison.Ordinal) ? label + "es" : label + "s";
        }

        /// <summary>The research routes to the house plans the town could raise with what it can get, or null once any
        /// plan is known. Of the plans, only those whose houses fall least short of the town's materials
        /// (<see cref="DwellingMaterials.LeastShort"/>): on a nearly treeless map the pit house, whose banks are dug,
        /// and not the windbreak hut, whose walls would wait on logs. Named by research cost alone, the first age's
        /// stall letter on seed 99 pointed every played style at the hut, and the hut stalled (huts lane). With
        /// everything in reach, every plan is in and the cheapest route is named, as before.</summary>
        private static List<List<ResearchProjectDef>>? HouseRoutes(EraConditionContext context)
        {
            var houses = new List<DwellingDef>();
            foreach (DwellingDef house in DefDatabase<DwellingDef>.AllDefs)
            {
                if (house.IsResearchFinished) return BetterHouseRoutes(context);
                houses.Add(house);
            }
            var routes = new List<List<ResearchProjectDef>>();
            foreach (DwellingDef house in DwellingMaterials.LeastShort(houses, context.Settlements)) routes.Add(Route(house.researchPrerequisites));
            return routes;
        }

        /// <summary>Once a plan is known, the research routes to the plans of its age the town could raise with what
        /// the land gives it when the known one waits on what it does not (<see cref="HousePlanAdvice"/>, backlog 115):
        /// on a nearly treeless map that has learned the windbreak hut, the pit house. Null while the known plan can be
        /// raised, as before.</summary>
        private static List<List<ResearchProjectDef>>? BetterHouseRoutes(EraConditionContext context)
        {
            HousePlanAdvice.Advice? advice = HousePlanAdvice.BetterPlanToLearn(context.Settlements);
            if (advice == null) return null;
            var routes = new List<List<ResearchProjectDef>>();
            for (int i = 0; i < advice.Better.Count; i++) routes.Add(Route(advice.Better[i].researchPrerequisites));
            return routes;
        }

        private static EraConditionBlocker EdictLever(string defName, string does)
        {
            EdictDef? edict = DefDatabase<EdictDef>.GetNamedSilentFail(defName);
            if (edict == null) return EraConditionBlocker.None;
            GodManager god = Find.God;
            if (god.IsActive(edict)) return new EraConditionBlocker(null, edict.LabelCap + " is in force", null);
            if (god.CanActivate(edict)) return new EraConditionBlocker(null, "the " + edict.LabelCap + " edict " + does, null);
            return EraConditionBlocker.None;
        }

        // ------------------------------------------------------------------------------------------------
        // Research routes.
        // ------------------------------------------------------------------------------------------------

        /// <summary>The unfinished research <paramref name="direct"/> stands on: the direct prerequisites first, in
        /// content order, then everything behind them.</summary>
        private static List<ResearchProjectDef> Route(List<ResearchProjectDef>? direct)
        {
            var route = new List<ResearchProjectDef>();
            if (direct == null) return route;
            var open = new Queue<ResearchProjectDef>();
            for (int i = 0; i < direct.Count; i++)
            {
                if (!direct[i].IsFinished && !route.Contains(direct[i]))
                {
                    route.Add(direct[i]);
                    open.Enqueue(direct[i]);
                }
            }
            while (open.Count > 0)
            {
                ResearchProjectDef p = open.Dequeue();
                if (p.prerequisites == null) continue;
                for (int i = 0; i < p.prerequisites.Count; i++)
                {
                    ResearchProjectDef q = p.prerequisites[i];
                    if (q.IsFinished || route.Contains(q)) continue;
                    route.Add(q);
                    open.Enqueue(q);
                }
            }
            return route;
        }

        private static float CostOf(List<ResearchProjectDef> route)
        {
            float cost = 0f;
            for (int i = 0; i < route.Count; i++) cost += route[i].baseCost * EraPacing.CostFactorFor(route[i]);
            return cost;
        }

        /// <summary>The cheapest of <paramref name="routes"/>, or null when one of them is already clear.</summary>
        private static ResearchWait? Cheapest(List<List<ResearchProjectDef>> routes)
        {
            if (routes.Count == 0) return null;
            List<ResearchProjectDef>? best = null;
            float bestCost = float.MaxValue;
            for (int i = 0; i < routes.Count; i++)
            {
                if (routes[i].Count == 0) return null;
                float cost = CostOf(routes[i]);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = routes[i];
                }
            }
            return best == null ? null : new ResearchWait(best, bestCost);
        }

        private sealed class ResearchWait
        {
            public ResearchWait(List<ResearchProjectDef> route, float cost)
            {
                Route = route;
                Cost = cost;
                Target = route[0];
            }

            public List<ResearchProjectDef> Route { get; }

            public float Cost { get; }

            /// <summary>The project the thing asks for by name: the first direct prerequisite still unfinished.</summary>
            public ResearchProjectDef Target { get; }

            /// <summary>"waits on Electricity research, which comes after Thermodynamics (not the research focus)".</summary>
            public string Text()
            {
                string text = "waits on " + Target.LabelCap + " research";
                var first = new List<string>();
                if (!Target.CanStartNow)
                {
                    for (int i = 1; i < Route.Count && first.Count < 2; i++)
                    {
                        if (Route[i].CanStartNow) first.Add(Route[i].LabelCap);
                    }
                    if (first.Count > 0) text += ", which comes after " + string.Join(" and ", first);
                }
                ResearchProjectDef? focus = Find.ResearchManager.CurrentProj;
                return text + (focus != null && Route.Contains(focus) ? " (" + focus.LabelCap + " is being studied now)" : " (not the research focus)");
            }
        }

        // ------------------------------------------------------------------------------------------------

        private static string Article(ThingDef def)
        {
            string label = def.label ?? def.defName;
            return ("aeiou".IndexOf(char.ToLowerInvariant(label[0])) >= 0 ? "an " : "a ") + label;
        }

        private static string Join(List<ThingDef> defs, string last)
        {
            var labels = new List<string>(defs.Count);
            for (int i = 0; i < defs.Count; i++) labels.Add(defs[i].label ?? defs[i].defName);
            if (labels.Count <= 1) return labels.Count == 0 ? "" : labels[0];
            return string.Join(", ", labels.GetRange(0, labels.Count - 1)) + last + labels[labels.Count - 1];
        }
    }

    /// <summary>
    /// The cause of an unmet era condition and the lever that starts it, in plain words a status line can carry
    /// after the reading: <see cref="Blocker"/> reads "waits on Electricity research (not the research focus)",
    /// <see cref="Lever"/> reads "a smithy can be placed from the town's build menu". Either may be null.
    /// </summary>
    public readonly struct EraConditionBlocker
    {
        public EraConditionBlocker(string? blocker, string? lever, string? key)
        {
            Blocker = blocker;
            Lever = lever;
            Key = key;
        }

        public static EraConditionBlocker None => default;

        /// <summary>What is in the way, lower-case first, no full stop.</summary>
        public string? Blocker { get; }

        /// <summary>The control that starts it, lower-case first, no full stop.</summary>
        public string? Lever { get; }

        /// <summary>The cause as a stable key ("research:Electricity", "demand"): what a stall letter is resent on
        /// a change of, so a change of research focus alone does not resend it.</summary>
        public string? Key { get; }
    }
}
