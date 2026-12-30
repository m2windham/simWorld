using System;
using System.Collections.Generic;
using SimWorld.Sim;

namespace SimWorld.Pawns
{
    /// <summary>
    /// A pawn's age and life stage (RimWorld: <c>Verse.Pawn_AgeTracker</c>). Biological ticks drive
    /// <see cref="CurLifeStage"/> and, through it, the body-size/health-scale/hunger-rate factors <see cref="Pawn"/>
    /// reads; chronological ticks are the same clock unless something later (cryptosleep, time dilation) decouples
    /// them — nothing does yet, so both simply advance together every tick.
    /// </summary>
    public class Pawn_AgeTracker : IExposable
    {
        private readonly Pawn pawn;

        public long ageBiologicalTicks;
        public long ageChronologicalTicks;

        // ---- Life stage cache ----
        //
        // CurLifeStageIndex used to scan the race's life-stage list on every read, and it is read constantly:
        // Pawn.HealthScale reads it, so the per-tick death check in Pawn_HealthTracker.ShouldBeDead paid for a
        // list scan on every pawn on every tick (docs/perf/baseline.md §2 — health is 75.4% of per-pawn cost).
        // Cached here with the exact tick the next stage begins, so the steady state is one long comparison.
        // Not serialized: it is derived from ageBiologicalTicks and rebuilt on demand after load.
        private int cachedLifeStageIndex = -2;          // -2 = not computed; -1 = race defines no stages
        private long lifeStageValidFromTicks = long.MaxValue;
        private long lifeStageValidUntilTicks = long.MinValue;

        // Re-entrancy guard for the life-stage notification below. Notifying re-derives the pawn's downed/dead
        // state, and doing that reads HealthScale, which reads CurLifeStage, which lands back in the property
        // that started this. The cache is already written by then so the inner read is answered from it and
        // cannot recurse further — but without this flag the *notification* would fire a second time from
        // inside itself. Not serialized: it is only ever true inside one call.
        private bool notifyingLifeStage;

        // ---- Hidden lifespan budget (death from age) ----
        //
        // Deliberate design, not an oversight: this pawn's age of death is rolled once (RollLifespanBudget,
        // called from PawnGenerator — cheaper than a per-tick mortality roll across a large population, and
        // trivially save-compatible) and lives ONLY here, as a private field. Nothing above this tracker may
        // read it: no DiesOnTick, no YearsRemaining, no public accessor of any kind — only the boolean
        // ShouldDieOfAge(), which FamilyManager's demography sweep evaluates periodically, and the mutator
        // AdjustLifespan(), which nutrition, injury, disease and (the era hook) medical-technology research can
        // call. A player who could read "this pawn dies on tick N" would experience mortality as a countdown;
        // hiding it is what keeps it emergent instead — see docs/research/epoch-inspiration.md §5 and the task
        // brief this module was built from. long.MaxValue is the "never rolled" sentinel: a pawn built directly
        // (`new Pawn(def, name)`, not through PawnGenerator — most of this codebase's own tests do this) never
        // dies of age, since it never opted into the roll.
        private long deathAgeBudgetTicks = long.MaxValue;

        /// <summary>Short log of what nudged the budget, one entry per reason, for
        /// <see cref="DescribeLifespanForChronicle"/> to summarize when the pawn actually dies — never exposed as raw
        /// data, only as that one summary string. <see cref="lifespanAdjustmentDays"/> holds each reason's running
        /// total in days, at the same index.</summary>
        private readonly List<string> lifespanAdjustmentReasons = new List<string>();

        /// <summary>Days each reason in <see cref="lifespanAdjustmentReasons"/> has moved the budget, summed.</summary>
        private readonly List<float> lifespanAdjustmentDays = new List<float>();

        private const int MaxLifespanAdjustmentReasonsKept = 8;

        public Pawn_AgeTracker(Pawn pawn)
        {
            this.pawn = pawn ?? throw new ArgumentNullException(nameof(pawn));

            // Deviation from RimWorld: every Pawn there is expected to pass through PawnGenerator, which always
            // rolls an age. Here, `new Pawn(def, name)` is also a first-class, widely-used way to get a pawn (most
            // existing tests build one directly) with no generator involved, so a fresh tracker defaults to the
            // race's oldest life stage — fully grown — rather than age 0, matching every property that read
            // baseBodySize/baseHealthScale/baseHungerRate unscaled before life stages existed. PawnGenerator
            // overwrites this with a real rolled age immediately afterward.
            List<LifeStageAge>? stages = pawn.RaceProps.lifeStageAges;
            if (stages != null && stages.Count > 0)
            {
                long ticks = (long)(stages[stages.Count - 1].minAge * GenDate.TicksPerYear);
                ageBiologicalTicks = ticks;
                ageChronologicalTicks = ticks;
            }
        }

        public int AgeBiologicalYears => (int)(ageBiologicalTicks / GenDate.TicksPerYear);

        public float AgeBiologicalYearsFloat => (float)ageBiologicalTicks / GenDate.TicksPerYear;

        public int AgeChronologicalYears => (int)(ageChronologicalTicks / GenDate.TicksPerYear);

        private List<LifeStageAge>? RaceLifeStages => pawn.RaceProps.lifeStageAges;

        /// <summary>Index into the race's <see cref="RaceProperties.lifeStageAges"/> of the stage the pawn's
        /// current biological age has reached; -1 when the race defines none.</summary>
        public int CurLifeStageIndex
        {
            get
            {
                // Both bounds, deliberately. Age does not only move forward: DebugSetAge and mothballed
                // catch-up can set it anywhere, and a cache keyed on the upper bound alone happily keeps an
                // adult stage for a pawn just set back to age five.
                if (cachedLifeStageIndex != -2
                    && ageBiologicalTicks >= lifeStageValidFromTicks
                    && ageBiologicalTicks < lifeStageValidUntilTicks)
                {
                    return cachedLifeStageIndex;
                }
                return RecomputeLifeStage();
            }
        }

        /// <summary>
        /// Rescans the race's life stages and records when the next one begins. Called only when the pawn has
        /// actually aged past the stage it was in, so the scan happens a handful of times in a whole life
        /// rather than 60,000 times a day.
        ///
        /// Crossing a stage changes <see cref="Pawn.HealthScale"/>, and part max health is
        /// <c>hitPoints * HealthScale</c> — so an injured pawn's part efficiency changes at the boundary
        /// without any hediff changing. Anything cached off that has to be told, or a child who grows up
        /// carrying an old wound keeps a stale efficiency forever.
        ///
        /// <para/>That is why the crossing raises <see cref="Pawn.Notify_LifeStageStarted"/> rather than just
        /// dirtying one cache (RimWorld does the same from its own <c>RecalculateLifeStageIndex</c>): every
        /// field a <see cref="LifeStageDef"/> scales — stomach size, hit points, whether the pawn can be on
        /// its feet at all — has to be re-derived the moment the pawn grows into or out of a stage, and the
        /// only code that knows the crossing happened is here. Reading the factor at spawn and never again
        /// is how a puppy grows into a dog that still eats a puppy's meal.
        ///
        /// <para/>The very first computation is not a crossing: a tracker that has never resolved a stage is
        /// learning where it already was, not moving, so <c>previous == -2</c> raises nothing. This also
        /// keeps Scribe quiet — a tracker built during load resolves its stage for the first time after the
        /// saved age arrives, which would otherwise announce a growth spurt on every load.
        /// </summary>
        private int RecomputeLifeStage()
        {
            List<LifeStageAge>? stages = RaceLifeStages;
            int previous = cachedLifeStageIndex;
            LifeStageDef? previousStage = previous >= 0 && stages != null && previous < stages.Count
                ? stages[previous].def
                : null;
            if (stages == null || stages.Count == 0)
            {
                cachedLifeStageIndex = -1;
                lifeStageValidFromTicks = long.MinValue;
                lifeStageValidUntilTicks = long.MaxValue;
            }
            else
            {
                float ageYears = AgeBiologicalYearsFloat;
                int best = 0;
                for (int i = 0; i < stages.Count; i++)
                {
                    if (stages[i].minAge <= ageYears) best = i;
                    else break; // lifeStageAges is ascending by minAge
                }
                cachedLifeStageIndex = best;
                lifeStageValidFromTicks = (long)(stages[best].minAge * GenDate.TicksPerYear);
                lifeStageValidUntilTicks = best + 1 < stages.Count
                    ? (long)(stages[best + 1].minAge * GenDate.TicksPerYear)
                    : long.MaxValue;
            }

            if (previous != -2 && previous != cachedLifeStageIndex && !notifyingLifeStage)
            {
                notifyingLifeStage = true;
                try
                {
                    pawn.Notify_LifeStageStarted(previousStage);
                }
                finally
                {
                    notifyingLifeStage = false;
                }
            }
            return cachedLifeStageIndex;
        }

        public LifeStageDef? CurLifeStage
        {
            get
            {
                int index = CurLifeStageIndex;
                List<LifeStageAge>? stages = RaceLifeStages;
                return index >= 0 && stages != null ? stages[index].def : null;
            }
        }

        /// <summary>The (def, minAge) pair itself, for callers that also want the threshold the pawn crossed.</summary>
        public LifeStageAge? CurLifeStageRace
        {
            get
            {
                int index = CurLifeStageIndex;
                List<LifeStageAge>? stages = RaceLifeStages;
                return index >= 0 && stages != null ? stages[index] : null;
            }
        }

        /// <summary>Advances both clocks by one tick (RimWorld: <c>Pawn_AgeTracker.AgeTick</c>); fires
        /// <see cref="BirthdayBiological"/> exactly on each biological year boundary.</summary>
        public void AgeTick()
        {
            ageBiologicalTicks++;
            ageChronologicalTicks++;
            if (ageBiologicalTicks % GenDate.TicksPerYear == 0)
            {
                BirthdayBiological();
            }
        }

        /// <summary>Advances both clocks by <paramref name="interval"/> ticks at once, for pawns off the active
        /// tick list (RimWorld: caravans, cryptosleep). Skips over any year boundaries without firing them.</summary>
        public void AgeTickMothballed(int interval)
        {
            if (interval < 0) throw new ArgumentOutOfRangeException(nameof(interval));
            ageBiologicalTicks += interval;
            ageChronologicalTicks += interval;
        }

        /// <summary>Fires once per biological year. No-op until a later system (growth points, aging health
        /// conditions) subscribes to it.</summary>
        public virtual void BirthdayBiological()
        {
        }

        /// <summary>
        /// Test/debug helper: sets both clocks to the same age. Resolves the life stage on the spot rather
        /// than leaving it to the next lazy read, so a caller that jumps a pawn across a stage boundary sees
        /// the consequences (<see cref="Pawn.Notify_LifeStageStarted"/>: health caches, need ceilings, downed)
        /// on the line after the jump instead of whenever something else next happens to ask its age. A
        /// ticking pawn gets that for free — its health tick reads the stage every tick — and this is what
        /// gives a pawn that is not ticking the same answer.
        /// </summary>
        public void DebugSetAge(float years)
        {
            long ticks = (long)(years * GenDate.TicksPerYear);
            ageBiologicalTicks = ticks;
            ageChronologicalTicks = ticks;
            RecomputeLifeStage();
        }

        // ---- Hidden lifespan budget (death from age) ----

        /// <summary>
        /// Rolls this pawn's hidden death-age budget once (RimWorld: no equivalent; SimWorld's own — see the
        /// class doc's "Hidden lifespan budget" section for why it is hidden). Called from
        /// <see cref="Generation.PawnGenerator"/> after age generation finalizes, for every humanlike pawn
        /// (regular generation and newborns alike) — never re-rolled afterward, only nudged by
        /// <see cref="AdjustLifespan"/>. The budget lands in
        /// [lifeExpectancy - <see cref="DemographyTuning.LifespanSpreadYears"/>, lifeExpectancy + spread]
        /// (humans: [65, 95] against an 80-year lifeExpectancy), floored at one year past the pawn's current
        /// age so a colonist generated old is never immediately overdue.
        /// </summary>
        internal void RollLifespanBudget(RaceProperties race)
        {
            if (race == null) throw new ArgumentNullException(nameof(race));
            float rolledAgeYears = race.lifeExpectancy - DemographyTuning.LifespanSpreadYears
                + Rand.Value * (2f * DemographyTuning.LifespanSpreadYears);

            // The era hook: medical knowledge the civilization holds *at the moment of birth* shifts what this
            // life can expect. Evaluated here rather than at death on purpose — curing disease later cannot
            // retroactively have given someone a healthier childhood.
            rolledAgeYears += MedicineFactor() * DemographyTuning.MedicineLifespanBonusYears;
            float minAgeYears = AgeBiologicalYearsFloat + 1f;
            if (rolledAgeYears < minAgeYears) rolledAgeYears = minAgeYears;
            deathAgeBudgetTicks = (long)(rolledAgeYears * GenDate.TicksPerYear);
            lifespanAdjustmentReasons.Clear();
            lifespanAdjustmentDays.Clear();
        }

        /// <summary>
        /// The only behaviour the hidden budget exposes: whether this pawn's current biological age has
        /// reached it. Returns false for a pawn whose budget was never rolled (see the "never rolled" sentinel
        /// on <c>deathAgeBudgetTicks</c>) — most pawns built directly rather than through
        /// <see cref="Generation.PawnGenerator"/> never die of age, by the same logic a pawn that never got a
        /// birthday never has one.
        /// </summary>
        public bool ShouldDieOfAge() => ageBiologicalTicks >= deathAgeBudgetTicks;

        /// <summary>
        /// Moves the hidden budget by <paramref name="days"/> (positive extends life, negative shortens it) and
        /// records why — nutrition/malnutrition history, a serious or permanent injury, chronic disease, or (the
        /// era hook) the civilization's medical technology all call this over a pawn's life, so the budget is a
        /// living figure shaped by circumstance rather than a verdict handed down at birth. No-op on a pawn whose
        /// budget was never rolled (nothing to adjust). Internal: only <c>SimWorld.Core</c> systems (health,
        /// research, this module) call it — never a UI, never outside code.
        /// </summary>
        /// <summary>
        /// Fraction of the civilization's medical research completed, in [0, 1]; 0 when no medical projects
        /// exist or none are done. Reads <see cref="Sim.Find.ResearchManager"/>, so it reflects whatever
        /// civilization the running game belongs to.
        /// </summary>
        private static float MedicineFactor()
        {
            int total = 0, done = 0;
            foreach (Research.ResearchProjectDef project in Defs.DefDatabase<Research.ResearchProjectDef>.AllDefsListForReading)
            {
                if (project.tags == null || !project.tags.Contains(DemographyTuning.MedicineTrackTag)) continue;
                total++;
                if (Sim.Find.ResearchManager.IsFinished(project)) done++;
            }
            return total == 0 ? 0f : (float)done / total;
        }

        /// <summary>
        /// Test-only view of the hidden budget, in years. Deliberately <c>internal</c>, not public: tests must
        /// be able to prove that medicine lengthens a life and that hunger shortens one, but no game or render
        /// code may branch on a pawn's death age. If this ever needs to become public, the hiding rule above
        /// has been abandoned — reread it first.
        /// </summary>
        internal float DebugDeathAgeYears =>
            deathAgeBudgetTicks == long.MaxValue ? float.PositiveInfinity : (float)deathAgeBudgetTicks / GenDate.TicksPerYear;

        internal void AdjustLifespan(float days, string reason)
        {
            if (deathAgeBudgetTicks == long.MaxValue || float.IsNaN(days) || float.IsInfinity(days)) return;
            long deltaTicks = (long)(days * GenDate.TicksPerDay);
            long before = deathAgeBudgetTicks;
            deathAgeBudgetTicks = Math.Max(deathAgeBudgetTicks + deltaTicks, ageBiologicalTicks);
            // What the budget really moved: a budget already at the pawn's age can lose no more.
            days = (deathAgeBudgetTicks - before) / (float)GenDate.TicksPerDay;
            if (days == 0f) return;

            // One entry per reason, its days summed. Hunger calls this every food interval it lasts (400 a day), and
            // an entry per call filled the log with eight of the last slices of hunger, each too small to show:
            // "Death: Bronwen (hunger (0d); hunger (0d); ...)" in the chronicle after a famine (lane L1, Dec 30).
            string why = reason ?? "unspecified";
            int at = lifespanAdjustmentReasons.IndexOf(why);
            if (at >= 0)
            {
                lifespanAdjustmentDays[at] += days;
                return;
            }
            lifespanAdjustmentReasons.Add(why);
            lifespanAdjustmentDays.Add(days);
            if (lifespanAdjustmentReasons.Count > MaxLifespanAdjustmentReasonsKept)
            {
                lifespanAdjustmentReasons.RemoveAt(0);
                lifespanAdjustmentDays.RemoveAt(0);
            }
        }

        /// <summary>A short, human-readable summary of what shaped this pawn's lifespan — for the Chronicle to
        /// say why someone lived long or died young at the moment they actually die, never before: "hunger cost a year".
        /// Empty when nothing moved the budget by a whole day (the common case), so a plain death reads as a plain death
        /// rather than manufacturing commentary. Only an old-age death carries it (<c>FamilyManager.HandleDeath</c>,
        /// which names old age before it). Internal: the raw log itself is never exposed,
        /// only this rolled-up string, and only to callers inside Core.</summary>
        internal string DescribeLifespanForChronicle()
        {
            List<string>? parts = null;
            for (int i = 0; i < lifespanAdjustmentReasons.Count; i++)
            {
                float days = lifespanAdjustmentDays[i];
                if (Math.Abs(days) < 1f) continue;
                (parts ??= new List<string>()).Add(Cause(lifespanAdjustmentReasons[i]) + (days < 0f ? " cost " : " added ") + Span(Math.Abs(days)));
            }
            return parts == null ? "" : string.Join("; ", parts);
        }

        /// <summary>What a reason is called in the chronicle: a gene by its label ("gene:Gene_Longevity" is
        /// "longevity"), anything else as written ("hunger").</summary>
        private static string Cause(string reason)
        {
            const string GenePrefix = "gene:";
            if (!reason.StartsWith(GenePrefix, StringComparison.Ordinal)) return reason;
            string defName = reason.Substring(GenePrefix.Length);
            Genes.GeneDef? gene = Defs.DefDatabase<Genes.GeneDef>.GetNamedSilentFail(defName);
            return gene?.label ?? defName;
        }

        /// <summary>A span of game days in the words a chronicle uses: "4 days", "a season", "2 years". A year is
        /// <see cref="GenDate.DaysPerYear"/> days and a season <see cref="GenDate.DaysPerQuadrum"/>.</summary>
        internal static string Span(float days)
        {
            // A year once it is nearer four seasons than three, a season once nearer one than a few days.
            if (days >= GenDate.DaysPerYear - GenDate.DaysPerQuadrum / 2f)
            {
                int years = Math.Max(1, (int)Math.Round(days / GenDate.DaysPerYear, MidpointRounding.AwayFromZero));
                return years == 1 ? "a year" : years + " years";
            }
            if (days >= GenDate.DaysPerQuadrum * 0.75f)
            {
                int seasons = Math.Max(1, (int)Math.Round(days / GenDate.DaysPerQuadrum, MidpointRounding.AwayFromZero));
                return seasons == 1 ? "a season" : seasons + " seasons";
            }
            int whole = Math.Max(1, (int)Math.Round(days, MidpointRounding.AwayFromZero));
            return whole == 1 ? "a day" : whole + " days";
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref ageBiologicalTicks, "ageBiologicalTicks", 0L);
            Scribe_Values.Look(ref ageChronologicalTicks, "ageChronologicalTicks", 0L);
            Scribe_Values.Look(ref deathAgeBudgetTicks, "deathAgeBudgetTicks", long.MaxValue);
            // Copied back only on LoadingVars, the one phase that reads the list. On every other phase the local
            // still aliases the field itself, so a Clear() then AddRange() of it emptied the log: on save, and
            // again on the cross-ref and post-load passes straight after a load.
            List<string>? reasons = lifespanAdjustmentReasons;
            Scribe_Collections.Look(ref reasons, "lifespanAdjustmentReasons", LookMode.Value);
            List<float>? days = lifespanAdjustmentDays;
            Scribe_Collections.Look(ref days, "lifespanAdjustmentDays", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                lifespanAdjustmentReasons.Clear();
                lifespanAdjustmentDays.Clear();
                if (reasons == null) return;
                bool totals = days != null && days.Count == reasons.Count;
                for (int i = 0; i < reasons.Count; i++)
                {
                    if (totals) AddLoaded(reasons[i], days![i]);
                    else AddLoaded(LegacyReason(reasons[i], out float legacyDays), legacyDays);
                }
            }
        }

        /// <summary>A loaded entry, folded into one of the same reason as <see cref="AdjustLifespan"/> folds them.</summary>
        private void AddLoaded(string reason, float days)
        {
            int at = lifespanAdjustmentReasons.IndexOf(reason);
            if (at >= 0)
            {
                lifespanAdjustmentDays[at] += days;
                return;
            }
            lifespanAdjustmentReasons.Add(reason);
            lifespanAdjustmentDays.Add(days);
        }

        /// <summary>A save from before the totals were kept wrote each entry as "hunger (-0.4d)": the reason and the
        /// days in one string. Read both back; an entry that does not end that way is a reason with no days.</summary>
        private static string LegacyReason(string entry, out float days)
        {
            days = 0f;
            int open = entry.LastIndexOf(" (", StringComparison.Ordinal);
            if (open < 0 || !entry.EndsWith("d)", StringComparison.Ordinal)) return entry;
            string number = entry.Substring(open + 2, entry.Length - open - 4);
            if (!float.TryParse(number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out days))
            {
                days = 0f;
                return entry;
            }
            return entry.Substring(0, open);
        }
    }
}
