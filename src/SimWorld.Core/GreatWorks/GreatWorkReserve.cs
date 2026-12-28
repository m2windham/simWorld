using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.GreatWorks
{
    /// <summary>
    /// What the great work may take from the town, and what it leaves alone (<see cref="GreatWorkProject"/>'s levy).
    ///
    /// <para/><b>The problem.</b> The levy took every log and stone the town had: its ledger, then any loose stack on
    /// the map nobody had reserved, wherever it lay. A town that began its monument in summer handed its winter
    /// firewood to the walls, and a log a woodcutter had just dropped at the forest's edge went into the work before
    /// anybody had carried it home.
    ///
    /// <para/><b>The blueprint is real life.</b> A medieval town paid for its church out of what it could spare. The
    /// fabric fund took gifts and surplus, never the wood a household had stacked for the winter or the stone already
    /// set aside to mend the town wall. And the masons drew from the town's yards and stores, not from a log lying in
    /// the woods. So:
    /// <list type="bullet">
    /// <item><description><b>Only from the town's own keeping:</b> the ledger, a stockpile, or the home area. A stack
    /// out in the fields is not the town's to hand over until somebody brings it in. (This port has no forbidding of
    /// single stacks; the home area and the stockpiles are the player's say over what is the town's.)</description></item>
    /// <item><description><b>Never what the town keeps</b> (<see cref="Keep"/>): what its blueprints and frames still
    /// need, what its fires need to fill their tanks with a spare, and a season's burn of every fire that is lit or
    /// that heats, lit or not. The heaters count when cold in summer because winter comes back: the reserve is for the
    /// coming cold days, not for today. A cooler switched off for the winter does not count.</description></item>
    /// </list>
    /// When the reserve stops the levy, the work waits (<see cref="GreatWorkWait.Reserve"/>) and says so in plain
    /// words, and it starts again as soon as the woodcutters have cut past what the town keeps.
    ///
    /// <para/>The season is the same <see cref="WoodStock.ReserveDays"/> the woodcutters stock toward, so the felling
    /// and the levy agree on what the town keeps. Nothing here draws from <see cref="Sim.Rand"/>.
    /// </summary>
    public static class GreatWorkReserve
    {
        /// <summary>
        /// Units of <paramref name="def"/> the town keeps back from the great work: its sites' lack, its fires' want
        /// (<see cref="WorkGiver_ConstructChopWood.FuelWanted"/>), and a season of what its lit fires and all its
        /// heaters burn a day (<see cref="ColdDaysBurn"/>). Zero for a material nothing builds with or burns.
        /// </summary>
        public static int Keep(Map.Map map, ThingDef def)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (def == null) throw new ArgumentNullException(nameof(def));
            int keep = WoodStock.SitesLack(map, def) + WorkGiver_ConstructChopWood.FuelWanted(map, def);
            keep += (int)Math.Ceiling(ColdDaysBurn(map, def) * WoodStock.ReserveDays);
            return keep;
        }

        /// <summary>
        /// What the town's fires burn a day of <paramref name="def"/> in the cold days: every burner of it that is
        /// switched on now, and every heater whether or not it is lit today. A burner that burns only while it is used
        /// (a forge, a stove at its bill) is left out, as <see cref="Economy.SettlementFuelStock.DailyBurn"/> leaves it.
        /// </summary>
        public static float ColdDaysBurn(Map.Map map, ThingDef def)
        {
            float burn = 0f;
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (!(buildings[i] is ThingWithComps building) || !building.Spawned) continue;
                CompRefuelable? tank = building.GetComp<CompRefuelable>();
                if (tank == null || tank.Props.consumeFuelOnlyWhenUsed || !tank.Props.fuelFilter.Allows(def)) continue;
                if (!FlickUtility.WantsToBeOn(building) && !Heats(building)) continue;
                burn += tank.Props.fuelConsumptionRate;
            }
            return burn;
        }

        /// <summary>A burner that warms the air around it (a hearth, a campfire, a stove), not one that cools it.</summary>
        private static bool Heats(ThingWithComps building)
        {
            CompHeatPusher? pusher = building.GetComp<CompHeatPusher>();
            return pusher != null && pusher.Props.heatPerSecond > 0f;
        }

        /// <summary>
        /// How much <paramref name="def"/> the woodcutters should hold for the great work under way on
        /// <paramref name="map"/>: what the town keeps (<see cref="Keep"/>) and, on top, what the stage under way still
        /// lacks of it. Zero when no work is under way there or its stage needs none of it. Read by
        /// <see cref="WoodStock.Target"/>, so the town fells timber for its monument as a real town cut timber for its
        /// church, beyond its firewood; without it the reserve would leave the work waiting on wood for ever, because the
        /// woodcutters stop at the town's own wants.
        /// </summary>
        public static int StockWanted(Map.Map map, ThingDef def)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            Sim.Game? game = Sim.Find.CurrentGame;
            GreatWorkProject? work = game?.GreatWorkIfBegun;
            if (work == null || work.State != GreatWorkState.Building) return 0;
            int lack = work.StillNeeded(def);
            if (lack <= 0) return 0;
            if (!ReferenceEquals(game!.HomeSettlement()?.InteriorMap, map)) return 0;
            return Keep(map, def) + lack;
        }

        /// <summary>Whether the levy may take from <paramref name="stack"/>: spawned, not claimed by anybody, and in the
        /// town's keeping (a stockpile that holds it, or the home area).</summary>
        public static bool MayTake(Thing stack, Map.Map map)
        {
            if (stack == null || !stack.Spawned || stack.stackCount <= 0) return false;
            if (map.reservationManager.IsReserved(stack)) return false;
            return HaulAIUtility.IsInValidStorage(stack) || map.areaManager.Home[stack.Position];
        }
    }
}
