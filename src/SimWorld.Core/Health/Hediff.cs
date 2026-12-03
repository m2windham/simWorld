using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Health
{
    /// <summary>
    /// A health condition on a pawn, optionally attached to a body part (RimWorld: <c>Verse.Hediff</c>).
    /// Severity picks the active stage; components add mechanics; ticking ages it and applies drift.
    /// </summary>
    public class Hediff : IExposable
    {
        public HediffDef def = null!;
        public Pawn pawn = null!;
        public int ageTicks;
        public List<HediffComp>? comps;

        /// <summary>
        /// What put this hediff on the pawn — the <c>defName</c> of the <see cref="Director.IncidentDef"/> that
        /// caused it, or null when nothing did (a starvation hediff, a wound from a brawl, anything else with no
        /// incident behind it). Mirrors <see cref="Pawns.Pawn.spawnedByIncident"/> one level down: that field
        /// answers "who spawned this pawn", and a death on the spot reads its answer off
        /// <c>DamageInfo.Instigator</c> — but a death with no instigator (a disease; a wound that kills a day
        /// later by bleeding or by infection) has nobody to ask, so the hediff that killed the pawn has to carry
        /// its own provenance for <see cref="Director.StorytellerDeathEvents.SourceOf"/> to credit.
        ///
        /// <para/>Set by <see cref="Director.IncidentWorker_Disease"/> for the illness it starts, and along the
        /// wound chain by <see cref="WoundProvenance"/>: an injury from the blow's instigator, and a missing
        /// part, an infection or blood loss from the wound that caused it. Scribed, so a wound saved mid-bleed
        /// still knows where it came from.
        /// </summary>
        public string? sourceIncident;

        protected float severityInt;
        private BodyPartRecord? part;
        private int partIndex = -1;

        public Hediff()
        {
        }

        public Hediff(Pawn pawn)
        {
            this.pawn = pawn ?? throw new ArgumentNullException(nameof(pawn));
        }

        public BodyPartRecord? Part
        {
            get => part;
            set
            {
                part = value;
                partIndex = value?.Index ?? -1;
            }
        }

        public virtual float Severity
        {
            get => severityInt;
            set
            {
                float clamped = GenMath.Clamp(value, def.minSeverity, def.maxSeverity);
                if (clamped == severityInt) return;

                // Every cached quantity that depends on this hediff at all (pain, bleed rate, core-part
                // efficiency, total injury severity, all ten capacity levels — docs/perf/baseline.md §10)
                // is sourced from CurStage, not raw Severity, for every hediff type except Hediff_Injury
                // (SeverityAffectsCachesWithinStage overrides true there: part health is severity itself).
                // So a severity nudge that does not cross a stage boundary changes nothing any cache
                // depends on, and dirtying on it anyway is pure waste — the exact waste that turns a
                // once-computed cache into one rebuilt on every tick a disease is active
                // (HediffComp_Immunizable nudges severity every tick it isn't fully immune).
                bool alwaysDirties = SeverityAffectsCachesWithinStage;
                int oldStage = alwaysDirties ? -1 : CurStageIndex;
                severityInt = clamped;
                bool capacitiesMayHaveChanged = alwaysDirties || CurStageIndex != oldStage;
                pawn?.health?.Notify_HediffChanged(this, capacitiesMayHaveChanged);
            }
        }

        /// <summary>
        /// Sets <see cref="Severity"/> without re-deriving the pawn's state, for a caller that runs the state
        /// check itself straight afterwards with more to hand than the setter has. The one caller is
        /// <see cref="Hediff_Injury.TryMergeWith"/>: a blow that lands on a wound already there grows that wound,
        /// and the death check for it belongs to <see cref="Pawn_HealthTracker.AddHediff(Hediff, BodyPartRecord?, DamageInfo?)"/>,
        /// which carries the blow. Run from the setter, it killed the pawn with no <see cref="DamageInfo"/>, so a
        /// citizen beaten to death in a brawl died "of bruise", with no killer on the record (RimWorld's setter
        /// re-checks only on a stage change or a lethal severity, which an injury never has, so there the blow is
        /// the one recorded). The caller owns the cache too: <see cref="HediffSet.AddDirect"/> dirties it.
        /// </summary>
        protected void SetSeverityWithoutStateCheck(float value) =>
            severityInt = GenMath.Clamp(value, def.minSeverity, def.maxSeverity);

        /// <summary>
        /// True when this hediff's own severity (not just which stage it falls in) feeds a cached derived
        /// quantity — currently only <see cref="Hediff_Injury"/>, whose part-health contribution, pain and
        /// bleed rate are all literally Severity, not CurStage. Everything else (diseases, added parts,
        /// missing parts) derives pain, bleed rate, capacity modifiers and part-efficiency offset from
        /// <see cref="CurStage"/> alone, so the base answer is false. See the Severity setter above.
        /// </summary>
        protected virtual bool SeverityAffectsCachesWithinStage => false;

        public int CurStageIndex => def.StageIndexAtSeverity(Severity);

        public HediffStage? CurStage => def.StageAtSeverity(Severity);

        public virtual bool Visible
        {
            get
            {
                if (comps != null)
                {
                    for (int i = 0; i < comps.Count; i++)
                    {
                        if (comps[i].CompDisallowVisible) return false;
                    }
                }
                HediffStage? stage = CurStage;
                return stage == null || stage.becomeVisible;
            }
        }

        public virtual string Label
        {
            get
            {
                string label = def.label ?? def.defName;
                HediffStage? stage = CurStage;
                if (stage != null && !string.IsNullOrEmpty(stage.label)) label += " (" + stage.label + ")";
                return label;
            }
        }

        public virtual float PainOffset => CurStage?.painOffset ?? 0f;

        public virtual float PainFactor => CurStage?.painFactor ?? 1f;

        public virtual float BleedRate => 0f;

        public virtual List<PawnCapacityModifier>? CapMods => CurStage?.capMods;

        public virtual bool IsPermanent
        {
            get
            {
                var comp = TryGetComp<HediffComp_GetsPermanent>();
                return comp != null && comp.IsPermanent;
            }
        }

        public bool IsTended
        {
            get
            {
                var comp = TryGetComp<HediffComp_TendDuration>();
                return comp != null && comp.IsTended;
            }
        }

        public float TendQuality => TryGetComp<HediffComp_TendDuration>()?.tendQuality ?? 0f;

        public virtual bool TendableNow(bool ignoreTimer = false)
        {
            if (!def.tendable || Severity <= 0f || IsPermanent) return false;

            // RimWorld's Hediff.TendableNow: a disease the body has already beaten (immunity at 1, severity now
            // falling on its own) is not tended (backlog 60, main's #105). Without this a healer spent medicine
            // and an hour of work on an infection that was already over.
            var immunizable = TryGetComp<HediffComp_Immunizable>();
            if (immunizable != null && immunizable.FullyImmune) return false;

            var comp = TryGetComp<HediffComp_TendDuration>();
            if (comp == null) return false;
            return comp.AllowTend(ignoreTimer);
        }

        public virtual bool ShouldRemove
        {
            get
            {
                if (comps != null)
                {
                    for (int i = 0; i < comps.Count; i++)
                    {
                        if (comps[i].CompShouldRemove) return true;
                    }
                }
                return Severity <= 0f;
            }
        }

        public virtual bool CauseDeathNow() => def.lethalSeverity > 0f && Severity >= def.lethalSeverity;

        public T? TryGetComp<T>() where T : HediffComp
        {
            if (comps == null) return null;
            for (int i = 0; i < comps.Count; i++)
            {
                if (comps[i] is T typed) return typed;
            }
            return null;
        }

        internal void InitializeComps()
        {
            if (def.comps == null || def.comps.Count == 0)
            {
                comps = null;
                return;
            }
            comps = new List<HediffComp>(def.comps.Count);
            for (int i = 0; i < def.comps.Count; i++)
            {
                var comp = (HediffComp)Activator.CreateInstance(def.comps[i].compClass)!;
                comp.parent = this;
                comp.props = def.comps[i];
                comps.Add(comp);
            }
        }

        /// <summary>Called once after construction, before the hediff is added.</summary>
        public virtual void PostMake()
        {
            severityInt = GenMath.Clamp(def.initialSeverity, def.minSeverity, def.maxSeverity);
            InitializeComps();
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++) comps[i].CompPostMake();
            }
        }

        public virtual void PostAdd(DamageInfo? dinfo)
        {
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++) comps[i].CompPostPostAdd(dinfo);
            }
        }

        public virtual void PostRemoved()
        {
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++) comps[i].CompPostPostRemoved();
            }
        }

        public virtual void Tick()
        {
            ageTicks++;
            if (comps != null)
            {
                float adjustment = 0f;
                for (int i = 0; i < comps.Count; i++) comps[i].CompPostTick(ref adjustment);
                if (adjustment != 0f) Severity += adjustment;
            }
            HediffStage? stage = CurStage;
            if (stage != null && stage.deathMtbDays > 0f && Rand.MTBEventOccurs(stage.deathMtbDays, GenDate.TicksPerDay, 1f))
            {
                pawn.health.Kill(null, this);
            }
        }

        public virtual void Tended(float quality, float maxQuality, int batchPosition = 0)
        {
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++) comps[i].CompTended(quality, maxQuality, batchPosition);
            }
        }

        public virtual bool TryMergeWith(Hediff other) => false;

        public virtual void ExposeData()
        {
            HediffDef? d = def;
            Scribe_Defs.Look(ref d, "def");
            def = d!;
            Scribe_Values.Look(ref severityInt, "severity");
            Scribe_Values.Look(ref ageTicks, "ageTicks");
            Scribe_Values.Look(ref partIndex, "partIndex", -1);
            Scribe_Values.Look(ref sourceIncident, "sourceIncident");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                InitializeComps();
            }
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++) comps[i].CompExposeData();
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit && partIndex >= 0 && pawn?.RaceProps.body != null)
            {
                part = pawn.RaceProps.body.AllParts[partIndex];
            }
        }

        public override string ToString() => Label + (part != null ? " on " + part.Label : "") + " [" + Severity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "]";
    }

    /// <summary>Runtime half of a hediff component (RimWorld: <c>Verse.HediffComp</c>).</summary>
    public abstract class HediffComp
    {
        public Hediff parent = null!;
        public HediffCompProperties props = null!;

        public Pawn Pawn => parent.pawn;

        public virtual void CompPostMake() { }
        public virtual void CompPostPostAdd(DamageInfo? dinfo) { }
        public virtual void CompPostPostRemoved() { }
        public virtual void CompPostTick(ref float severityAdjustment) { }
        public virtual void CompPostInjuryHeal(float amount) { }
        public virtual void CompTended(float quality, float maxQuality, int batchPosition) { }
        public virtual bool CompShouldRemove => false;
        public virtual bool CompDisallowVisible => false;
        public virtual void CompExposeData() { }
    }

    public class HediffComp_Immunizable : HediffComp
    {
        public HediffCompProperties_Immunizable Props => (HediffCompProperties_Immunizable)props;

        private float immunityGainSpread = 1f;

        public float Immunity => Pawn.health.immunity.GetImmunity(parent.def);

        public bool FullyImmune => Immunity >= 1f;

        /// <summary>This case's own factor on the pawn's immunity gain (<see cref="HealthTuning.ImmunityGainSpreadRange"/>):
        /// how hard this particular infection or illness is to throw off.</summary>
        public float ImmunityGainSpread => immunityGainSpread;

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            // Drawn from a seed of its own rather than the ambient stream, so catching a disease moves no other
            // roll in the game: the pawn, the tick and the disease pick the case. A stable hash, never
            // string.GetHashCode, which .NET randomizes per process and would make the case differ run to run.
            int seed = Pawn.thingIDNumber * 397 ^ (Sim.Find.TickManager?.TicksGame ?? 0) * 7919 ^ SimWorld.World.GenText.StableStringHash(parent.def.defName);
            FloatRange r = HealthTuning.ImmunityGainSpreadRange;
            immunityGainSpread = Rand.RangeSeeded(r.min, r.max, seed);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            severityAdjustment += (FullyImmune ? Props.severityPerDayImmune : Props.severityPerDayNotImmune) / GenDate.TicksPerDay;
        }

        public override void CompExposeData()
        {
            Scribe_Values.Look(ref immunityGainSpread, "immunityGainSpread", 1f);
        }
    }

    public class HediffComp_TendDuration : HediffComp
    {
        public int tendTicksLeft = -1;
        public float tendQuality;
        public float totalTendQuality;

        public HediffCompProperties_TendDuration Props => (HediffCompProperties_TendDuration)props;

        public bool IsTended => tendTicksLeft > 0;

        public bool AllowTend(bool ignoreTimer)
        {
            if (!IsTended) return true;
            if (Props.TendIsPermanent) return false;
            if (ignoreTimer) return true;
            return tendTicksLeft <= Props.TendTicksOverlap;
        }

        /// <summary>
        /// What the settlement's knowledge made of the last tend's effect on severity
        /// (<see cref="MedicalPractice.TendedSeverityFactor"/>), set when the tend is given: knowledge travels
        /// with the dressing, as the infection factor does. 1 for everything but a wound infection.
        /// </summary>
        public float treatmentFactor = 1f;

        public override void CompPostTick(ref float severityAdjustment)
        {
            if (!Props.TendIsPermanent && tendTicksLeft > 0) tendTicksLeft--;
            if (IsTended && Props.severityPerDayTended != 0f)
            {
                severityAdjustment += Props.severityPerDayTended * tendQuality * treatmentFactor / GenDate.TicksPerDay;
            }
        }

        public override void CompTended(float quality, float maxQuality, int batchPosition)
        {
            tendQuality = GenMath.Clamp(quality + Rand.Range(-HealthTuning.TendQualityVariance, HealthTuning.TendQualityVariance), 0f, Math.Max(0f, maxQuality));
            totalTendQuality += tendQuality;
            treatmentFactor = MedicalPractice.TendedSeverityFactor(parent.def);
            if (Props.TendIsPermanent)
            {
                tendTicksLeft = int.MaxValue;
            }
            else
            {
                tendTicksLeft = Math.Max(0, tendTicksLeft) + Props.TendTicksFull;
            }
            Pawn.health.Notify_HediffChanged(parent);
        }

        public override bool CompShouldRemove => Props.disappearsAtTotalTendQuality >= 0f && totalTendQuality >= Props.disappearsAtTotalTendQuality;

        public override void CompExposeData()
        {
            Scribe_Values.Look(ref tendTicksLeft, "tendTicksLeft", -1);
            Scribe_Values.Look(ref tendQuality, "tendQuality");
            Scribe_Values.Look(ref totalTendQuality, "totalTendQuality");
            Scribe_Values.Look(ref treatmentFactor, "treatmentFactor", 1f);
        }
    }

    public class HediffComp_SeverityPerDay : HediffComp
    {
        public HediffCompProperties_SeverityPerDay Props => (HediffCompProperties_SeverityPerDay)props;

        public virtual float SeverityChangePerDay() => Props.severityPerDay;

        public override void CompPostTick(ref float severityAdjustment)
        {
            severityAdjustment += SeverityChangePerDay() / GenDate.TicksPerDay;
        }
    }

    public class HediffComp_Disappears : HediffComp
    {
        public int ticksToDisappear;

        public HediffCompProperties_Disappears Props => (HediffCompProperties_Disappears)props;

        public override void CompPostMake()
        {
            ticksToDisappear = Rand.Range(Props.disappearsAfterTicks);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            ticksToDisappear--;
        }

        public override bool CompShouldRemove => ticksToDisappear <= 0;

        public override void CompExposeData()
        {
            Scribe_Values.Look(ref ticksToDisappear, "ticksToDisappear");
        }
    }

    /// <summary>
    /// Rolls once when the injury is added whether it will scar; if so it stops healing at a random
    /// residual severity and is permanent from then on (RimWorld: <c>HediffComp_GetsPermanent</c>).
    /// </summary>
    public class HediffComp_GetsPermanent : HediffComp
    {
        public const float NoThreshold = 9999f;

        private bool isPermanentInt;
        public float permanentDamageThreshold = NoThreshold;

        public HediffCompProperties_GetsPermanent Props => (HediffCompProperties_GetsPermanent)props;

        public bool IsPermanent
        {
            get => isPermanentInt;
            set
            {
                if (value == isPermanentInt) return;
                isPermanentInt = value;
                Pawn.health.Notify_HediffChanged(parent);
            }
        }

        /// <summary>Decides at injury time whether this wound will leave a permanent mark.</summary>
        public void PreFinalizeInjury()
        {
            float partFactor = parent.Part?.def.permanentInjuryChanceFactor ?? 1f;
            float chance = Props.becomePermanentChanceFactor * partFactor * HealthTuning.BecomePermanentBaseChance;
            // A bone the settlement knows how to set and splint knits straight (health.medicalresearch).
            if (parent.Part != null && parent.Part.def.solid) chance *= MedicalPractice.BonePermanentInjuryFactor();
            if (Rand.Chance(chance))
            {
                permanentDamageThreshold = Rand.Range(1f, Math.Max(1f, parent.Severity * 0.7f));
            }
        }

        public override void CompPostInjuryHeal(float amount)
        {
            if (permanentDamageThreshold < NoThreshold && !IsPermanent && parent.Severity <= permanentDamageThreshold)
            {
                IsPermanent = true;
                parent.Severity = permanentDamageThreshold;
            }
        }

        public override void CompExposeData()
        {
            Scribe_Values.Look(ref isPermanentInt, "isPermanent");
            Scribe_Values.Look(ref permanentDamageThreshold, "permanentDamageThreshold", NoThreshold);
        }
    }

    /// <summary>
    /// Untended wounds roll for infection after a delay (RimWorld: <c>HediffComp_Infecter</c>). When the timer
    /// runs out the wound becomes infected with its def's <see cref="HediffCompProperties_Infecter.infectionChance"/>,
    /// scaled down if it has been tended by then — by <see cref="TendedChanceFactor"/>, RimWorld's own line from
    /// 85% at tend quality 0 to 5% at tend quality 1 (wiki: Infection). Until lane/downed the line ran from 100%
    /// to 10%, with no source recorded.
    /// <para/>
    /// <b>Not ported:</b> RimWorld also multiplies by the room the wound was tended in (50% in a clean floored
    /// room, 32% on sterile tile), by the difficulty's player-pawn infection factor, and by an animal factor.
    /// This port has no room cleanliness a tend could be read against and no such difficulty field, and the
    /// animal factor's value disagrees between the wiki's own text and its version history; every tend here is
    /// read as RimWorld's "outdoors", factor 1, which is the harsh end.
    /// </summary>
    public class HediffComp_Infecter : HediffComp
    {
        /// <summary>RimWorld's tended-wound infection factor at tend quality 0 (wiki: Infection).</summary>
        public const float TendedChanceFactorAtQualityZero = 0.85f;

        /// <summary>RimWorld's tended-wound infection factor at tend quality 1 (wiki: Infection).</summary>
        public const float TendedChanceFactorAtQualityOne = 0.05f;

        /// <summary>How much a tend of <paramref name="tendQuality"/> scales a wound's infection chance: linear
        /// from <see cref="TendedChanceFactorAtQualityZero"/> to <see cref="TendedChanceFactorAtQualityOne"/>.</summary>
        public static float TendedChanceFactor(float tendQuality) =>
            GenMath.Lerp(TendedChanceFactorAtQualityZero, TendedChanceFactorAtQualityOne, GenMath.Clamp01(tendQuality));

        /// <summary>RimWorld's <c>InfectionChanceFactorFromSeverityCurve</c>, point for point: a wound of severity 1
        /// goes septic at a tenth of its def's chance, one of 12 or more at the full chance (backlog 60, main's
        /// #105).</summary>
        private static readonly SimpleCurve SeverityCurve = new SimpleCurve { { 1f, 0.1f }, { 12f, 1f } };

        /// <summary>How much a wound of this <paramref name="severity"/> scales its own infection chance: a
        /// scratch rarely festers, a deep wound often. Before, every wound infected at its def's full chance.</summary>
        public static float SeverityFactor(float severity) => SeverityCurve.Evaluate(severity);

        private int ticksUntilInfect = -1;

        public HediffCompProperties_Infecter Props => (HediffCompProperties_Infecter)props;

        public int TicksUntilInfect => ticksUntilInfect;

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            if (parent.Part != null && parent.Part.def.solid) return;
            ticksUntilInfect = Rand.Range(HealthTuning.InfectionDelayRange);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            if (ticksUntilInfect <= 0) return;
            ticksUntilInfect--;
            if (ticksUntilInfect == 0) CheckMakeInfection();
        }

        private void CheckMakeInfection()
        {
            ticksUntilInfect = -1;
            if (parent.IsPermanent || parent.Severity <= 0f || Pawn.Dead) return;
            // RimWorld refuses the roll outright for a pawn already infected on this part, or who has built up the
            // immunity that comes with fighting (or having just beaten) an infection: one wound, one infection,
            // and nobody is handed a second while the first is being fought.
            if (Pawn.health.immunity.DiseaseContractChanceFactor(HediffDefOf.WoundInfection, parent.Part) <= 0.001f) return;
            float chance = Props.infectionChance * SeverityFactor(parent.Severity);
            if (parent.IsTended)
            {
                chance *= TendedChanceFactor(parent.TendQuality);
                // The settlement's medical knowledge (health.medicalresearch) is applied when the wound is
                // dressed: washing, spirits, carbolic, sterile technique. An untended wound gets none of it.
                chance *= MedicalPractice.TendedWoundInfectionFactor();
            }
            if (Rand.Chance(chance))
            {
                // AddHediff(def, part)'s own two steps, split so the infection can take its wound's provenance
                // before it is added: a citizen who dies of an infected raid wound was killed by the raid.
                Hediff infection = HediffMaker.MakeHediff(HediffDefOf.WoundInfection, Pawn, parent.Part);
                infection.sourceIncident = parent.sourceIncident;
                Pawn.health.AddHediff(infection, parent.Part);
            }
        }

        public override void CompExposeData()
        {
            Scribe_Values.Look(ref ticksUntilInfect, "ticksUntilInfect", -1);
        }
    }

    /// <summary>A wound on a part (RimWorld: <c>Verse.Hediff_Injury</c>): pain and bleeding scale with severity; heals naturally.</summary>
    public class Hediff_Injury : Hediff
    {
        public Hediff_Injury()
        {
        }

        public Hediff_Injury(Pawn pawn) : base(pawn)
        {
        }

        public InjuryProps Props => def.injuryProps!;

        /// <summary>
        /// An injury's part-health contribution (<see cref="HediffSet.GetPartHealth"/>, and through it core-part
        /// efficiency), pain and bleed rate all read raw Severity below, not CurStage — so unlike every other
        /// hediff type, any severity change here can move a cache even without crossing a stage boundary.
        /// </summary>
        protected override bool SeverityAffectsCachesWithinStage => true;

        public override float PainOffset
        {
            get
            {
                if (Severity <= 0f) return 0f;
                float perSeverity = IsPermanent ? Props.averagePainPerSeverityPermanent : Props.painPerSeverity;
                return Severity * perSeverity;
            }
        }

        public override float BleedRate
        {
            get
            {
                if (pawn.Dead || IsPermanent || IsTended || Severity <= 0f) return 0f;
                float partRate = Part?.def.bleedRate ?? 1f;
                return Severity * Props.bleedRate * partRate;
            }
        }

        public override string Label => IsPermanent ? (def.label ?? def.defName) + " (permanent)" : base.Label;

        public bool CanHealNaturally() => !IsPermanent;

        public bool CanMerge(Hediff_Injury other)
        {
            return Props.canMerge && other.def == def && ReferenceEquals(other.Part, Part) && !IsPermanent && !other.IsPermanent && !IsTended && !other.IsTended;
        }

        public override bool TryMergeWith(Hediff other)
        {
            if (!(other is Hediff_Injury injury) || !CanMerge(injury)) return false;

            // One wound from two blows belongs to whichever blow made more of it (ties keep the one already
            // here) — never simply the latest, which would hand a large wound to a scratch. See WoundProvenance.
            if (injury.Severity > Severity) sourceIncident = injury.sourceIncident;
            // Not the Severity setter: its state check would kill with no blow to name (see the helper).
            SetSeverityWithoutStateCheck(Severity + injury.Severity);
            ageTicks = 0;
            return true;
        }

        public virtual void Heal(float amount)
        {
            if (amount <= 0f) return;
            Severity -= amount;
            if (comps != null)
            {
                for (int i = 0; i < comps.Count; i++) comps[i].CompPostInjuryHeal(amount);
            }
        }
    }

    /// <summary>A destroyed or amputated part (RimWorld: <c>Verse.Hediff_MissingPart</c>); bleeds while fresh.</summary>
    public class Hediff_MissingPart : Hediff
    {
        private bool isFreshInt;
        public HediffDef? lastInjury;

        public Hediff_MissingPart()
        {
        }

        public Hediff_MissingPart(Pawn pawn) : base(pawn)
        {
        }

        public bool IsFresh
        {
            get => isFreshInt && !ParentIsMissing;
            set => isFreshInt = value;
        }

        public bool ParentIsMissing => Part?.parent != null && pawn.health.hediffSet.PartIsMissing(Part.parent);

        public override float Severity
        {
            get => Part?.def.GetMaxHealth(pawn) ?? 0f;
            set { }
        }

        public override float PainOffset
        {
            get
            {
                if (!IsFresh || Part == null || pawn.Dead) return 0f;
                return Part.def.GetMaxHealth(pawn) * (lastInjury?.injuryProps?.painPerSeverity ?? 0.0125f);
            }
        }

        public override float BleedRate
        {
            get
            {
                if (!IsFresh || Part == null || pawn.Dead || IsTended) return 0f;
                return Part.def.GetMaxHealth(pawn) * (lastInjury?.injuryProps?.bleedRate ?? 0.06f) * Part.def.bleedRate;
            }
        }

        public override string Label => (Part?.LabelCap ?? "Part") + " missing";

        public override bool ShouldRemove => false;

        public override bool CauseDeathNow() => false;

        public override bool TendableNow(bool ignoreTimer = false) => IsFresh;

        public override void Tended(float quality, float maxQuality, int batchPosition = 0)
        {
            base.Tended(quality, maxQuality, batchPosition);
            IsFresh = false;
            pawn.health.Notify_HediffChanged(this);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref isFreshInt, "isFresh");
            Scribe_Defs.Look(ref lastInjury, "lastInjury");
        }
    }

    /// <summary>A prosthetic or bionic replacing a part (RimWorld: <c>Verse.Hediff_AddedPart</c>).</summary>
    public class Hediff_AddedPart : Hediff
    {
        public Hediff_AddedPart()
        {
        }

        public Hediff_AddedPart(Pawn pawn) : base(pawn)
        {
        }

        public override bool ShouldRemove => false;

        public override bool CauseDeathNow() => false;

        public override string Label => def.label ?? def.defName;

        /// <summary>Installing clears the part and marks its natural children as gone; the prosthetic stands in for them.</summary>
        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            if (Part == null) return;

            // checkStateChange: false is RimWorld's own argument here, and leaving it out cost the death
            // record its cause. This runs inside the AddHediff that is carrying the DamageInfo for the blow
            // that destroyed the part, so letting RestorePart run the state change from in here killed the
            // pawn with no dinfo at all — see Pawn_HealthTracker.RestorePart's own remarks.
            pawn.health.RestorePart(Part, this, checkStateChange: false);
            for (int i = 0; i < Part.parts.Count; i++)
            {
                var missing = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, pawn, Part.parts[i]);
                missing.IsFresh = false;
                pawn.health.hediffSet.hediffs.Add(missing);
                missing.PostAdd(null);
            }
            pawn.health.hediffSet.DirtyCache();
        }
    }

    /// <summary>Constructs hediffs (RimWorld: <c>Verse.HediffMaker</c>).</summary>
    public static class HediffMaker
    {
        public static Hediff MakeHediff(HediffDef def, Pawn pawn, BodyPartRecord? part = null)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            var hediff = (Hediff)Activator.CreateInstance(def.hediffClass, pawn)!;
            hediff.def = def;
            hediff.Part = part;
            hediff.PostMake();
            return hediff;
        }
    }

    /// <summary>Severity helpers (RimWorld: <c>Verse.HealthUtility</c>).</summary>
    public static class HealthUtility
    {
        /// <summary>Adds <paramref name="delta"/> to the pawn's hediff of <paramref name="def"/>, creating it for a positive delta.</summary>
        public static void AdjustSeverity(Pawn pawn, HediffDef def, float delta)
        {
            if (delta == 0f) return;
            Hediff? existing = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (existing != null)
            {
                existing.Severity += delta;
            }
            else if (delta > 0f)
            {
                Hediff made = HediffMaker.MakeHediff(def, pawn);
                made.Severity = delta;
                pawn.health.AddHediff(made);
            }
        }
    }
}
