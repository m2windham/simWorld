using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// The care family's buildings (buildings lane B4, <c>simworld/backlog.md</c> items 138-147): the healing house,
    /// the hospital and the general hospital (<c>Plans_Care.xml</c>), and what their beds are for.
    ///
    /// <para/><b>A care building's beds are kept for the sick.</b> Its beds are the town's ward: a casualty is carried
    /// there first (<see cref="RestUtility.FindCareBedFor"/>), and nobody healthy sleeps in one (only a
    /// <see cref="IsPatient"/> is offered one by <see cref="RestUtility.FindBedFor(Pawn, Pawn)"/>), so a bed is free when the next casualty comes in and the dormitory is sized as if the
    /// ward were not there (<see cref="IsCareBed"/> is read where the town counts its sleeping beds). That is the
    /// history: an asclepeion's incubation hall, a valetudinarium's wards, a Hôtel-Dieu's beds and a Victorian
    /// infirmary's were the sick's, never spare lodging. RimWorld's hospital beds are the same idea: a medical bed is
    /// refused to a colonist who is not a patient (<c>Building_Bed.Medical</c>, recalled).
    ///
    /// <para/>What a ward bed gives beyond a bed (<see cref="MedicalPractice.WardTendQualityOffset"/>, the ward's
    /// immunity factor) stays with the research that teaches it, as before: the building adds beds and a place for
    /// them, not a new bonus.
    /// </summary>
    public static class CareBuildings
    {
        /// <summary>Whether <paramref name="plan"/> is a care form: one whose layout holds ward beds.</summary>
        public static bool IsCarePlan(BuildingPlanDef plan) => plan.Count(PlanPartKind.WardBed) > 0;

        /// <summary>The care building whose walls hold <paramref name="cell"/>, or null.</summary>
        public static PublicBuilding? CareBuildingAt(Map.Map map, IntVec3 cell)
        {
            IReadOnlyList<PublicBuilding> all = CivicWorksInitiative.On(map);
            for (int i = 0; i < all.Count; i++)
            {
                PublicBuilding b = all[i];
                // The footprint first: it turns away almost every cell before the plan is walked.
                if (!b.footprint.Contains(cell) || !IsCarePlan(b.def)) continue;
                if (b.InteriorContains(cell)) return b;
            }
            return null;
        }

        /// <summary>Whether <paramref name="bed"/> (or a bed's blueprint or frame) stands inside a care building: a
        /// ward bed kept for the sick.</summary>
        public static bool IsCareBed(Thing? bed)
        {
            if (bed == null || !bed.Spawned || bed.Map == null) return false;
            return CareBuildingAt(bed.Map, bed.Position) != null;
        }

        /// <summary>Whether <paramref name="pawn"/> is someone a care bed is for: down from illness or injury (a baby
        /// lying down because it cannot walk yet is not), or in need of rest for their health
        /// (<see cref="HealthAIUtility.ShouldSeekMedicalRest"/>: a wound still healing, a disease not yet beaten). That
        /// test counts anybody downed, so it is asked only of someone standing.</summary>
        public static bool IsPatient(Pawn pawn) =>
            pawn.health.DownedOtherThanByAge || (!pawn.Downed && HealthAIUtility.ShouldSeekMedicalRest(pawn));

        /// <summary>How many of <paramref name="map"/>'s finished beds stand in care buildings.</summary>
        public static int CountCareBeds(Map.Map map)
        {
            int n = 0;
            IReadOnlyList<Thing> beds = map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed);
            for (int i = 0; i < beds.Count; i++)
            {
                if (IsCareBed(beds[i])) n++;
            }
            return n;
        }

        /// <summary>The way a ward bed faces in <paramref name="building"/>: its head on the <c>W</c> cell and its foot
        /// on the <c>b</c> behind it, toward the plan's back. A bed's footprint runs from its head the way it faces
        /// (<see cref="GenAdj.OccupiedRect"/>), and the plan's back is the way the building faces (North puts the back
        /// to the north, East to the east, as <see cref="PublicBuilding.CellAt"/> turns it), so the two are one.</summary>
        public static Rot4 WardBedRotation(PublicBuilding building) => building.rot;
    }

    /// <summary>
    /// Whether the town wants a care building (buildings lane B4): once it is the size the form asks
    /// (<see cref="BuildingPlanDef.minPopulation"/>, the initiative's gate) and has somebody to give the care, a
    /// citizen who can doctor now (<see cref="HealerUtility.CanDoctorNow"/>).
    ///
    /// <para/><b>Why the healer and not the sick.</b> Towns did not wait for an epidemic to build one. The asclepeion
    /// grew round its healer-priests, the Roman valetudinarium round the legion's medici, the Hôtel-Dieu round the
    /// nursing brothers and sisters who kept it, the voluntary hospital round its physicians and matron: the building
    /// housed care that already existed, for the steady trickle of sick and hurt any town of that size has. A ward
    /// with nobody to tend in it is a dormitory. So the size is the want, and the healer is the condition; the sick
    /// themselves come every season.
    /// </summary>
    public sealed class PlanWantWorker_Care : PlanWantWorker
    {
        public override bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def)
        {
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (!p.Dead && p.Spawned && ReferenceEquals(p.Map, map) && HealerUtility.CanDoctorNow(p)) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Fits a finished care building with its ward beds (buildings lane B4): a bed on every <c>W</c> spot, its foot on
    /// the <c>b</c> behind, in the stuff the town builds its dormitory beds in
    /// (<see cref="GenStuff.AffordableStuffFor(Map.Map, ThingDef)"/>). A bed lost to fire or a raid is planned
    /// again on the next daily pass. The seat (<c>s</c>) is the healer's place and stays open floor: the sim has no
    /// chair to put there, and the host draws it.
    /// </summary>
    public sealed class PlanFitOutWorker_Ward : PlanFitOutWorker
    {
        public override int FitOut(Settlement settlement, Map.Map map, PublicBuilding building)
        {
            int placed = 0;
            ThingDef bed = ConstructionThingDefOf.Bed;
            Rot4 rot = CareBuildings.WardBedRotation(building);
            foreach (IntVec3 cell in building.Spots(PlanPartKind.WardBed))
            {
                if (!GenGrid.InBounds(cell, map) || Dwelling.BedAt(map, cell) != null) continue;
                if (CivicWorksInitiative.TryPlace(map, bed, GenStuff.AffordableStuffFor(map, bed), cell, rot)) placed++;
            }
            return placed;
        }
    }
}
