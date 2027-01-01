using System;
using System.Collections.Generic;

using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// The founders' camp is packed up as the families move into houses (backlog item 10). The dormitory is built to
    /// a bed for everyone no house sleeps (<see cref="SettlementConstructionInitiative"/>), and before this it was only
    /// ever not added to: a town of 34 at day 600 still stood among 105 beds, the founding band's forty of them empty
    /// in a compound nobody had slept in for years. A real camp's bedding is taken up and its timber reused once the
    /// households it sheltered have roofs of their own, with a few places kept for whoever arrives next.
    /// <para/>
    /// So each pass marks for deconstruction (as <see cref="SettlementClimate"/> marks a bed off a hearth's cell) the
    /// dormitory beds beyond a bed for every citizen no house sleeps plus <see cref="SpareBeds"/>, once no household
    /// is still waiting for its house (a camp is not struck around a family that lives in it). Only empty beds
    /// nobody has claimed are taken: one that somebody lies in, or that a pawn has reserved to sleep in, stays. The
    /// beds outside the compound go first, then the farthest from its middle, so what is left is a tidy camp at the
    /// centre. If newcomers arrive before a marked bed is taken down, it is unmarked, not taken down and built again.
    /// The compound's walls stand: they are the town's, not the camp's. If houses are lost, the dormitory is built
    /// back up to the need by the same initiative, as before.
    /// <para/>
    /// Translation, recorded in <c>docs/status.json</c> (building): RimWorld's player deconstructs a barracks by hand.
    /// Deterministic: the order is by position, nothing draws from <see cref="Sim.Rand"/>.
    /// </summary>
    public static class DormitoryPackUp
    {
        /// <summary>
        /// Dormitory places kept past the need, for a wanderer who joins or a couple between houses. Unsourced; pinned
        /// by a test that a housed town keeps this many and no more, not by the number.
        /// </summary>
        public const int SpareBeds = 2;

        /// <summary>Marks surplus dormitory beds to come down; returns how many it marked this pass.</summary>
        public static int Tick(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            int citizens = settlement.Citizens.Count;
            if (citizens == 0) return 0;
            int keep = Math.Max(0, citizens - DwellingUtility.HousedCitizens(settlement, map)) + SpareBeds;
            bool familyInCamp = FamilyStillInCamp(settlement, map);

            List<Thing> standing = new List<Thing>();
            List<Designation> packing = new List<Designation>();
            IReadOnlyList<Thing> beds = map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed);
            for (int i = 0; i < beds.Count; i++)
            {
                Thing bed = beds[i];
                // A house's beds are its household's, a care building's the sick's (CareBuildings): neither is the camp's.
                if (!bed.Spawned || DwellingUtility.DwellingAt(map, bed.Position) != null || CareBuildings.IsCareBed(bed)) continue;
                Designation? down = map.designationManager.DesignationOn(bed, PlayerDesignationDefOf.Deconstruct);
                if (down != null)
                {
                    // A bed marked off the dormitory hearth's cell (SettlementClimate) is not this pass's to unmark.
                    if (map.settlementCompound == null || !bed.OccupiedRect().Contains(map.settlementCompound.HearthCell)) packing.Add(down);
                }
                else standing.Add(bed);
            }
            int surplus = standing.Count - keep;
            if (surplus < 0)
            {
                // Newcomers, or a house lost: a bed still standing is unpacked before a new one is built.
                for (int i = 0; i < packing.Count && surplus < 0; i++, surplus++) map.designationManager.RemoveDesignation(packing[i]);
                return 0;
            }
            // The camp is struck once the families have moved out of it, not while one still lives there.
            if (surplus == 0 || familyInCamp) return 0;

            SettlementCompound? compound = map.settlementCompound;
            IntVec3 middle = compound != null ? new IntVec3((compound.Interior.minX + compound.Interior.maxX) / 2, 0, (compound.Interior.minZ + compound.Interior.maxZ) / 2) : new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
            standing.Sort((a, b) =>
            {
                bool aOut = compound == null || !compound.Interior.Contains(a.Position);
                bool bOut = compound == null || !compound.Interior.Contains(b.Position);
                if (aOut != bOut) return aOut ? -1 : 1;
                int byDistance = (b.Position - middle).LengthHorizontalSquared.CompareTo((a.Position - middle).LengthHorizontalSquared);
                if (byDistance != 0) return byDistance;
                int byX = a.Position.x.CompareTo(b.Position.x);
                return byX != 0 ? byX : a.Position.z.CompareTo(b.Position.z);
            });

            int marked = 0;
            for (int i = 0; i < standing.Count && marked < surplus; i++)
            {
                Thing bed = standing[i];
                if (InUse(map, bed)) continue;
                map.designationManager.AddDesignation(new Designation(new AI.LocalTargetInfo(bed), PlayerDesignationDefOf.Deconstruct));
                marked++;
            }
            return marked;
        }

        /// <summary>A household of the settlement with no habitable house of its own yet: it sleeps in the camp, and
        /// the camp is not taken down around it.</summary>
        private static bool FamilyStillInCamp(Settlement settlement, Map.Map map)
        {
            SortedDictionary<int, int> households = DwellingUtility.Households(settlement);
            if (households.Count == 0) return false;
            HashSet<int> housed = new HashSet<int>();
            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                if (dwellings[i].IsHabitable(map)) housed.Add(dwellings[i].householdId);
            }
            foreach (int household in households.Keys)
            {
                if (!housed.Contains(household)) return true;
            }
            return false;
        }

        /// <summary>Somebody lies in it, or has claimed it to sleep in.</summary>
        private static bool InUse(Map.Map map, Thing bed)
        {
            if (map.reservationManager.IsReserved(new AI.LocalTargetInfo(bed))) return true;
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(AI.BedUtility.GetSleepingSlotPos(bed));
            for (int i = 0; i < here.Count; i++)
            {
                if (here[i] is Pawns.Pawn) return true;
            }
            return false;
        }
    }
}
