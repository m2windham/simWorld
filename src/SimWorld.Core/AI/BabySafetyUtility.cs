using System.Collections.Generic;
using SimWorld.Building;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// Bringing a baby to safety from the cold (RimWorld, Biotech: <c>ChildcareUtility</c> and
    /// <c>WorkGiver_BringBabyToSafety</c>, recalled, not read; the RimWorld wiki's Baby and Baby sleeping spot pages,
    /// read for the exposure3 lane: "any colonist (even those incapable of childcare or hauling) can try to bring the
    /// baby somewhere safe, like an available crib", and "If a crib's room is too hot or cold, colonists will try and
    /// place the baby in a safe area"). A baby cannot walk to warmth (<see cref="LifeStageDef.alwaysDowned"/>), so
    /// somebody has to carry it there; <see cref="WorkGiver_RescueDowned"/> is the carry, and this says when and to
    /// which bed.
    /// <para/>
    /// <b>Why.</b> The 600-day arc on 40/201 lost its babies to exposure in one way: a household still waiting for
    /// a house had a baby, the baby lay in the compound's dormitory, which no hearth ever heats, at a few degrees
    /// above freezing, and nobody moved it for three days, because the rescue only ever carries a patient home and it
    /// had no home. RimWorld's player would never leave a baby in an unheated barracks; here the settlement moves it.
    /// <para/>
    /// <b>Translation.</b> RimWorld looks for a crib or region whose temperature is safe for the baby. This port has
    /// beds rather than cribs and decides heat by the people in a house (<see cref="SettlementClimate"/>), so a bed is
    /// safe when the air at it is already comfortable for the baby, or when it stands in a finished house whose hearth
    /// has fuel to burn: the hearth answers whoever lies in that house, the guest baby too, so the room will be warmed
    /// for it. Its own household's house comes first, as it always has; another household's spare bed is the
    /// fallback, as a RimWorld colonist lays a baby in whichever crib is safe.
    /// </summary>
    public static class BabySafetyUtility
    {
        /// <summary>A baby lying, in a bed or on the ground, where it is not safe from the cold: the air is outside its
        /// comfortable range, and it is not in a bed a lit hearth will warm.</summary>
        public static bool NeedsMovingForTemperature(Pawn baby)
        {
            if (!IsBabyOnMap(baby)) return false;
            return !IsSafeFor(baby, baby.CurrentBed(), baby.Position);
        }

        /// <summary>A baby (down by its life stage, so it moves only when carried) spawned on a map.</summary>
        public static bool IsBabyOnMap(Pawn pawn) =>
            pawn.Spawned && pawn.Map != null && pawn.health != null && pawn.health.LifeStageForcesDowned;

        /// <summary>Whether <paramref name="bed"/> is safe for <paramref name="baby"/> to be laid in now.</summary>
        public static bool IsSafeBedFor(Pawn baby, Thing bed) => IsSafeFor(baby, bed, bed.GetSleepingSlotPos());

        /// <summary>
        /// The bed that is safe for <paramref name="baby"/>, nobody else lies in, and <paramref name="traveler"/> can
        /// reserve and reach, closest to its family first (<see cref="Belonging"/>): a bed of its own household's house,
        /// then one that is nobody's (the dormitory), then a vacant house's, and a neighbour's house only when nothing
        /// nearer its family is safe; the nearest (from the baby) within the first of those that has one. Null when
        /// there is none. Never the bed it lies in.
        /// <para/>
        /// Backlog item 10, part 2. This used to be the nearest safe bed whoever's it was, so whenever a baby's own
        /// house went cold with an empty hearth, or the dormitory of a household still waiting for a house cooled at
        /// night, the baby was carried into whichever neighbour's house happened to stand closest, and (see
        /// <see cref="HomecomingBedFor"/>) left there. An infant goes where its family is; a neighbour takes it in when
        /// its family has nowhere safe, as in a real hard frost, and that fallback (the exposure lanes' deaths) stands.
        /// </summary>
        public static Thing? SafeBedFor(Pawn baby, Pawn traveler)
        {
            Map.Map? map = baby.Map;
            if (map == null || traveler.Map != map) return null;
            Thing? current = baby.CurrentBed();
            bool tooWarm = IsTooWarm(baby);
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            // Backlog 120: the baby's comfort and each house's warmth are asked once per search, not once per bed; nothing
            // they read changes while the beds are walked, so every bed gets the answer it got before.
            var houses = new Dictionary<Dwelling, bool?>();
            Thing? best = null;
            int bestRank = int.MaxValue;
            int bestDistSq = int.MaxValue;
            IReadOnlyList<Thing> beds = map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed);
            for (int i = 0; i < beds.Count; i++)
            {
                Thing bed = beds[i];
                if (!bed.Spawned || ReferenceEquals(bed, current) || bed.IsBurning()) continue;
                Dwelling? house = DwellingUtility.DwellingOfBed(bed);
                int rank = Belonging(baby, house);
                if (rank > bestRank) continue;
                int distSq = (bed.Position - baby.Position).LengthHorizontalSquared;
                if (rank == bestRank && distSq >= bestDistSq) continue;
                if (!IsSafeFor(baby, bed, bed.GetSleepingSlotPos(), comfy, house, houses)) continue;
                // Out of a room that is only too warm, a baby goes where the air is comfortable now, never to a cold bed
                // on the promise of a hearth (WillWarm): see IsTooWarm.
                if (tooWarm && !comfy.Includes(RotUtility.AmbientTemperatureAt(map, bed.GetSleepingSlotPos()))) continue;
                if (!map.reservationManager.CanReserve(traveler, bed)) continue;
                if (RestUtility.OccupiedByAnother(bed, baby)) continue;
                if (!Reachability.CanReach(traveler, bed, PathEndMode.OnCell)) continue;
                best = bed;
                bestRank = rank;
                bestDistSq = distSq;
            }
            return best;
        }

        /// <summary>How close a bed stands to <paramref name="baby"/>'s family, lower first: see <see cref="SafeBedFor"/>.</summary>
        internal const int OwnHouse = 0, NobodysBed = 1, VacantHouse = 2, NeighboursHouse = 3;

        /// <summary>
        /// Whose <paramref name="bed"/> is, seen from <paramref name="baby"/>: its own household's house
        /// (<see cref="OwnHouse"/>), no house at all, the dormitory every household without a house shares
        /// (<see cref="NobodysBed"/>), a house no household lives in (<see cref="VacantHouse"/>), or another household's
        /// (<see cref="NeighboursHouse"/>).
        /// </summary>
        internal static int Belonging(Pawn baby, Thing bed) => Belonging(baby, DwellingUtility.DwellingOfBed(bed));

        /// <summary><see cref="Belonging(Pawn, Thing)"/> for a bed whose house (<see cref="DwellingUtility.DwellingOfBed"/>)
        /// the caller has already found.</summary>
        private static int Belonging(Pawn baby, Dwelling? house)
        {
            if (house == null) return NobodysBed;
            if (house.householdId == Pawn_RelationsTracker.None) return VacantHouse;
            int family = baby.relations?.familyId ?? Pawn_RelationsTracker.None;
            return family != Pawn_RelationsTracker.None && house.householdId == family ? OwnHouse : NeighboursHouse;
        }

        /// <summary>
        /// Where a <paramref name="baby"/> lodged in a house not its family's (a neighbour's, or a vacant one) is
        /// carried back to once its family's side is fit for it again, though it is in no danger where it lies: a bed
        /// closer to its family (<see cref="Belonging"/>) whose air is comfortable now and at least
        /// <see cref="WarmerByAtLeast"/> above the baby's comfortable minimum, so a dormitory only just warm enough is
        /// not where it is carried at dusk to be carried out again an hour later. Null when it lies in its own house or
        /// the dormitory, or nowhere closer to its family is fit. Its own house, when safe, comes before this
        /// (<see cref="WorkGiver_RescueDowned"/>).
        /// <para/>
        /// Backlog item 10, part 2: a baby taken into a neighbour's house on a cold night stayed there, because a baby
        /// lying safe in any bed was never moved unless its own house was ready. A household still waiting for a house
        /// had no such house, so its baby spent the rest of its infancy in the neighbours' bed. In life the family
        /// fetches it in the morning: it sleeps where its parents do.
        /// </summary>
        public static Thing? HomecomingBedFor(Pawn baby, Pawn traveler)
        {
            Map.Map? map = baby.Map;
            if (map == null || traveler.Map != map) return null;
            Thing? current = baby.CurrentBed();
            if (current == null) return null;
            int lodged = Belonging(baby, current);
            if (lodged <= NobodysBed) return null;
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            Thing? best = null;
            int bestRank = int.MaxValue;
            int bestDistSq = int.MaxValue;
            IReadOnlyList<Thing> beds = map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed);
            for (int i = 0; i < beds.Count; i++)
            {
                Thing bed = beds[i];
                if (!bed.Spawned || ReferenceEquals(bed, current) || bed.IsBurning()) continue;
                int rank = Belonging(baby, bed);
                if (rank >= lodged || rank > bestRank) continue;
                int distSq = (bed.Position - baby.Position).LengthHorizontalSquared;
                if (rank == bestRank && distSq >= bestDistSq) continue;
                float air = RotUtility.AmbientTemperatureAt(map, bed.GetSleepingSlotPos());
                if (!comfy.Includes(air) || air < comfy.min + WarmerByAtLeast) continue;
                if (!map.reservationManager.CanReserve(traveler, bed)) continue;
                if (RestUtility.OccupiedByAnother(bed, baby)) continue;
                if (!Reachability.CanReach(traveler, bed, PathEndMode.OnCell)) continue;
                best = bed;
                bestRank = rank;
                bestDistSq = distSq;
            }
            return best;
        }

        /// <summary>
        /// How much warmer than where a cold baby lies a bed must be before it is carried there when no bed is safe
        /// (<see cref="WarmestBedFor"/>). Not sourced: RimWorld's fallback takes the best temperature it can find
        /// (recalled, not read), with no margin anyone has quoted. The margin is this port's. Without one, two rooms
        /// cooling at nearly the same rate would have the baby carried back and forth between them. Beds in one room
        /// share its air, so a baby is never moved within a room. The behaviour, not the value, is pinned by
        /// WarmthTests.
        /// </summary>
        public const float WarmerByAtLeast = 2f;

        /// <summary>
        /// The warmest bed a cold <paramref name="baby"/> could be carried to when no bed is safe
        /// (<see cref="SafeBedFor"/> found none). The bed must be at least <see cref="WarmerByAtLeast"/> warmer than
        /// where the baby lies now and no hotter than its safe maximum. Nobody else may lie in it, and
        /// <paramref name="traveler"/> must be able to reserve and reach it. Ties go to the nearest bed. Null when
        /// nowhere is warmer.
        /// <para/>
        /// RimWorld (Biotech) carries a baby in danger from the cold to a safe region if there is one. If not, it
        /// takes the region with the best temperature it can find (<c>ChildcareUtility.SafePlaceForBaby</c>, recalled,
        /// not read). The wiki says only that colonists "will try and place the baby in a safe area" (Baby sleeping
        /// spot, read). Here the places are beds. Before this, a baby with no safe bed anywhere was left where it lay,
        /// or carried home to a house as cold as the one it left. In the 600-day 40/201 arc on integ-r15, six babies
        /// froze in their own beds in houses a late quake had opened, the night after it. The dormitory still had air.
        /// </summary>
        public static Thing? WarmestBedFor(Pawn baby, Pawn traveler)
        {
            Map.Map? map = baby.Map;
            if (map == null || traveler.Map != map) return null;
            if (IsTooWarm(baby)) return null; // warmer is the wrong way for a baby that is too warm
            Thing? current = baby.CurrentBed();
            float tooHot = TemperatureInjuryUtility.SafeTemperatureRange(baby).max;
            float atLeast = RotUtility.AmbientTemperatureAt(map, baby.Position) + WarmerByAtLeast;
            Thing? best = null;
            float bestAir = float.MinValue;
            int bestDistSq = int.MaxValue;
            IReadOnlyList<Thing> beds = map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed);
            for (int i = 0; i < beds.Count; i++)
            {
                Thing bed = beds[i];
                if (!bed.Spawned || ReferenceEquals(bed, current) || bed.IsBurning()) continue;
                float air = RotUtility.AmbientTemperatureAt(map, bed.GetSleepingSlotPos());
                if (air < atLeast || air > tooHot || air < bestAir) continue;
                int distSq = (bed.Position - baby.Position).LengthHorizontalSquared;
                if (air == bestAir && distSq >= bestDistSq) continue;
                if (!map.reservationManager.CanReserve(traveler, bed)) continue;
                if (RestUtility.OccupiedByAnother(bed, baby)) continue;
                if (!Reachability.CanReach(traveler, bed, PathEndMode.OnCell)) continue;
                best = bed;
                bestAir = air;
                bestDistSq = distSq;
            }
            return best;
        }

        /// <summary>
        /// A baby lying where the air is above its comfortable maximum: a room a hearth has run warm. RimWorld moves a
        /// baby out of a crib's room that is too hot to a safe area; it never trades heat for frost. Before, the only
        /// bed asked for was one "safe" by <see cref="IsSafeFor"/>, which counts a cold bed in a house whose hearth will
        /// be lit (<see cref="SettlementClimate.WillWarm"/>), and a fallback that looked for warmer beds still. So a
        /// baby in a home at 28 C was carried to a neighbour's bed at -3 C, and back when that was cold, all winter
        /// (BabyShelterTests' hard winter, once the woodcutters' hours shifted who was free to carry it). A mother
        /// lets the fire die down or moves the baby to a room that is comfortable now, nothing else.
        /// </summary>
        private static bool IsTooWarm(Pawn baby) =>
            RotUtility.AmbientTemperatureAt(baby.Map!, baby.Position) > TemperatureInjuryUtility.ComfortableTemperatureRange(baby).max;

        /// <summary>
        /// Whether <paramref name="baby"/> is safe lying at <paramref name="cell"/> (in <paramref name="bed"/>, if any).
        /// Comfortable air is safe; cold air is safe only in a bed a fuelled hearth will warm. Warm air is safe while it
        /// is short of the heat that hurts (<see cref="TemperatureInjuryUtility.SafeTemperatureRange"/>: heatstroke
        /// accrues only past it) and the baby is not already recovering from heatstroke, which it sheds only in
        /// comfortable air.
        /// <para/>
        /// Backlog item 10: before, any air above the baby's comfortable maximum (26 C) counted as unsafe, so every hot
        /// afternoon a baby was carried out of its own house to a cooler neighbour's bed and left there; in the 600-day
        /// seed-2025 arc a fifth of the hourly samples found a baby in another family's bed, most of them with its own
        /// house merely warm. A family does not hand its infant to the neighbours on a summer day: the baby stays home
        /// and is moved only when the heat would harm it. Cold is unchanged: a baby takes hypothermia it cannot shed
        /// below its comfortable minimum, and the exposure lanes' rules for it stand.
        /// </summary>
        private static bool IsSafeFor(Pawn baby, Thing? bed, IntVec3 cell) =>
            IsSafeFor(baby, bed, cell, TemperatureInjuryUtility.ComfortableTemperatureRange(baby), null, null);

        /// <summary><see cref="IsSafeFor(Pawn, Thing, IntVec3)"/> with the baby's comfortable range in hand. Within a search
        /// over beds, <paramref name="houses"/> holds the houses already asked about
        /// (<see cref="SettlementClimate.WillWarm(Map.Map, Thing, Dwelling, Dictionary{Dwelling, bool?})"/>) and
        /// <paramref name="house"/> is the bed's, already found; a lone ask (null) looks the house up only if it needs it.</summary>
        private static bool IsSafeFor(Pawn baby, Thing? bed, IntVec3 cell, FloatRange comfy, Dwelling? house,
            Dictionary<Dwelling, bool?>? houses)
        {
            Map.Map map = baby.Map!;
            float air = RotUtility.AmbientTemperatureAt(map, cell);
            if (comfy.Includes(air)) return true;
            if (air > comfy.max)
                return air <= TemperatureInjuryUtility.SafeTemperatureRange(baby).max
                    && baby.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke) == null;
            if (bed == null) return false;
            return SettlementClimate.WillWarm(map, bed, houses == null ? DwellingUtility.DwellingOfBed(bed) : house, houses);
        }
    }
}
