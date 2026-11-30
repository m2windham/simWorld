using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Needs
{
    public enum RestCategory
    {
        Rested,
        Tired,
        VeryTired,
        Exhausted,
    }

    /// <summary>
    /// Sleep (RimWorld: <c>RimWorld.Need_Rest</c>). Falls while awake at a rate that eases as the pawn tires,
    /// rises while asleep by bed effectiveness. Time spent at zero drives exhaustion collapse.
    /// <para/>
    /// <see cref="Resting"/> reads <c>Pawn.Asleep</c>, which only the map path ever sets
    /// (<c>AI.JobGiver_GetRest</c> refuses a pawn with no map), so for the whole of this port's history a
    /// citizen off a map could only ever fall. <see cref="AbstractRest"/> is the other half — the mirror of
    /// <c>Needs.AbstractRecreation</c> and <c>Economy.SettlementLarder</c> — and both interval methods below
    /// end by calling it.
    /// </summary>
    public class Need_Rest : Need
    {
        public const float ThreshTired = 0.28f;
        public const float ThreshVeryTired = 0.14f;
        public const float BaseRestGainPerTick = 3.8E-05f;
        public const float BaseRestFallPerTick = 1.58333332E-05f;

        /// <summary>
        /// How much faster a real bed (<see cref="Building.ConstructionThingDefOf.Bed"/>, via
        /// <c>AI.JobDriver_LayDown</c>) rests a pawn than <see cref="lastRestEffectiveness"/>'s own bare-
        /// ground default of 1. RimWorld's ratio, not its literal: a bed rests at 1.0 against 0.8 on the ground
        /// or a sleeping spot (recalled from RimWorld's defs, not checked against its source), and this port's
        /// ground is 1, so a bed is 1.25. Pinned by tests asserting a bed rests a pawn faster than the ground
        /// rather than trusting this literal.
        /// <para/>It was 1.5, chosen only to sit above the ground, and that made a night in bed five hours: a
        /// band tired by 9 pm was up hauling from 2 am, and half of it was awake in the small hours on every
        /// night measured (<c>NightSleepTests</c>), which is the playtest's "hauling at midnight" again. At 1.25
        /// a night runs about six hours and the band is still in bed at 3 or 4 am.
        /// </summary>
        public const float BedRestEffectiveness = 1.25f;

        private int ticksAtZero;

        /// <summary>Effectiveness of the current bed; 1 for the ground. Set by the sleeping job.</summary>
        public float lastRestEffectiveness = 1f;

        public Need_Rest(Pawn pawn) : base(pawn)
        {
        }

        public RestCategory CurCategory
        {
            get
            {
                float level = CurLevel;
                if (level < 0.01f) return RestCategory.Exhausted;
                if (level < ThreshVeryTired) return RestCategory.VeryTired;
                if (level < ThreshTired) return RestCategory.Tired;
                return RestCategory.Rested;
            }
        }

        public int TicksAtZero => ticksAtZero;

        public bool Resting => pawn.Asleep;

        public float RestFallPerTick => BaseRestFallPerTick * RestFallFactor * pawn.RestFallFactorFromHealth;

        /// <summary>Tired pawns lose rest more slowly: ×0.7 tired, ×0.3 very tired, ×0.6 exhausted.</summary>
        public float RestFallFactor
        {
            get
            {
                switch (CurCategory)
                {
                    case RestCategory.Rested: return 1f;
                    case RestCategory.Tired: return 0.7f;
                    case RestCategory.VeryTired: return 0.3f;
                    default: return 0.6f;
                }
            }
        }

        public float RestGainPerTick => BaseRestGainPerTick * lastRestEffectiveness * pawn.RestRateMultiplier;

        public override void SetInitialLevel()
        {
            CurLevel = Rand.Range(0.9f, 1f);
        }

        /// <summary>
        /// A baby sleeps where it lies. It is down from birth (<see cref="Pawns.LifeStageDef.alwaysDowned"/>), so it
        /// takes no job, and every other road to sleep here is a job (<c>AI.JobDriver_LayDown</c>): its rest only
        /// ever fell, and the third playtest's babies read Rest 0% and Exhausted -20 for three years. RimWorld's
        /// babies sleep when tired, in a crib or bed if they lie in one and on the ground if not (recalled from
        /// Biotech, not checked here). So: asleep once tired, awake once rested, the same two points
        /// <c>AI.JobGiver_GetRest</c> and <c>AI.JobDriver_LayDown</c> use, at a bed's effectiveness when one stands
        /// under it.
        /// </summary>
        private void BabySleepInterval()
        {
            if (!pawn.Spawned || pawn.health == null || !pawn.health.LifeStageForcesDowned) return;
            if (pawn.Asleep)
            {
                if (CurLevel >= 0.999f) pawn.Asleep = false;
            }
            else if (CurCategory != RestCategory.Rested)
            {
                pawn.Asleep = true;
                lastRestEffectiveness = AI.RestUtility.InBed(pawn) ? BedRestEffectiveness : 1f;
            }
        }

        public override void NeedInterval()
        {
            BabySleepInterval();
            if (!IsFrozen)
            {
                if (Resting)
                {
                    CurLevel += RestGainPerTick * IntervalTicks;
                }
                else
                {
                    CurLevel -= RestFallPerTick * IntervalTicks;
                }
            }
            if (CurLevel < 0.0001f)
            {
                ticksAtZero += IntervalTicks;
            }
            else
            {
                ticksAtZero = 0;
            }

            // A citizen with no map has nowhere to lie down: every route to sleep in this port runs through
            // AI.JobGiver_GetRest, which returns null without one. See AbstractRest for what that cost and
            // why the call sits here rather than on a ticker of its own — this is already the one place per
            // pawn per interval that rest is thought about.
            AbstractRest.RestInterval(pawn, this);
        }

        /// <summary>O(1) bulk equivalent of <see cref="NeedInterval"/> (see the base class doc): holds the
        /// current resting/awake state and fall-rate category constant across <paramref name="elapsedTicks"/>.</summary>
        public override void NeedIntervalBulk(int elapsedTicks)
        {
            if (elapsedTicks <= 0) return;
            if (!IsFrozen)
            {
                if (Resting) CurLevel += RestGainPerTick * elapsedTicks;
                else CurLevel -= RestFallPerTick * elapsedTicks;
            }
            if (CurLevel < 0.0001f) ticksAtZero += elapsedTicks;
            else ticksAtZero = 0;
            AbstractRest.RestInterval(pawn, this);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ticksAtZero, "ticksAtZero");
            Scribe_Values.Look(ref lastRestEffectiveness, "lastRestEffectiveness", 1f);
        }
    }
}
