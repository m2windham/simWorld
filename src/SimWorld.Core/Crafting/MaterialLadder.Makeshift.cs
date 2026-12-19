using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>The stuff category a renewed door is dressed stone in (<see cref="MaterialLadder.StoneToSpareFor"/>),
    /// bound in its own class rather than appended to <see cref="MaterialLadderDefOf"/>.</summary>
    [DefOf]
    public static class DoorStuffDefOf
    {
        public static StuffCategoryDef Stony = null!;
    }

    public static partial class MaterialLadder
    {
        /// <summary>
        /// <b>A plank door for the hide flap, once there is timber</b> (hide doors lane, after backlog 113). Plans a
        /// replace-in-place blueprint (<see cref="GenConstruct.PlaceReplacement"/>, as <see cref="UpgradeStanding"/>
        /// does for walls) over each of the settlement's own doors hung in a makeshift stuff
        /// (<see cref="MakeshiftStuff"/>: a hide flap or a woven mat), in the door stuff the town has to spare
        /// (<see cref="DoorStuffToSpareFor"/>): wood where wood can come, else dressed stone or a bulk metal. Returns
        /// how many it planned.
        ///
        /// <para/><b>Why.</b> A door is hung as a flap only because no wood could come to it
        /// (<see cref="ObtainableStuff.InsteadOf"/>). Nothing else renews a door: a house's renewal rebuilds it only
        /// with a newer rung, and <see cref="UpgradeBlueprints"/> touches blueprints, not built doors. So a town on a
        /// treeless steppe that later traded for logs, or whose felled land grew back, kept its flaps for good. A
        /// household that hung a hide because it had no planks fits a plank door once it has timber to spare, before
        /// anything finer, and a worn flap goes first.
        ///
        /// <para/><b>Where no wood can come</b> (treeless doors lane). On a treeless map the logs never come, and a
        /// town that later held hundreds of cut stone blocks (seed 99 held 490 at day 179) kept its flaps for good.
        /// Treeless peoples did not: Neolithic Orkney closed its doorways with stone slabs, and towns without timber
        /// built in what they had. So where wood cannot come the door is renewed in stone or iron the town holds to
        /// spare, on the same margin and pacing: see <see cref="DoorStuffToSpareFor"/>.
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
                ThingDef? stuff = DoorStuffToSpareFor(map, flap.def);
                if (stuff == null) break;
                if (GenConstruct.PlaceReplacement(flap.def, stuff, flap.Position, map) != null) planned++;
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
        /// <summary>
        /// The stuff a makeshift door (<paramref name="def"/>) is renewed in on <paramref name="map"/> now, or null to
        /// leave the flap for another day. In order:
        /// <list type="number">
        /// <item><b>Wood, where wood can come</b> (<see cref="ObtainableStuff.WoodCanCome"/>): the logs in hand to spare
        /// (<see cref="WoodToSpareFor"/>), and otherwise null, waiting for them. A town with timber to cut hangs a
        /// plank door, as households did wherever there was wood, before stone or iron.</item>
        /// <item><b>Dressed stone</b> (<see cref="StoneToSpareFor"/>), where no wood can come: the stone slab doors
        /// of Neolithic Orkney (Skara Brae, Barnhouse), and the stone doors of the treeless Hauran.</item>
        /// <item><b>A bulk metal</b> (<see cref="IronToSpareFor"/>), where no wood can come and no stone is to spare.</item>
        /// </list>
        /// No draw.
        /// </summary>
        public static ThingDef? DoorStuffToSpareFor(Map.Map map, ThingDef def)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (def == null) return null;
            ThingDef wood = StuffDefOf.WoodLog;
            if (GenStuff.CanMake(wood, def) && ObtainableStuff.WoodCanCome(map, def))
            {
                return WoodToSpareFor(map, def) ? wood : null;
            }
            return StoneToSpareFor(map, def) ?? IronToSpareFor(map, def);
        }

        /// <summary>
        /// The cut stone (Stony blocks) a door <paramref name="def"/> is renewed in
        /// where no wood can come: of the stones the town can build in, those it holds
        /// <see cref="RenewalTuning.MaterialReserve"/> times a door's cost over what other sites claim
        /// (<see cref="Spare"/>), the one it has most of, ties by defName. Null for none.
        ///
        /// <para/><b>Can build in.</b> A stone door is set with the craft that raises a stone wall, so it waits on the
        /// same gate as a wall of that stone (<see cref="Building.StoneWallMaterials.WallBuiltFrom"/>, Masonry): a
        /// town that cannot yet dress and fit stone hangs no stone door, whatever blocks a ruin or a trade left it.
        /// Masonry is a Bronze-age study that a town may learn ahead (seed 99 did, on day 170 of its Agrarian age), so
        /// before it the treeless town's flaps stay flaps. Most to spare, not toughest: a town builds in the stone it
        /// has, as Orkney built in its flagstone.
        /// </summary>
        public static ThingDef? StoneToSpareFor(Map.Map map, ThingDef def)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (def == null || !def.MadeFromStuff) return null;
            ThingDef? best = null;
            int bestSpare = 0;
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                ThingDef stuff = all[i];
                if (stuff.stuffProps?.categories == null || !stuff.stuffProps.categories.Contains(DoorStuffDefOf.Stony)) continue;
                if (!GenStuff.CanMake(stuff, def) || MakeshiftStuff.IsMakeshift(stuff, def)) continue;
                ThingDef? wall = StoneWallMaterials.WallBuiltFrom(stuff);
                if (wall == null || !wall.IsResearchFinished) continue;
                int need = ReserveOf(def, stuff);
                if (need <= 0) continue;
                int spare = Spare(map, stuff);
                if (spare < need) continue;
                if (best == null || spare > bestSpare || (spare == bestSpare && string.CompareOrdinal(stuff.defName, best.defName) < 0))
                {
                    best = stuff;
                    bestSpare = spare;
                }
            }
            return best;
        }

        /// <summary>
        /// The metal a door <paramref name="def"/> is renewed in where no wood can come and no stone is to spare: a bulk
        /// metal (<c>stuffProps.commonality</c> 1 or more: iron or steel) the town holds
        /// <see cref="RenewalTuning.MaterialReserve"/> times a door's cost over its own store of it
        /// (<see cref="MetalStore.Target"/>) and over what other sites claim (<see cref="Spare"/>), that no smithy is
        /// short of (<see cref="MetalWanted"/>) and no standing furnace bill takes in; the toughest, ties by defName.
        /// Null for none.
        ///
        /// <para/><b>Bulk metal only.</b> Copper and bronze were too dear for a household door: the bronze doors of
        /// antiquity hung on temples and palace gates (the Balawat gates, the Pantheon), and a town that cast bronze
        /// kept it for tools, vessels and wealth (<see cref="MetalStore"/>). Iron, once it was cheap, did go into
        /// doors: iron-plated and iron-bound doors, and the plain iron door of the industrial town. So a treeless town
        /// reaches a metal door only in the Iron age and after, and only with iron well beyond its keep.
        /// </summary>
        public static ThingDef? IronToSpareFor(Map.Map map, ThingDef def)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (def == null || !def.MadeFromStuff) return null;
            Dictionary<ThingDef, int>? smithyWants = null;
            ThingDef? best = null;
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                ThingDef stuff = all[i];
                if (stuff.stuffProps?.categories == null || !stuff.stuffProps.categories.Contains(MaterialLadderDefOf.Metallic)) continue;
                if (stuff.stuffProps.commonality < 1f) continue;
                if (!GenStuff.CanMake(stuff, def) || MakeshiftStuff.IsMakeshift(stuff, def)) continue;
                int need = ReserveOf(def, stuff);
                if (need <= 0 || Spare(map, stuff) - MetalStore.Target(map, stuff) < need) continue;
                smithyWants ??= MetalWanted(map);
                if (smithyWants.TryGetValue(stuff, out int stillShort) && stillShort > 0) continue;
                if (FeedsStandingSmelting(map, stuff)) continue;
                if (best == null || Toughness(stuff) > Toughness(best)
                    || (Toughness(stuff) == Toughness(best) && string.CompareOrdinal(stuff.defName, best.defName) < 0))
                {
                    best = stuff;
                }
            }
            return best;
        }

        /// <summary>A whole <paramref name="def"/>'s cost in <paramref name="stuff"/>, with renewal's
        /// <see cref="RenewalTuning.MaterialReserve"/>.</summary>
        private static int ReserveOf(ThingDef def, ThingDef stuff) =>
            (int)Math.Ceiling(def.CostListCountFor(stuff, stuff) * RenewalTuning.MaterialReserve);
    }
}
