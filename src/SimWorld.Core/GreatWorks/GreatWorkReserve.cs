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

        /// <summary>
        /// The rough stone the miners should dig for the great work under way on <paramref name="map"/>: for each stone
        /// material of the stage under way, what it still lacks, less the cut blocks and other rough stone the town
        /// already has to spare toward it (over <see cref="Keep"/>), in chunks of the one rock the town can quarry here
        /// (the first of the material's rough stones whose rock stands on the map). Read by
        /// <see cref="AI.MiningInitiative.MaterialsNeeded"/>, on top of what the town's sites and benches want, as
        /// <see cref="StockWanted"/> is read by the woodcutters. Real-life cathedral towns opened or leased a quarry
        /// for the fabric and kept it worked for decades; without this the levy waits on stone for ever, because the
        /// miners dig only for blueprints, frames and bills, and the work is none of them. Empty when no work is under
        /// way there, its stage wants no stone, or no rock it can use stands on the map.
        /// </summary>
        public static List<KeyValuePair<ThingDef, int>> RoughStoneWanted(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var wanted = new List<KeyValuePair<ThingDef, int>>();
            Sim.Game? game = Sim.Find.CurrentGame;
            GreatWorkProject? work = game?.GreatWorkIfBegun;
            if (work == null || work.State != GreatWorkState.Building) return wanted;
            World.Settlement? home = game!.HomeSettlement();
            if (!ReferenceEquals(home?.InteriorMap, map)) return wanted;
            GreatWorkDef? gw = work.Def;
            if (gw == null || work.Stage >= gw.stages.Count) return wanted;
            List<GreatWorkMaterial> materials = gw.stages[work.Stage].materials;
            for (int i = 0; i < materials.Count; i++)
            {
                GreatWorkMaterial m = materials[i];
                int lack = m.count - work.Delivered(i);
                if (lack <= 0 || m.rough.Count == 0) continue;
                ThingDef? quarried = QuarriedHere(map, m.rough);
                if (quarried == null) continue;
                for (int t = 0; t < m.things.Count; t++) lack -= Spare(map, home, m.things[t]);
                for (int t = 0; t < m.rough.Count; t++)
                {
                    if (!ReferenceEquals(m.rough[t], quarried)) lack -= Spare(map, home, m.rough[t]) * GreatWorkTuning.BlocksPerChunk;
                }
                if (lack <= 0) continue;
                wanted.Add(new KeyValuePair<ThingDef, int>(quarried, (lack + GreatWorkTuning.BlocksPerChunk - 1) / GreatWorkTuning.BlocksPerChunk));
            }
            return wanted;
        }

        /// <summary>The first of <paramref name="rough"/> that some rock on <paramref name="map"/> yields when mined, or null.</summary>
        private static ThingDef? QuarriedHere(Map.Map map, List<ThingDef> rough)
        {
            var yields = new HashSet<ThingDef>();
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.Building);
            for (int i = 0; i < buildings.Count; i++)
            {
                ThingDef d = buildings[i].def;
                if (d.mineable && d.mineableThing != null) yields.Add(d.mineableThing);
            }
            for (int i = 0; i < rough.Count; i++) if (yields.Contains(rough[i])) return rough[i];
            return null;
        }

        /// <summary>Units of <paramref name="def"/> the levy could take now: the ledger and the stacks in the town's
        /// keeping (<see cref="MayTake"/>), less what the town keeps back.</summary>
        private static int Spare(Map.Map map, World.Settlement? home, ThingDef def)
        {
            int held = home?.StoreCountOf(def) ?? 0;
            IReadOnlyList<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < things.Count; i++) if (MayTake(things[i], map)) held += things[i].stackCount;
            return Math.Max(0, held - Keep(map, def));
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
