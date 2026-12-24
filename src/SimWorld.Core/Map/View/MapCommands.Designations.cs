using System.Collections.Generic;
using System.Text;

using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Things;

namespace SimWorld.Map.View
{
    /// <summary>
    /// The designation half of <see cref="MapCommands"/>: <see cref="Designate(string, IReadOnlyList{IntVec3})"/>,
    /// <see cref="RemoveDesignations(string, IReadOnlyList{IntVec3})"/> and <see cref="SetSettlementInitiative"/>
    /// — RimWorld's designators (mine, chop, harvest, hunt, tame, slaughter, deconstruct, haul urgently) and the
    /// standing rule that says whether the settlement also does that work on its own initiative.
    ///
    /// <para/><b>The player's marks come first; the settlement fills in.</b> A pawn doing the matching kind of
    /// work takes the player's marks before anything the settlement decided for itself
    /// (<see cref="AI.WorkGiver_PlayerDesignated"/>), and with none it can reach falls back to the settlement's
    /// own initiative exactly as before. Switching an initiative off (<see cref="SetSettlementInitiative"/>)
    /// is "only do what I mark": the settlement stops, the marks are still worked — and a settlement told to
    /// hunt nothing it was not shown may go hungry. That is allowed; see <see cref="MapCommands"/>'s own rule on
    /// refusing only the impossible.
    ///
    /// <para/><b>Multi-cell, RimWorld's way.</b> A list of cells is a drag rectangle: for a cell designation
    /// (Mine) each cell is marked; for a thing designation every thing on each cell that can take the mark is
    /// marked (<c>Designator.DesignateMultiCell</c>). The cells that took nothing are reported by reason, so a
    /// host can say "6 marked to mine. Skipped: nothing to mine (3)."
    /// </summary>
    public static partial class MapCommands
    {
        /// <summary>
        /// Marks <paramref name="designationDefName"/> over <paramref name="cells"/> on the open settlement.
        /// <see cref="MapCommandOutcome.Done"/> when at least one mark was placed, the reason naming how many and
        /// why the rest were not; <see cref="MapCommandOutcome.NoChange"/> when every cell was already marked;
        /// otherwise <see cref="MapCommandOutcome.Refused"/> with the reasons. <see cref="MapCommandOutcome.UnknownDef"/>
        /// for a name that is no designation the player can place.
        /// </summary>
        public static MapCommandResult Designate(string designationDefName, IReadOnlyList<IntVec3> cells)
        {
            SimWorld.Map.Map? map = ResolveMap(out string? mapReason);
            if (map == null) return MapCommandResult.NoMap(mapReason!);
            DesignationDef? def = ResolvePlayerDesignation(designationDefName);
            if (def == null) return MapCommandResult.UnknownDef(designationDefName);
            if (cells == null || cells.Count == 0) return MapCommandResult.Refused("Nothing selected.");

            int placed = 0;
            var rejected = new List<KeyValuePair<string, int>>();
            for (int i = 0; i < cells.Count; i++)
            {
                int n = DesignatorUtility.DesignateCellOrThingsIn(def, cells[i], map, out string? refusal);
                placed += n;
                if (n == 0) Tally(rejected, refusal!);
            }
            return Summarise(def, placed, rejected);
        }

        /// <summary>
        /// Marks the one thing with <paramref name="thingId"/> (<c>PawnView.ThingId</c>/<c>ThingView.ThingId</c>) —
        /// "hunt that one". For a thing designation only; Mine is a cell designation and is refused here.
        /// Refused in the rule's own words ("Muffalo is not wild").
        /// </summary>
        public static MapCommandResult Designate(string designationDefName, int thingId)
        {
            SimWorld.Map.Map? map = ResolveMap(out string? mapReason);
            if (map == null) return MapCommandResult.NoMap(mapReason!);
            DesignationDef? def = ResolvePlayerDesignation(designationDefName);
            if (def == null) return MapCommandResult.UnknownDef(designationDefName);
            if (def.targetType != TargetType.Thing)
            {
                return MapCommandResult.Refused(def.LabelCap + " works on ground, not things.");
            }
            Thing? t = FindThingById(map, thingId);
            if (t == null) return MapCommandResult.Refused("Not found.");

            // Asked before the rule, not read back from its wording: a repeat changes nothing, which is no refusal.
            if (DesignatorUtility.MarkedByPlayer(def, t, map)) return MapCommandResult.NoChange(t.Label + " is already marked.");
            string? refusal = DesignatorUtility.TryDesignateThing(def, t, map);
            if (refusal == null) return MapCommandResult.Done(t.Label + " marked to " + def.label + ".");
            return MapCommandResult.Refused(AsSentence(refusal));
        }

        /// <summary>
        /// Removes <paramref name="designationDefName"/>'s marks — every kind when null — on
        /// <paramref name="cells"/> and on the things standing there, whoever placed them (RimWorld:
        /// <c>Designator_Cancel</c>). A mark the settlement placed may come back if its initiative still wants
        /// that work; <see cref="SetSettlementInitiative"/> is how to stop that.
        /// <see cref="MapCommandOutcome.NoChange"/> when nothing was marked there.
        /// </summary>
        public static MapCommandResult RemoveDesignations(string? designationDefName, IReadOnlyList<IntVec3> cells)
        {
            SimWorld.Map.Map? map = ResolveMap(out string? mapReason);
            if (map == null) return MapCommandResult.NoMap(mapReason!);
            DesignationDef? def = null;
            if (designationDefName != null)
            {
                def = ResolvePlayerDesignation(designationDefName);
                if (def == null) return MapCommandResult.UnknownDef(designationDefName);
            }
            if (cells == null || cells.Count == 0) return MapCommandResult.Refused("Nothing selected.");

            int removed = 0;
            for (int i = 0; i < cells.Count; i++) removed += DesignatorUtility.RemoveDesignationsIn(def, cells[i], map);
            return removed == 0
                ? MapCommandResult.NoChange("Nothing marked here.")
                : MapCommandResult.Done(removed + (removed == 1 ? " mark removed." : " marks removed."));
        }

        /// <summary>Removes the marks (of one kind, or every kind when null) on the thing with
        /// <paramref name="thingId"/>.</summary>
        public static MapCommandResult RemoveDesignations(string? designationDefName, int thingId)
        {
            SimWorld.Map.Map? map = ResolveMap(out string? mapReason);
            if (map == null) return MapCommandResult.NoMap(mapReason!);
            DesignationDef? def = null;
            if (designationDefName != null)
            {
                def = ResolvePlayerDesignation(designationDefName);
                if (def == null) return MapCommandResult.UnknownDef(designationDefName);
            }
            Thing? t = FindThingById(map, thingId);
            if (t == null) return MapCommandResult.Refused("Not found.");
            int removed = DesignatorUtility.RemoveDesignationsOn(def, t, map);
            return removed == 0
                ? MapCommandResult.NoChange(t.Label + " isn't marked.")
                : MapCommandResult.Done(t.Label + ": " + removed + (removed == 1 ? " mark removed." : " marks removed."));
        }

        /// <summary>
        /// Switches the open settlement's own initiative for one kind of designated work on or off —
        /// <c>Mine</c>, <c>CutPlant</c>, <c>Hunt</c> or <c>Tame</c>. Off: the settlement no longer does that work
        /// of its own accord (it withdraws its own Mine marks, cuts no plant it was not shown, hunts and tames
        /// nothing unmarked); the player's marks are still worked. On by default. Refused for a kind the
        /// settlement never does on its own (Slaughter, Deconstruct, HaulUrgently, HarvestPlant).
        /// </summary>
        public static MapCommandResult SetSettlementInitiative(string designationDefName, bool on)
        {
            SimWorld.Map.Map? map = ResolveMap(out string? mapReason);
            if (map == null) return MapCommandResult.NoMap(mapReason!);
            DesignationDef? def = ResolvePlayerDesignation(designationDefName);
            if (def == null) return MapCommandResult.UnknownDef(designationDefName);

            bool hasInitiative = false;
            IReadOnlyList<DesignationDef> kinds = MapViewSnapshot.InitiativeKinds;
            for (int i = 0; i < kinds.Count; i++) hasInitiative |= kinds[i] == def;
            if (!hasInitiative)
            {
                return MapCommandResult.Refused(def.LabelCap + " is only ever done where you mark.");
            }

            if (map.designationManager.SettlementInitiativeOn(def) == on)
            {
                return MapCommandResult.NoChange(on ? "Already automatic." : "Already only where marked.");
            }
            map.designationManager.SetSettlementInitiative(def, on);
            return MapCommandResult.Done(def.LabelCap + (on ? ": automatic." : ": only where marked."));
        }

        private static DesignationDef? ResolvePlayerDesignation(string? defName)
        {
            if (string.IsNullOrEmpty(defName)) return null;
            DesignationDef? def = DefDatabase<DesignationDef>.GetNamedSilentFail(defName);
            return def != null && DesignatorUtility.IsPlayerDesignation(def) ? def : null;
        }

        private static void Tally(List<KeyValuePair<string, int>> rejected, string reason)
        {
            for (int i = 0; i < rejected.Count; i++)
            {
                if (rejected[i].Key != reason) continue;
                rejected[i] = new KeyValuePair<string, int>(reason, rejected[i].Value + 1);
                return;
            }
            rejected.Add(new KeyValuePair<string, int>(reason, 1));
        }

        private static MapCommandResult Summarise(DesignationDef def, int placed, List<KeyValuePair<string, int>> rejected)
        {
            // Why the rest took nothing, each reason once with its count of cells: "nothing to mine (4), off the
            // map (2)". A single reason with nothing placed needs no count: the drag was all that.
            var why = new StringBuilder();
            for (int i = 0; i < rejected.Count; i++)
            {
                if (i > 0) why.Append(", ");
                why.Append(rejected[i].Key);
                if (placed > 0 || rejected.Count > 1) why.Append(" (").Append(rejected[i].Value).Append(')');
            }

            if (placed > 0)
            {
                string done = placed + " marked to " + def.label + ".";
                return MapCommandResult.Done(why.Length == 0 ? done : done + " Skipped: " + why + ".");
            }
            string reason = AsSentence(why.ToString());
            bool allAlready = rejected.Count == 1 && rejected[0].Key == DesignatorUtility.AlreadyMarked;
            return allAlready ? MapCommandResult.NoChange(reason) : MapCommandResult.Refused(reason);
        }

        private static string Cells(int n) => n + (n == 1 ? " cell" : " cells");
    }
}
