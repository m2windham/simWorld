using System;
using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// <b>A band without timber digs.</b> Which house plan a town raises, and when it gives up a house it cannot
    /// finish, read against what the town can actually lay hands on (huts lane; translation: citizen-initiated
    /// construction). Serves the first age, Sticks and stones, which every run passes through on its way to the
    /// Agrarian: its gate is "half the people sleep under their own roof", and the two plans it offers, the windbreak
    /// hut (timber walls) and the pit house (earth banks), want very different things of the land.
    ///
    /// <para/><b>Why</b> (huts lane, seed 99). On a nearly treeless map the played styles learned Windbreak shelters
    /// on day 66 and Pit dwellings on day 72. They started two windbreak huts, and the huts' walls stood as blueprints
    /// for logs that never came (wood on the map 0, trees 3 or 4) for the rest of the first age: 0 of 40 housed on day
    /// 120, the Agrarian age reached on days 194 to 249. The pit house, whose banks cost only digging, was known from
    /// day 72, but the two unfinished huts held both of <see cref="DwellingTuning.MaxUnderway"/>'s places and nothing
    /// ever let them go. The hands-off run happened to learn the pit house first, housed 30 of 30 by day 120 and left
    /// the age on day 85. Real peoples on open steppe and tundra, and the Plateau's and the plains' pit-house
    /// builders, did not wait on timber they did not have; they dug.
    ///
    /// <para/><b>What changes.</b>
    /// <list type="number">
    /// <item>A house going up whose remaining parts want more of some material than the town can get
    /// (<see cref="Obtainable"/>), and that is not yet mostly built (<see cref="MostlyBuiltWallShare"/>), is given up
    /// when the plan the town would raise now (<see cref="PlanToRaise"/>), at the same rung or newer, would want less of
    /// what is short (<see cref="GiveUpStalled"/>). It is pulled down as renewal pulls one down
    /// (<see cref="DwellingPlanner.Demolish"/>): its blueprints and frames are cancelled, a frame giving back what it was
    /// given, and what stands of it is deconstructed for its materials.</item>
    /// <item>A new house is raised in the plan of the newest era's own forms whose materials the town can get, rather
    /// than the newest plan alone (<see cref="PlanToRaise"/>).</item>
    /// <item>Before any plan is known, the stall text and the research agenda name the plan the town could build with
    /// what it has (<see cref="LeastShort"/>), not merely the one whose research is cheapest.</item>
    /// </list>
    ///
    /// <para/><b>What does not churn.</b> A house whose material is within reach stays, however slowly it rises. So does
    /// one with half its walls up, a finished house (repair is <see cref="DwellingPlanner.Repair"/>'s), one a household
    /// is moving into, a renewal's replacement (renewal prices its plan before it starts:
    /// <see cref="RenewalInitiative.Affordable"/>), and a heritage house. A house is only given up for a plan that
    /// wants strictly less of what is short and nothing else that is short, so the plan that replaces it is never given
    /// up for the one it replaced.
    ///
    /// <para/><b>Only the newest era's own forms compete.</b> A house of an era the town has moved past is renewal's
    /// first candidate (<see cref="RenewalInitiative.ErasBehind"/>), so raising one because the newest plan's timber is
    /// short would build it only to be pulled down. Between the windbreak hut and the pit house, both of the first age,
    /// that is no limit at all; between a Bronze-age town house and an Agrarian longhouse it keeps the town house, as
    /// before.
    ///
    /// <para/>RimWorld has no house plans to choose between: its player draws each wall in a stuff the map holds and
    /// cancels a blueprint nobody can finish (recalled). The settlement is the player here. Nothing here draws from
    /// <see cref="Rand"/>.
    /// </summary>
    public static class DwellingMaterials
    {
        /// <summary>The share of a house's walls that, once standing, keeps it going up whatever is short: past that
        /// the town has more in it than giving it up would save. Not sourced; it is
        /// <see cref="Dwelling.DisrepairWallShareStanding"/>'s line, where a house with its walls half up is counted a
        /// house. The tests pin a hut with one wall up as given up and one with most of them up as kept.</summary>
        public const float MostlyBuiltWallShare = Dwelling.DisrepairWallShareStanding;

        /// <summary>
        /// Units of <paramref name="material"/> the town can put on a site now: lying loose where the band can walk to
        /// it, carried by anyone on the map, held in the settlement's ledger (which issues to a site what it lacks,
        /// <see cref="Economy.SettlementBuildStock"/>), and, for a tree's wood, what the trees within reach that are
        /// ready to fell would give (a builder fells one for a site that wants logs: <see cref="WorkGiver_ConstructChopWood"/>).
        /// The first three are <see cref="SettlementConstructionInitiative.ReplanStalledSites"/>'s test; the trees are
        /// what makes timber "in reach" on a wooded map before anyone has cut a log.
        /// </summary>
        public static int Obtainable(Map.Map map, ThingDef material)
        {
            IntVec3? band = SettlementReach.BandCell(map);
            int units = AI.HuntingInitiative.SettlementFor(map)?.StoreCountOf(material) ?? 0;
            IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(material);
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].Spawned && SettlementReach.CanReach(map, band, stacks[i].Position)) units += stacks[i].stackCount;
            }
            IReadOnlyList<Pawns.Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Thing? carried = pawns[i].carryTracker?.CarriedThing;
                if (carried != null && ReferenceEquals(carried.def, material)) units += carried.stackCount;
            }
            IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            float fromTrees = 0f;
            for (int i = 0; i < plants.Count; i++)
            {
                if (!(plants[i] is Plant plant) || !plant.Spawned) continue;
                PlantProperties? props = plant.def.plant;
                if (props == null || !props.IsTree || !ReferenceEquals(props.harvestedThingDef, material) || !plant.HarvestableNow) continue;
                if (!SettlementReach.CanReach(map, band, plant.Position)) continue;
                fromTrees += props.harvestYield * plant.Growth * Director.DifficultyUtility.CropYieldFactor;
            }
            return units + (int)fromTrees;
        }

        /// <summary>What a new house of <paramref name="def"/> would cost on <paramref name="map"/> now, part by part in
        /// the stuff it would be planned in (<see cref="DwellingUtility.PartDef"/>), a stuff-made part with no choice in
        /// its default stuff, as <see cref="RenewalInitiative.Affordable"/> prices one.</summary>
        public static Dictionary<ThingDef, int> CostOf(Map.Map map, DwellingDef def, int bedsRequired = Dwelling.AllBeds)
        {
            var cost = new Dictionary<ThingDef, int>();
            var probe = new Dwelling(def, new CellRect(0, 0, def.Size.x, def.Size.z), Rot4.North) { bedsRequired = bedsRequired };
            foreach ((DwellingPartKind kind, IntVec3 _, Rot4 _) in probe.Parts) AddPartCost(map, probe, kind, cost);
            return cost;
        }

        /// <summary>What <paramref name="dwelling"/> still wants to stand whole: what each blueprint and frame of it
        /// still needs, and for a part with nothing standing or planned, what it would be planned in now.</summary>
        public static Dictionary<ThingDef, int> StillNeeded(Map.Map map, Dwelling dwelling)
        {
            var need = new Dictionary<ThingDef, int>();
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 _) in dwelling.Parts)
            {
                if (Dwelling.IsBuilt(map, kind, cell)) continue;
                Thing? site = SiteAt(map, cell);
                switch (site)
                {
                    case Blueprint bp:
                        foreach (ThingDefCountClass c in bp.TotalMaterialCost()) Add(need, c.thingDef, bp.ThingCountNeeded(c.thingDef));
                        break;
                    case Frame frame:
                        foreach (ThingDefCountClass c in frame.TotalMaterialCost()) Add(need, c.thingDef, frame.MaterialStillNeeded(c.thingDef));
                        break;
                    default:
                        AddPartCost(map, dwelling, kind, need);
                        break;
                }
            }
            return need;
        }

        /// <summary>
        /// The plan a new house is raised in: of the plans the civilization knows in the newest one's era (see the
        /// class remarks), the one that falls least short of what the town can get (<see cref="Obtainable"/>), the
        /// newer on a tie, so with everything in reach it is <see cref="DwellingUtility.PreferredDwellingDef"/>, as
        /// before. Null before any plan is known.
        /// </summary>
        public static DwellingDef? PlanToRaise(Map.Map map)
        {
            DwellingDef? newest = DwellingUtility.PreferredDwellingDef();
            if (newest == null) return null;
            IReadOnlyList<DwellingDef> ladder = DwellingUtility.Ladder;
            // The common case, and every later era's: one plan of the newest one's era is known, and it is the plan.
            if (!AnyOtherKnownInEra(ladder, newest)) return newest;
            DwellingDef best = newest;
            int bestShort = int.MaxValue;
            var held = new Dictionary<ThingDef, int>();
            for (int i = ladder.Count - 1; i >= 0; i--)
            {
                DwellingDef def = ladder[i];
                if (!def.IsResearchFinished || !ReferenceEquals(def.era, newest.era) || def.rung > newest.rung) continue;
                int shortBy = Shortfall(map, CostOf(map, def), 1, held);
                if (shortBy < bestShort)
                {
                    best = def;
                    bestShort = shortBy;
                }
            }
            return best;
        }

        private static bool AnyOtherKnownInEra(IReadOnlyList<DwellingDef> ladder, DwellingDef newest)
        {
            for (int i = 0; i < ladder.Count; i++)
            {
                if (!ReferenceEquals(ladder[i], newest) && ReferenceEquals(ladder[i].era, newest.era) && ladder[i].IsResearchFinished) return true;
            }
            return false;
        }

        /// <summary>
        /// Gives up every house going up that is stalled on a material the town cannot get, when the plan it would
        /// raise now (<see cref="PlanToRaise"/>), at the same rung or newer, wants less of what is short, nothing else
        /// that is short, and has a free plot to go on: the house is marked to come down
        /// (<see cref="Dwelling.beingDemolished"/>), which <see cref="DwellingPlanner.Demolish"/> carries out, and the
        /// planner raises the other plan in its place. Returns how many it gave up. See the class remarks.
        /// </summary>
        public static int GiveUpStalled(World.Settlement? settlement, Map.Map map)
        {
            SettlementCompound? compound = map.settlementCompound;
            if (compound == null) return 0;
            DwellingDef? plan = null;
            bool planRead = false;
            Dictionary<ThingDef, int>? held = null;
            List<Dwelling>? givenUp = null;
            ThingDef? shortOf = null;
            List<Dwelling> dwellings = compound.dwellings;
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (!MayBeGivenUp(map, d)) continue;
                if (!planRead)
                {
                    plan = PlanToRaise(map);
                    planRead = true;
                }
                if (plan == null || ReferenceEquals(plan, d.def) || plan.rung < d.def.rung) continue;
                held ??= new Dictionary<ThingDef, int>();
                ThingDef? stalledOn = BetterToRaise(map, StillNeeded(map, d), CostOf(map, plan, d.bedsRequired), held);
                if (stalledOn == null) continue;
                if (DwellingPlanner.TryFindPlot(map, compound, plan) == null) continue;
                d.beingDemolished = true;
                (givenUp ??= new List<Dwelling>()).Add(d);
                shortOf ??= stalledOn;
            }
            if (givenUp == null) return 0;

            string label = givenUp[0].def.label ?? givenUp[0].def.defName;
            string what = givenUp.Count == 1 ? "its half-built " + label : "its " + givenUp.Count + " half-built " + label + "s";
            string town = settlement?.name ?? "The town";
            Find.Storyteller.RecordChronicle(town + " gives up " + what + ": no " + (shortOf!.label ?? shortOf.defName)
                + " can be had for " + (givenUp.Count == 1 ? "it" : "them") + ", so it raises a " + (plan!.label ?? plan.defName) + " instead.");
            return givenUp.Count;
        }

        /// <summary>A house still going up that nothing else has a claim on: never finished, no household, not a
        /// renewal's replacement or a house being replaced, not heritage, not already coming down, and with less than
        /// <see cref="MostlyBuiltWallShare"/> of its walls standing.</summary>
        private static bool MayBeGivenUp(Map.Map map, Dwelling d)
        {
            if (d.beingDemolished || d.isHeritage || d.completedTick != Building.UnknownBuiltTick) return false;
            if (d.householdId != Pawns.Pawn_RelationsTracker.None || d.replacesId != 0 || d.replacedById != 0) return false;
            // A unit of a block is one household's share of a building its neighbours are rising in too: given up
            // alone it would leave a gap in the row (buildings lane B8).
            if (d.blockId != 0) return false;
            int walls = 0, standing = 0;
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 _) in d.Parts)
            {
                if (kind != DwellingPartKind.Wall) continue;
                walls++;
                if (Dwelling.IsBuilt(map, kind, cell)) standing++;
            }
            if (walls > 0 && standing >= walls * MostlyBuiltWallShare) return false;
            return !d.IsComplete(map);
        }

        /// <summary>
        /// The material <paramref name="still"/> is stalled on, when raising <paramref name="instead"/> would fall
        /// short of what the town can get by strictly less in all, and short of nothing <paramref name="still"/> is not
        /// already short of; otherwise null (nothing short, or no better). Of several short materials, the one short by
        /// most, the first in name order on a tie.
        /// </summary>
        internal static ThingDef? BetterToRaise(Map.Map map, Dictionary<ThingDef, int> still, Dictionary<ThingDef, int> instead, Dictionary<ThingDef, int> held)
        {
            int stillShort = 0;
            ThingDef? worst = null;
            int worstBy = 0;
            foreach (ThingDef material in Sorted(still.Keys))
            {
                int by = Math.Max(0, still[material] - Held(map, material, held));
                stillShort += by;
                if (by > worstBy)
                {
                    worst = material;
                    worstBy = by;
                }
            }
            if (worst == null) return null;
            int insteadShort = 0;
            foreach (ThingDef material in Sorted(instead.Keys))
            {
                int by = Math.Max(0, instead[material] - Held(map, material, held));
                if (by > 0 && (!still.TryGetValue(material, out int s) || s <= Held(map, material, held))) return null;
                insteadShort += by;
            }
            return insteadShort < stillShort ? worst : null;
        }

        /// <summary>
        /// Of <paramref name="plans"/>, the ones whose houses, one for every household of every settlement in
        /// <paramref name="settlements"/>, fall least short of what those towns can get (<see cref="Obtainable"/>). All
        /// of them when nothing is short or there is nothing to measure. For naming which plan's research a town
        /// waits on before it knows any (<see cref="Research.EraConditionBlockers"/>): on a treeless map the pit house,
        /// not the windbreak hut whose walls would wait on logs.
        /// </summary>
        public static List<DwellingDef> LeastShort(IReadOnlyList<DwellingDef> plans, IReadOnlyList<World.Settlement> settlements)
        {
            var best = new List<DwellingDef>();
            long bestShort = long.MaxValue;
            var held = new List<Dictionary<ThingDef, int>>();
            for (int s = 0; s < settlements.Count; s++) held.Add(new Dictionary<ThingDef, int>());
            for (int p = 0; p < plans.Count; p++)
            {
                long shortBy = 0;
                for (int s = 0; s < settlements.Count; s++)
                {
                    Map.Map? map = settlements[s].InteriorMap;
                    if (map == null) continue;
                    int households = Math.Max(1, DwellingUtility.Households(settlements[s]).Count);
                    shortBy += Shortfall(map, CostOf(map, plans[p]), households, held[s]);
                }
                if (shortBy < bestShort)
                {
                    best.Clear();
                    bestShort = shortBy;
                }
                if (shortBy == bestShort) best.Add(plans[p]);
            }
            return best;
        }

        /// <summary>How far <paramref name="times"/> of <paramref name="cost"/> falls short of what the town can get,
        /// in units summed over materials.</summary>
        private static int Shortfall(Map.Map map, Dictionary<ThingDef, int> cost, int times, Dictionary<ThingDef, int> held)
        {
            int shortBy = 0;
            foreach (KeyValuePair<ThingDef, int> kv in cost) shortBy += Math.Max(0, kv.Value * times - Held(map, kv.Key, held));
            return shortBy;
        }

        private static int Held(Map.Map map, ThingDef material, Dictionary<ThingDef, int> held)
        {
            if (!held.TryGetValue(material, out int n))
            {
                n = Obtainable(map, material);
                held[material] = n;
            }
            return n;
        }

        private static List<ThingDef> Sorted(IEnumerable<ThingDef> defs)
        {
            var list = new List<ThingDef>(defs);
            list.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
            return list;
        }

        private static void AddPartCost(Map.Map map, Dwelling dwelling, DwellingPartKind kind, Dictionary<ThingDef, int> into)
        {
            (ThingDef partDef, ThingDef? stuff) = DwellingUtility.PartDef(map, dwelling, kind);
            if (partDef.MadeFromStuff) stuff ??= GenStuff.DefaultStuffFor(partDef);
            List<ThingDefCountClass> list = partDef.CostListAdjusted(stuff);
            for (int i = 0; i < list.Count; i++) Add(into, list[i].thingDef, list[i].count);
        }

        private static void Add(Dictionary<ThingDef, int> into, ThingDef def, int count)
        {
            if (count <= 0) return;
            into[def] = (into.TryGetValue(def, out int c) ? c : 0) + count;
        }

        private static Thing? SiteAt(Map.Map map, IntVec3 cell)
        {
            if (!GenGrid.InBounds(cell, map)) return null;
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < here.Count; i++)
            {
                if ((here[i] is Blueprint || here[i] is Frame) && here[i].Position == cell) return here[i];
            }
            return null;
        }
    }
}
