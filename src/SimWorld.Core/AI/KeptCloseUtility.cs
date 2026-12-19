using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Stats;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// A small child kept warm against an adult's body: in the adult's bed, or held by an adult who has stopped
    /// to keep it warm (<see cref="WorkGiver_KeepChildWarm"/>). Kept close, the child shares the adult's
    /// clothing: the cold it feels is the air plus the cold insulation the adult wears
    /// (<see cref="WarmthFromKeeper"/>).
    /// <para/>
    /// <b>Why.</b> In the 600-day hands-off run on seed 99, every cold snap killed the town's babies and nobody
    /// else. Fourteen babies and three 3-year-olds froze across d118, d236 and d596, while the adults lived. The
    /// adults wore robes, and the babies wore nothing and lay alone in unheated beds at -10 C. A band short of wood
    /// had no hearth or fire anywhere, so <see cref="BabySafetyUtility"/> had no warmer bed to carry them to.
    /// People in that position have always done one thing: an infant sleeps against its mother, and in a hard
    /// frost it is carried inside her furs. A cold snap that the adults survive in their robes does not kill a
    /// baby held inside one.
    /// <para/>
    /// <b>Not harmless.</b> The warmth is the keeper's clothing, nothing else. A naked keeper adds nothing, so a
    /// town that has made no clothes still loses its babies. A robe (<c>Insulation_Cold</c> 12) lets a baby feel
    /// what a robed adult feels, and in cold that harms the adult it harms the baby too. Keeping a child warm also
    /// costs the keeper's working hours while the cold lasts.
    /// <para/>
    /// <b>RimWorld</b> has no such warmth. Its babies wear baby clothes and are carried to a safe crib or region
    /// (Biotech, <c>ChildcareUtility</c>, recalled, not read). This port has no baby clothes and, in its first
    /// era, often no warm room, so the warmth comes from the adult instead.
    /// </summary>
    public static class KeptCloseUtility
    {
        /// <summary>Below this age a downed child is small enough to be held (HumanlikeChild ends at 13).</summary>
        public const int WardMaxAgeYears = 13;

        /// <summary>A keeper is at least this old: a teenager or an adult.</summary>
        public const int KeeperMinAgeYears = 13;

        /// <summary>
        /// A child that cannot get itself warm: a baby (down by its life stage), or a child under
        /// <see cref="WardMaxAgeYears"/> who is downed. A child on its feet seeks warmth for itself
        /// (<see cref="JobGiver_SeekSafeTemperature"/>).
        /// </summary>
        public static bool IsWard(Pawn pawn)
        {
            if (pawn.Dead || !pawn.Spawned || pawn.health == null || !pawn.RaceProps.Humanlike) return false;
            if (pawn.health.LifeStageForcesDowned) return true;
            return pawn.Downed && pawn.ageTracker != null && pawn.ageTracker.AgeBiologicalYears < WardMaxAgeYears;
        }

        /// <summary>Someone who could keep <paramref name="ward"/> warm: a teenager or adult of its faction, on
        /// the same map, on their feet and in their right mind.</summary>
        public static bool CanKeep(Pawn keeper, Pawn ward)
        {
            if (ReferenceEquals(keeper, ward) || keeper.Dead || !keeper.Spawned || keeper.Downed) return false;
            if (!keeper.RaceProps.Humanlike || keeper.Map != ward.Map) return false;
            if (keeper.faction == null || !ReferenceEquals(keeper.faction, ward.faction)) return false;
            if (keeper.ageTracker == null || keeper.ageTracker.AgeBiologicalYears < KeeperMinAgeYears) return false;
            return !keeper.InMentalState;
        }

        /// <summary>The cold insulation <paramref name="keeper"/> wears: what a child held inside their clothes
        /// shares (the same sum <see cref="StatPart_ApparelStatOffset"/> takes off their own comfortable minimum).</summary>
        public static float WornColdInsulation(Pawn keeper)
        {
            if (keeper.apparel == null || KeptCloseDefOf.Insulation_Cold == null) return 0f;
            IReadOnlyList<ThingWithComps> worn = keeper.apparel.WornApparel;
            float sum = 0f;
            for (int i = 0; i < worn.Count; i++) sum += worn[i].GetStatValue(KeptCloseDefOf.Insulation_Cold);
            return sum > 0f ? sum : 0f;
        }

        /// <summary>
        /// Whether <paramref name="keeper"/> has <paramref name="ward"/> close against them now: asleep in the bed
        /// the ward lies in, or keeping it warm (<see cref="KeptCloseDefOf.KeepChildWarm"/>) beside it.
        /// </summary>
        public static bool IsKeeping(Pawn keeper, Pawn ward)
        {
            if (!CanKeep(keeper, ward)) return false;
            Thing? bed = ward.CurrentBed();
            if (bed != null && keeper.Asleep && ReferenceEquals(keeper.CurrentBed(), bed)) return true;
            Job? job = keeper.jobs?.curJob;
            if (job == null || job.def != KeptCloseDefOf.KeepChildWarm || !ReferenceEquals(job.targetA.Thing, ward)) return false;
            if ((keeper.Position - ward.Position).LengthHorizontalSquared > 2) return false;
            return keeper.jobs!.curDriver is JobDriver_KeepChildWarm driver && driver.Holding;
        }

        /// <summary>
        /// The degrees of warmth <paramref name="ward"/> gains from being kept close: the most cold insulation any
        /// keeper holding it wears (<see cref="IsKeeping"/>), or 0. Only the cold side uses it
        /// (<see cref="TemperatureInjuryUtility"/>): a body is no cooler for being held.
        /// </summary>
        public static float WarmthFromKeeper(Pawn ward)
        {
            if (!IsWard(ward)) return 0f;
            Map.Map? map = ward.Map;
            if (map == null) return 0f;
            float best = 0f;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn keeper = pawns[i];
                if (!IsKeeping(keeper, ward)) continue;
                float warmth = WornColdInsulation(keeper);
                if (warmth > best) best = warmth;
            }
            return best;
        }

        /// <summary>
        /// Whether <paramref name="ward"/> is in cold that harms it, counting the warmth of anyone already keeping it:
        /// the air is below its safe minimum, or it carries hypothermia it cannot shed (air below its comfortable
        /// minimum).
        /// </summary>
        public static bool IsInHarmfulCold(Pawn ward, float warmth)
        {
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(ward);
            float felt = TemperatureInjuryUtility.AmbientTemperature(ward) + warmth;
            if (felt < comfy.min - TemperatureInjuryUtility.SafeMargin) return true;
            return felt <= comfy.min && ward.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Hypothermia) != null;
        }

        /// <summary>Kin of <paramref name="ward"/>: a parent, or a member of its household.</summary>
        public static bool IsKin(Pawn keeper, Pawn ward)
        {
            if (ward.relations == null || keeper.relations == null) return false;
            int id = keeper.thingIDNumber;
            if (ward.relations.parentIdA == id || ward.relations.parentIdB == id) return true;
            return ward.relations.HasFamily && ward.relations.familyId == keeper.relations.familyId;
        }

        /// <summary>Somebody other than <paramref name="except"/> is already keeping, or on the way to keep,
        /// <paramref name="ward"/> warm.</summary>
        public static bool SomeoneElseKeeps(Pawn ward, Pawn except)
        {
            IReadOnlyList<Pawn> pawns = ward.Map!.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn other = pawns[i];
                if (ReferenceEquals(other, except)) continue;
                Job? job = other.jobs?.curJob;
                if (job != null && job.def == KeptCloseDefOf.KeepChildWarm && ReferenceEquals(job.targetA.Thing, ward)) return true;
            }
            return false;
        }
    }

    /// <summary>The keep-a-child-warm job and the stat it reads. Its own class (CLAUDE.md); bound from
    /// <c>JobDefs_KeepChildWarm.xml</c> and <c>StatDefs_Temperature.xml</c>.</summary>
    [DefOf]
    public static class KeptCloseDefOf
    {
        public static JobDef KeepChildWarm = null!;
        public static StatDef Insulation_Cold = null!;
    }
}
