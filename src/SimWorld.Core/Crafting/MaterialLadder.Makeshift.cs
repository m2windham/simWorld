using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    public static partial class MaterialLadder
    {
        /// <summary>
        /// <b>A plank door for the hide flap, once there is timber</b> (hide doors lane, after backlog 113). Plans a
        /// replace-in-place blueprint in wood (<see cref="GenConstruct.PlaceReplacement"/>, as
        /// <see cref="UpgradeStanding"/> does for walls) over each of the settlement's own doors hung in a makeshift
        /// stuff (<see cref="MakeshiftStuff"/>: a hide flap or a woven mat), while wood is to spare. Returns how many
        /// it planned.
        ///
        /// <para/><b>Why.</b> A door is hung as a flap only because no wood could come to it
        /// (<see cref="ObtainableStuff.InsteadOf"/>). Nothing else renews a door: a house's renewal rebuilds it only
        /// with a newer rung, and <see cref="UpgradeBlueprints"/> touches blueprints, not built doors. So a town on a
        /// treeless steppe that later traded for logs, or whose felled land grew back, kept its flaps for good. A
        /// household that hung a hide because it had no planks fits a plank door once it has timber to spare, before
        /// anything finer, and a worn flap goes first.
        ///
        /// <para/><b>When.</b> Wood is to spare when the planner would hang a new door in wood today
        /// (<see cref="ObtainableStuff.WoodCanCome"/>) and the logs are in hand: loose or banked, less what every
        /// blueprint and frame already waits for (<see cref="Spare"/>), <see cref="RenewalTuning.MaterialReserve"/>
        /// times the door's cost over. Standing trees count for the first test, not the second: a town never plans
        /// to tear out a flap for timber it has not cut, and the stalled-site pass would call such a site off.
        /// Both are read again after every door planned, so each door is paid for before the next is planned.
        ///
        /// <para/><b>Never open.</b> The flap stands, keeps its doorway walkable and its room shut, until the frame
        /// over it is finished and the plank door is hung in the same moment (<see cref="Frame.CompleteConstruction"/>).
        /// A site whose logs never come is called off and the flap simply stays.
        ///
        /// <para/><b>How many.</b> At most <paramref name="maxUnderway"/> door replacements stand at once
        /// (<see cref="RenewalTuning.MaxUnderway"/>: one per fifteen citizens, at least one). The most worn door
        /// first (hit points over their most), then map order; no draw.
        ///
        /// <para/><b>Left alone.</b> A heritage door (the old quarter keeps its form), a door whose stuff the player
        /// named (<see cref="Building.Building.stuffChosenByPlayer"/>), a door marked to come down, and a door of a
        /// house being replaced or pulled down, whose renewal builds its own.
        /// </summary>
        public static int ReplaceMakeshiftDoors(Map.Map map, int maxUnderway)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            ThingDef wood = StuffDefOf.WoodLog;

            int underway = 0;
            var sites = new List<Thing>(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint));
            sites.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame));
            for (int i = 0; i < sites.Count; i++)
            {
                Building.Building? replacing = GenConstruct.ThingToReplace(sites[i]);
                if (replacing != null && GenConstruct.ReplaceTag(replacing.def) == "Door") underway++;
            }
            int budget = maxUnderway - underway;
            if (budget <= 0) return 0;

            var flaps = new List<Building.Building>();
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.Building);
            for (int i = 0; i < buildings.Count; i++)
            {
                if (!(buildings[i] is Building.Building b) || !b.Spawned || b.Faction == null) continue;
                if (b.isHeritage || b.stuffChosenByPlayer || b.Stuff == null) continue;
                if (GenConstruct.ReplaceTag(b.def) != "Door" || !MakeshiftStuff.IsMakeshift(b.Stuff, b.def)) continue;
                if (!GenStuff.CanMake(wood, b.def)) continue;
                if (map.designationManager.DesignationOn(b, PlayerDesignationDefOf.Deconstruct) != null) continue;
                Dwelling? house = DwellingUtility.DwellingAt(map, b.Position);
                if (house != null && (house.isHeritage || house.replacedById != 0 || house.beingDemolished)) continue;
                flaps.Add(b);
            }
            if (flaps.Count == 0) return 0;
            flaps.Sort((a, b) =>
            {
                float wa = (float)a.HitPoints / Math.Max(1, a.MaxHitPoints), wb = (float)b.HitPoints / Math.Max(1, b.MaxHitPoints);
                if (wa != wb) return wa.CompareTo(wb);
                return a.Position.x != b.Position.x ? a.Position.x.CompareTo(b.Position.x) : a.Position.z.CompareTo(b.Position.z);
            });

            int planned = 0;
            for (int i = 0; i < flaps.Count && planned < budget; i++)
            {
                Building.Building flap = flaps[i];
                if (!WoodToSpareFor(map, flap.def)) break;
                if (GenConstruct.PlaceReplacement(flap.def, wood, flap.Position, map) != null) planned++;
            }
            return planned;
        }

        /// <summary>Whether a whole <paramref name="def"/>'s worth of wood is to spare for a replacement: it can come
        /// (<see cref="ObtainableStuff.WoodCanCome"/>) and logs in hand cover it <see cref="RenewalTuning.MaterialReserve"/>
        /// times over what other sites claim (<see cref="Spare"/>).</summary>
        public static bool WoodToSpareFor(Map.Map map, ThingDef def)
        {
            ThingDef wood = StuffDefOf.WoodLog;
            if (!ObtainableStuff.WoodCanCome(map, def)) return false;
            int need = (int)Math.Ceiling(def.CostListCountFor(wood, wood) * RenewalTuning.MaterialReserve);
            return need > 0 && Spare(map, wood) >= need;
        }
    }
}
