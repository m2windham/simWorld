using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// <b>The ledger feeds the fires</b>: what the generators, hearths and other fuel burners a watched settlement has
    /// switched on are short of, and the map does not hold, <see cref="SettlementStockInitiative"/> issues out of
    /// <see cref="Settlement.Stores"/> onto the map beside them, where a hauler stokes them as RimWorld's do
    /// (<see cref="WorkGiver_Refuel"/>, <see cref="WorkGiver_RefuelLitAndEmpty"/>).
    ///
    /// <para/><b>Why.</b> RimWorld has no ledger: a colony's logs lie in its stockpiles and a hauler carries them to
    /// the generator. Here whatever rests in storage is banked (<see cref="SettlementStockInitiative.BankStoredGoods"/>),
    /// which keeps fuel on the map only while something burning wants it. Wood banked before then could never come
    /// back. Every town in the Dec 1 600-day games reached Industrial and built wood-fired generators, and they stood
    /// cold beside the woodpile: seed 2025 had 4 generators holding 13 of 300 fuel and 128 blackouts at day 600 with
    /// 62k logs in its ledger; seed 102 made 0 W against 700 W asked. The bill half of the crossing is
    /// <see cref="SettlementBillStock"/>, the building half <see cref="SettlementBuildStock"/>; this is the fuel half.
    ///
    /// <para/><b>What a real town does.</b> A boiler house keeps a stack of fuel beside the firebox: enough to fill it
    /// and a day's burning besides, so the stoker is never waiting on the woodyard. That is the bound here. For each
    /// burner switched on, or asked to be (a generator the grid has just called on), the fuel wanted is what fills its
    /// tank plus <see cref="ReserveDays"/> of its own burn. Against that sum stands every unit of that fuel lying on the
    /// map, less what blueprints and frames there still wait for, so a builder's logs are not counted twice. The
    /// shortfall, no more than the ledger holds, is put down beside the burners that want it, nearest first, on cells
    /// the band can walk to. The next pass sees it on the map and issues nothing until it is burned. A burner switched
    /// off for the summer wants nothing, and banking takes its stack back once nothing burning wants that fuel.
    ///
    /// <para/><b>Why beside the burner and not in the granary.</b> Bills land beside their bench for the same reason:
    /// the stoker's walk is the fire's down time. Left loose, the stack is outside any stockpile, so banking leaves it
    /// alone; a hauler who carries it to storage puts it back under <c>FuelWanted</c>'s guard.
    ///
    /// <para/><b>Deterministic.</b> Burners in thing-id order, fuels by the ledger's count then defName, cells in
    /// <see cref="GenRadial"/>'s fixed pattern; no draw.
    /// </summary>
    public static class SettlementFuelStock
    {
        /// <summary>Days of a burner's own consumption kept beside it beyond a full tank. Unsourced: a day's fuel by
        /// the firebox is the stoker's habit, and one day is the smallest stack that rides out the refuel trigger
        /// (<see cref="CompProperties_Refuelable.autoRefuelPercent"/>) without the burner running dry while the
        /// hauler walks. Pinned by a test on behaviour, not on this number.</summary>
        public const float ReserveDays = 1f;

        /// <summary>Issues what the switched-on burners on <paramref name="map"/> are short of; returns the units
        /// issued.</summary>
        public static int IssueFuelFromStores(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (settlement.Stores.Count == 0) return 0;
            IntVec3? band = SettlementReach.BandCell(map);
            if (band == null) return 0;

            List<(ThingWithComps Burner, ThingDef Fuel, int Wants)> burners = BurnersWanting(settlement, map);
            if (burners.Count == 0) return 0;

            // Per fuel, what every burner wants against what the map already holds for them.
            var wanted = new SortedDictionary<string, (ThingDef Def, int Count)>(StringComparer.Ordinal);
            for (int i = 0; i < burners.Count; i++)
            {
                ThingDef def = burners[i].Fuel;
                wanted[def.defName] = (def, (wanted.TryGetValue(def.defName, out (ThingDef Def, int Count) had) ? had.Count : 0) + burners[i].Wants);
            }

            int issued = 0;
            foreach ((ThingDef def, int count) in wanted.Values)
            {
                int free = MaterialLadder.OnMap(map, def) - SitesStillNeed(map, def);
                int short_ = Math.Min(count - Math.Max(0, free), settlement.StoreCountOf(def));
                if (short_ <= 0) continue;

                // Down beside each burner in turn, each up to its own want, until the shortfall is placed.
                for (int i = 0; i < burners.Count && short_ > 0; i++)
                {
                    if (!ReferenceEquals(burners[i].Fuel, def)) continue;
                    int placed = PlaceBeside(def, Math.Min(short_, burners[i].Wants), map, burners[i].Burner, band.Value);
                    // Debit in the same step that spawns, as every crossing of the ledger does.
                    settlement.AddStore(def, -placed);
                    issued += placed;
                    short_ -= placed;
                }
            }
            return issued;
        }

        /// <summary>
        /// Fuel burned per day by every burner on <paramref name="map"/> switched on now, by fuel: the settlement's
        /// standing draw on its woodpile. For whoever sizes how much wood to cut (a stock target counts this beside what
        /// building takes). A burner whose filter allows several fuels is counted against the one it will burn
        /// (<see cref="BurnFuel"/>): coal where the town can come by coal, so a coal town stops felling for its boilers.
        /// </summary>
        public static Dictionary<ThingDef, float> DailyBurn(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var burn = new Dictionary<ThingDef, float>();
            Settlement? settlement = null;
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (!(buildings[i] is ThingWithComps building) || !building.Spawned) continue;
                CompRefuelable? tank = building.GetComp<CompRefuelable>();
                if (tank == null || !FlickUtility.WantsToBeOn(building) || tank.Props.consumeFuelOnlyWhenUsed) continue;
                ThingDef? fuel = BurnFuel(map, tank, settlement ??= AI.HuntingInitiative.SettlementFor(map));
                if (fuel == null) continue;
                burn.TryGetValue(fuel, out float had);
                burn[fuel] = had + tank.Props.fuelConsumptionRate;
            }
            return burn;
        }

        /// <summary>
        /// What the miners should keep dug of each mined fuel (coal) for the burners on <paramref name="map"/> that burn
        /// it (<see cref="BurnFuel"/>): every such burner switched on tops up its tank and keeps a season of its burn in
        /// the coal yard, the same <see cref="Building.WoodStock.ReserveDays"/> the woodpile keeps for the fires that
        /// burn wood. <see cref="AI.MiningInitiative"/> counts it as a need, so a seam is dug as the boilers want it and
        /// no faster. Empty on a map whose burners burn no mined fuel, so a town without coal mines as before.
        /// </summary>
        public static Dictionary<ThingDef, int> MinedFuelWanted(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var wanted = new Dictionary<ThingDef, int>();
            Settlement? settlement = null;
            bool looked = false;
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (!(buildings[i] is ThingWithComps building) || !building.Spawned) continue;
                CompRefuelable? tank = building.GetComp<CompRefuelable>();
                if (tank == null || !FlickUtility.WantsToBeOn(building) || !HasMinedFuel(tank)) continue;
                if (!looked) { settlement = AI.HuntingInitiative.SettlementFor(map); looked = true; }
                ThingDef? fuel = BurnFuel(map, tank, settlement);
                if (fuel == null || !AI.MiningInitiative.IsMinedYield(fuel)) continue;
                float season = tank.Props.consumeFuelOnlyWhenUsed ? 0f : tank.Props.fuelConsumptionRate * Building.WoodStock.ReserveDays;
                int wants = (int)Math.Ceiling(Math.Max(0f, tank.TargetFuelLevel - tank.Fuel) + season - 0.0001f);
                if (wants <= 0) continue;
                wanted.TryGetValue(fuel, out int had);
                wanted[fuel] = had + wants;
            }
            return wanted;
        }

        private static bool HasMinedFuel(CompRefuelable tank)
        {
            foreach (ThingDef def in tank.Props.fuelFilter.AllowedThingDefs)
            {
                if (AI.MiningInitiative.IsMinedYield(def)) return true;
            }
            return false;
        }

        /// <summary>Every spawned burner of the settlement's that is switched on or asked to be, with the fuel it would
        /// take from the ledger and the units it wants: a full tank plus <see cref="ReserveDays"/> of its burn. A
        /// standby burner switched off (<see cref="CompProperties_Refuelable.refuelWhileSwitchedOff"/>) wants a full
        /// tank only.</summary>
        private static List<(ThingWithComps, ThingDef, int)> BurnersWanting(Settlement settlement, Map.Map map)
        {
            var list = new List<(ThingWithComps, ThingDef, int)>();
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (!(buildings[i] is ThingWithComps building) || !building.Spawned) continue;
                CompRefuelable? tank = building.GetComp<CompRefuelable>();
                if (tank == null || building.IsBurning()) continue;
                CompFlickable? flick = building.GetComp<CompFlickable>();
                bool burning = flick == null || flick.SwitchIsOn || flick.WantSwitchOn;
                if (!burning && !tank.Props.refuelWhileSwitchedOff) continue;

                ThingDef? fuel = LedgerFuel(settlement, map, tank);
                if (fuel == null) continue;
                // On standby it burns nothing, so it wants its tank full and no day's burn beside it.
                float reserve = !burning || tank.Props.consumeFuelOnlyWhenUsed ? 0f : tank.Props.fuelConsumptionRate * ReserveDays;
                int wants = (int)Math.Ceiling(tank.TargetFuelLevel - tank.Fuel + reserve - 0.0001f);
                if (wants <= 0) continue;
                list.Add((building, fuel, wants));
            }
            list.Sort((a, b) => a.Item1.thingIDNumber.CompareTo(b.Item1.thingIDNumber));
            return list;
        }

        /// <summary>The fuel <paramref name="tank"/> burns that the ledger issues: the one it will burn
        /// (<see cref="BurnFuel"/>) when the ledger holds any, otherwise the one it holds most of (ties by defName); null
        /// when it holds none.</summary>
        private static ThingDef? LedgerFuel(Settlement settlement, Map.Map map, CompRefuelable tank)
        {
            ThingDef? preferred = BurnFuel(map, tank, settlement);
            if (preferred != null && settlement.StoreCountOf(preferred) > 0) return preferred;
            ThingDef? best = null;
            int bestCount = 0;
            foreach (ThingDef def in tank.Props.fuelFilter.AllowedThingDefs)
            {
                int held = settlement.StoreCountOf(def);
                if (held <= 0) continue;
                if (best == null || held > bestCount || (held == bestCount && string.CompareOrdinal(def.defName, best.defName) < 0))
                {
                    best = def;
                    bestCount = held;
                }
            }
            return best;
        }

        /// <summary>
        /// The fuel <paramref name="tank"/> burns where its filter allows more than one (backlog 32): a mined fuel, coal,
        /// when the town can come by it (some on the map or in <paramref name="settlement"/>'s ledger, or a seam a miner
        /// can reach); otherwise the first fuel no miner digs (wood), else the first allowed, each in defName order.
        /// <para/>Why coal first: a boiler house stoked with coal where coal could be dug, because a ton of it carries
        /// about twice the heat of a ton of seasoned wood and a seam yields far more than a stand of trees (Britain's
        /// collieries fed its engines from the 1700s; wood-fired boilers lasted where forest was cheap and coal far,
        /// as on American river steamers until the 1850s). Fuel here counts in units, as RimWorld's
        /// <c>CompRefuelable</c> does, so coal's advantage is the seam's yield (<c>MineableCoal</c>), not a heat value.
        /// A town with no coal to be had burns wood exactly as before.
        /// </summary>
        internal static ThingDef? BurnFuel(Map.Map map, CompRefuelable tank, Settlement? settlement)
        {
            IEnumerable<ThingDef> allowed = tank.Props.fuelFilter.AllowedThingDefs;
            ThingDef? mined = null, cut = null, any = null;
            foreach (ThingDef def in allowed)
            {
                if (any == null || string.CompareOrdinal(def.defName, any.defName) < 0) any = def;
                if (!AI.MiningInitiative.IsMinedYield(def))
                {
                    if (cut == null || string.CompareOrdinal(def.defName, cut.defName) < 0) cut = def;
                    continue;
                }
                if (mined != null && string.CompareOrdinal(def.defName, mined.defName) > 0) continue;
                if (MaterialLadder.OnMap(map, def) > 0 || (settlement != null && settlement.StoreCountOf(def) > 0)
                    || MaterialLadder.HasReachableVein(map, def))
                    mined = def;
            }
            return mined ?? cut ?? any;
        }

        /// <summary>What the blueprints and frames on <paramref name="map"/> still wait for of <paramref name="def"/>:
        /// those units on the map are a builder's, not the stoker's.</summary>
        private static int SitesStillNeed(Map.Map map, ThingDef def)
        {
            int need = 0;
            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                if (blueprints[i] is Blueprint bp) need += Math.Max(0, bp.ThingCountNeeded(def));
            }
            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] is Frame frame) need += Math.Max(0, frame.MaterialStillNeeded(def));
            }
            return need;
        }

        /// <summary>Spawns up to <paramref name="count"/> of <paramref name="def"/> on free standable cells nearest
        /// <paramref name="burner"/> that the band can walk to, never above the def's stack limit. Returns the units
        /// placed.</summary>
        private static int PlaceBeside(ThingDef def, int count, Map.Map map, Thing burner, IntVec3 band)
        {
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            int remaining = count;
            int placed = 0;
            for (int i = 0; i < pattern.Count && remaining > 0; i++)
            {
                IntVec3 cell = burner.Position + pattern[i];
                if (!GenGrid.InBounds(cell, map) || !GenGrid.Standable(cell, map)) continue;
                if (burner.OccupiedRect().Contains(cell) || HoldsItem(map, cell)) continue;
                if (!map.reachability.CanReachCells(band, cell)) continue;

                int stack = Math.Min(remaining, Math.Max(1, def.stackLimit));
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = stack;
                GenSpawn.Spawn(thing, cell, map);
                remaining -= stack;
                placed += stack;
            }
            return placed;
        }

        private static bool HoldsItem(Map.Map map, IntVec3 c)
        {
            foreach (Thing t in map.thingGrid.ThingsAt(c))
            {
                if (t.def.category == ThingCategory.Item) return true;
            }
            return false;
        }
    }
}
