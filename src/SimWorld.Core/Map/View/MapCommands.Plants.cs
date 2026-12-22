using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.Pawns;

namespace SimWorld.Map.View
{
    /// <summary>
    /// The change-what-a-field-grows half of <see cref="MapCommands"/>: <see cref="SetZonePlant"/> (RimWorld:
    /// <c>Verse.Command_SetPlantToGrow</c>, the gizmo on a selected growing zone). Its own file, the split
    /// <c>MapCommands.StandingRules.cs</c> keeps; see <see cref="MapCommands"/> for the shared discipline.
    ///
    /// <para/><b>Why it is needed (backlog item 55, from main's #98).</b> <see cref="MapCommands.MarkGrowingZone"/>
    /// lets the player paint a new field with a crop, but a field that already stands, above all the settlement's
    /// own food field and its comfrey field, could not be told to grow something else. A farmer decides what goes
    /// in each field every season; that is the lever.
    /// </summary>
    public static partial class MapCommands
    {
        /// <summary>
        /// Tells the <see cref="Zone_Growing"/> over <paramref name="anyCellInZone"/> to grow
        /// <paramref name="cropDefName"/> from now on: "grow this here instead". Plants already standing are not
        /// touched; sowers cut the wrong ones out as they already do and sow the new crop in their place.
        ///
        /// <para/>Refuses only: no map open; the cell off the map; no such def; a def with no plant properties;
        /// no growing zone at the cell. Naming the crop the zone already grows is
        /// <see cref="MapCommandOutcome.NoChange"/>.
        ///
        /// <para/><b>A crop nobody can sow yet is applied, and the result warns</b>, as RimWorld's
        /// <c>Command_SetPlantToGrow.WarnAsAppropriate</c> does ("NoGrowerCanPlant"): healroot asks Plants 8, and a
        /// player may plan for a sower who comes later.
        ///
        /// <para/><b>The settlement's own fields are handed over, not fought over.</b> The food field
        /// (<see cref="FarmingInitiative.FieldLabel"/>) and each crop-demand field (<see cref="CropDemandDef.fieldLabel"/>)
        /// are found by label and have their crop put back every pass, so a crop set on one would be undone within
        /// the hour. Setting one therefore adopts it: it takes the label a zone the player painted carries and is sown
        /// again if the settlement had paused it. The settlement lays out its own field afresh if it still needs one.
        /// The label is the whole of the record.
        /// </summary>
        public static MapCommandResult SetZonePlant(IntVec3 anyCellInZone, string cropDefName)
        {
            SimWorld.Map.Map? map = ResolveMap(out string? mapReason);
            if (map == null) return MapCommandResult.NoMap(mapReason!);

            if (!GenGrid.InBounds(anyCellInZone, map)) return MapCommandResult.OffMap(anyCellInZone);

            ThingDef? crop = ResolveThingDef(cropDefName);
            if (crop == null) return MapCommandResult.UnknownDef(cropDefName);
            if (crop.plant == null)
            {
                return MapCommandResult.Refused(crop.LabelCap + " cannot be grown — it has no plant properties.");
            }

            if (!(map.zoneManager.ZoneAt(anyCellInZone) is Zone_Growing zone))
            {
                return MapCommandResult.Refused("No growing zone stands at " + anyCellInZone + ".");
            }

            if (zone.plantDefToGrow == crop)
            {
                return MapCommandResult.NoChange("That field already grows " + crop.LabelCap + ".");
            }

            zone.plantDefToGrow = crop;
            bool adopted = IsSettlementField(zone.label);
            if (adopted)
            {
                zone.label = new Zone_Growing().label;
                zone.allowSow = true;
            }

            string? nobodyCanSow = WhyNobodyCanSow(map, crop);
            return MapCommandResult.Done(
                "That field now grows " + crop.LabelCap + " (" + Cells(zone.CellCount) + ")."
                + (adopted ? " It is yours now; the settlement will lay out its own if it still needs one." : "")
                + (nobodyCanSow != null
                    ? " " + nobodyCanSow + " The field will stay unsown until somebody can."
                    : ""));
        }

        /// <summary>
        /// The warning <see cref="SetZonePlant"/> gives when nobody on <paramref name="map"/> could sow
        /// <paramref name="crop"/> ("Nobody here can sow Comfrey yet: it needs Plants 8."), or null when somebody
        /// can. One sentence in one place, so the field's crop picker
        /// (<see cref="LeverCatalogue.SowableCrops"/>) and the command can never word it differently.
        /// </summary>
        internal static string? WhyNobodyCanSow(SimWorld.Map.Map map, ThingDef crop)
        {
            if (crop.plant == null || AnyoneCanSow(map, crop)) return null;
            return "Nobody here can sow " + crop.LabelCap
                + (crop.plant.sowMinSkill > 0 ? " yet: it needs Plants " + crop.plant.sowMinSkill + "." : " yet.");
        }

        /// <summary>The open settlement's map, or null with no game, no settlement open or no interior — the
        /// same resolution every command here makes.</summary>
        internal static SimWorld.Map.Map? OpenMap() => ResolveMap(out _);

        /// <summary>Whether <paramref name="label"/> names a field the settlement keeps for itself.</summary>
        private static bool IsSettlementField(string? label)
        {
            if (label == null) return false;
            if (label == FarmingInitiative.FieldLabel) return true;
            IReadOnlyList<CropDemandDef> demands = DefDatabase<CropDemandDef>.AllDefsListForReading;
            for (int i = 0; i < demands.Count; i++)
            {
                if (demands[i].fieldLabel == label) return true;
            }
            return false;
        }

        /// <summary>RimWorld's <c>WarnAsAppropriate</c> question, asked of the people on the map: could any of them
        /// sow this, by the same rule the sowing work giver applies.</summary>
        private static bool AnyoneCanSow(SimWorld.Map.Map map, ThingDef crop)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead || p.Downed || !p.RaceProps.Humanlike) continue;
                if (WorkGiver_GrowerSow.CanSow(p, crop)) return true;
            }
            return false;
        }
    }
}
