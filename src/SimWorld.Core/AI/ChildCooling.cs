using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// A grown-up cools a small child in killing heat with wet cloths and fanning (backlog 94, Dec 28): the heat side
    /// of keeping a child warm (<see cref="KeptCloseUtility"/>), given by <see cref="WorkGiver_CoolChild"/>.
    /// <para/>
    /// <b>Why.</b> On the VeryHot hands-off run on seed 99 a baby died of heatstroke on day 8 lying in the shade at
    /// 47 C, while every adult around it lived. Shade and rest take 9 degrees off the air a body feels
    /// (<see cref="HeatRelief"/>), which left the baby at 38 against its safe 36: in the shade, at rest, and still
    /// cooking. The adults lived because their clothes widened their range by a few degrees; the baby wore nothing and
    /// nobody did anything for it.
    /// <para/>
    /// <b>The blueprint is real life.</b> What people without fans or ice have always done for a baby in a heat wave
    /// is wet it: a damp cloth over it, its skin sponged with water and fanned, laid in the coolest corner of the
    /// house. Public-health heat advice still says the same (sponge or bathe infants in lukewarm water, keep them out
    /// of the sun). It works because water drying off skin pulls the skin toward the wet-bulb temperature, which in
    /// dry heat is far below the air: 47 C at 15% humidity has a wet-bulb near 25 C. In humid heat the gain is much
    /// smaller. This port has no humidity, so <see cref="SpongedDegrees"/> is a middle figure between the two, this
    /// port's own and not a literal from any table; <c>ChildCoolingTests</c> pins the behaviour (a cooled child takes
    /// no heatstroke at 47 C in shade and a dressed one sheds it; an uncooled one gets worse), not the number. Water
    /// is assumed to be at hand: the settlement drinks, and a basin's worth is all this takes.
    /// <para/>
    /// <b>Not free.</b> The grown-up sits with the child, awake, for an hour at a time while the heat lasts, and does
    /// no other work. An exhausted grown-up is not sent; another takes over.
    /// </summary>
    public static class ChildCooling
    {
        /// <summary>Degrees off the air a child feels while somebody keeps it wet and fanned. Unsourced; see the
        /// class remarks.</summary>
        public const float SpongedDegrees = 12f;

        /// <summary>Whether somebody is at <paramref name="ward"/>'s side cooling it now.</summary>
        public static bool IsBeingCooled(Pawn ward)
        {
            if (!KeptCloseUtility.IsWard(ward)) return false;
            Map.Map? map = ward.Map;
            if (map == null) return false;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (IsCooling(pawns[i], ward)) return true;
            }
            return false;
        }

        /// <summary>Whether <paramref name="keeper"/> is at <paramref name="ward"/>'s side on the cooling job.</summary>
        public static bool IsCooling(Pawn keeper, Pawn ward)
        {
            if (!KeptCloseUtility.CanKeep(keeper, ward)) return false;
            Job? job = keeper.jobs?.curJob;
            if (job == null || job.def != ChildCoolingDefOf.CoolChild || !ReferenceEquals(job.targetA.Thing, ward)) return false;
            if ((keeper.Position - ward.Position).LengthHorizontalSquared > 2) return false;
            return keeper.jobs!.curDriver is JobDriver_CoolChild driver && driver.Cooling;
        }

        /// <summary>
        /// Whether <paramref name="ward"/> is in heat that harms it with nobody cooling it: the air it feels in its
        /// shade and rest is past its safe maximum, or it has heatstroke it cannot shed (that air is not below its
        /// comfortable maximum). Judged without the wet cloths, so a keeper whose cooling works stays on.
        /// </summary>
        public static bool IsInHarmfulHeat(Pawn ward)
        {
            if (!ward.Spawned || ward.Map == null || TemperatureDefOf.Heatstroke == null) return false;
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(ward);
            float felt = TemperatureInjuryUtility.AmbientTemperature(ward) - HeatRelief.ShadeAndRestDegrees(ward);
            if (felt > comfy.max + TemperatureInjuryUtility.SafeMargin) return true;
            return felt >= comfy.max && ward.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke) != null;
        }

        /// <summary>Somebody other than <paramref name="except"/> is cooling, or on the way to cool, <paramref name="ward"/>.</summary>
        public static bool SomeoneElseCools(Pawn ward, Pawn except)
        {
            IReadOnlyList<Pawn> pawns = ward.Map!.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn other = pawns[i];
                if (ReferenceEquals(other, except)) continue;
                Job? job = other.jobs?.curJob;
                if (job != null && job.def == ChildCoolingDefOf.CoolChild && ReferenceEquals(job.targetA.Thing, ward)) return true;
            }
            return false;
        }
    }

    /// <summary>The cool-a-child job. Its own class (CLAUDE.md); bound from <c>JobDefs_CoolChild.xml</c>.</summary>
    [DefOf]
    public static class ChildCoolingDefOf
    {
        public static JobDef CoolChild = null!;
    }
}
