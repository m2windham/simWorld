using System;
using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.MindState;
using SimWorld.Needs;
using SimWorld.Pawns.Genes;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Pawns
{
    /// <summary>
    /// A person or creature (RimWorld: <c>Verse.Pawn</c>). Every citizen is one of these — the trackers hung
    /// off it are the per-agent systems (health, needs, story, mind). Map presence, hit points and ids are
    /// inherited from <see cref="Thing"/>/<see cref="ThingWithComps"/>; jobs and combat come with their modules.
    /// </summary>
    public class Pawn : ThingWithComps
    {
        public string? name;

        /// <summary>
        /// The <c>defName</c> of the incident that put this pawn in the world, or null for anyone who was
        /// simply born, generated at founding, or spawned by something that does not claim its dead.
        ///
        /// <para/><b>Why a pawn carries this at all.</b> It is how a death gets attributed to a threat in a
        /// <i>single</i> run. The alternative — running the same seed twice, once with a defect ablated, and
        /// differencing the death totals — was measured across three seeds and does not work for anything
        /// that spawns onto a live map: from the spawn tick the two arms are different worlds, and by day
        /// fourteen the difference in total deaths is dominated by that divergence rather than by the defect.
        /// It produced a -2 (a threat apparently saving two lives), which no causal story explains. An
        /// instigator that remembers where it came from turns the question from "how did two worlds differ"
        /// into "who killed this person", which one run answers exactly.
        ///
        /// <para/>Set by the incident worker that spawns the pawn; read at the death funnel in
        /// <c>Director.StorytellerDeathEvents</c>, which credits the kill to the killer's origin.
        /// </summary>
        public string? spawnedByIncident;

        public Pawn_HealthTracker health = null!;
        public Pawn_NeedsTracker needs = null!;
        public Pawn_StoryTracker story = null!;
        public Pawn_MindState mindState = null!;
        public Pawn_SkillTracker skills = null!;
        public Pawn_WorkSettings workSettings = null!;
        public Pawn_AgeTracker ageTracker = null!;
        public Pawn_RelationsTracker relations = null!;

        /// <summary>This pawn's genes — Biotech's own module (system: pawngen.genes). Instantiated for every
        /// pawn like <see cref="training"/>; empty (Baseliner) unless <see cref="Generation.PawnGenerationRequest.Xenotype"/>
        /// asked for one at generation or <see cref="Genes.GeneInheritanceUtility"/> passed some down at birth.</summary>
        public Pawn_GeneTracker genes = null!;

        /// <summary>Which <see cref="TrainableDef"/>s this pawn has learned (system: ai.animals). Instantiated
        /// for every pawn like RimWorld's own field, but only meaningful for an Animal — see
        /// <see cref="Pawn_TrainingTracker.CanBeTrained"/>.</summary>
        public Pawn_TrainingTracker training = null!;

        /// <summary>How much of this pawn's state is computed per tick (system 11: tiering, §11.3).</summary>
        public Pawn_TierTracker tier = null!;

        /// <summary>Current job, its driver and the directed-order queue (system 9: AI).</summary>
        public Pawn_JobTracker jobs = null!;

        /// <summary>Cell-to-cell movement along whatever path the current job asked for (system 9: AI).</summary>
        public Pawn_PathFollower pather = null!;

        /// <summary>Weapons this pawn carries (RimWorld: <c>Pawn.equipment</c>).</summary>
        public Pawn_EquipmentTracker equipment = null!;

        /// <summary>Apparel this pawn is wearing (RimWorld: <c>Pawn.apparel</c>); see <see cref="Pawn_ApparelTracker"/>.</summary>
        public Pawn_ApparelTracker apparel = null!;

        /// <summary>What this pawn is holding in its hands while it hauls (RimWorld: <c>Pawn.carryTracker</c>);
        /// see <see cref="Pawn_CarryTracker"/>.</summary>
        public Pawn_CarryTracker carryTracker = null!;

        public Gender gender;
        public PawnKindDef? kindDef;
        public Name? Name;

        private Faction? factionInt;

        /// <summary>
        /// The civilization/faction this pawn belongs to, if any (RimWorld: <c>Pawn.Faction</c>). Set
        /// by <see cref="Generation.PawnGenerator"/> from <see cref="Generation.PawnGenerationRequest.Faction"/>;
        /// a pawn built directly (<c>new Pawn(def, name)</c>) has none.
        /// <para/>
        /// <b>A property rather than the plain field it was, for one reason:</b> a spawned pawn's faction is
        /// what files it in <see cref="AI.AttackTargetsCache"/>, and a change made behind that index's back
        /// would leave it looking for a raider in the wrong bucket. Recruiting a prisoner, releasing one and
        /// taming an animal all write this while the pawn stands on a map (RimWorld funnels the same three
        /// through <c>Pawn.SetFaction</c>, which notifies the same cache). Every read and every write is
        /// unchanged at the call site; only spawned writes now cost a re-file.
        /// </summary>
        public override Faction? Faction => factionInt;

        public override void SetFaction(Faction? newFaction) => faction = newFaction;

        public Faction? faction
        {
            get => factionInt;
            set
            {
                if (ReferenceEquals(factionInt, value)) return;
                Faction? old = factionInt;
                factionInt = value;
                Map?.mapPawns.AttackTargets.Notify_FactionChanged(this, old);

                // Which needs a pawn has depends on whose side they are on (Pawn_NeedsTracker.ShouldHaveNeed
                // reads colonistsOnly / colonistAndPrisonersOnly), and a pawn is built before it is
                // enfactioned — so the answer taken in the constructor is the answer for a factionless pawn,
                // and would stand forever without this. RimWorld re-runs the same sweep from Pawn.SetFaction.
                // Null-guarded because a Scribe load writes fields before the trackers exist.
                needs?.AddOrRemoveNeedsAsAppropriate();
            }
        }

        /// <summary>Environment sampler for seeker needs (beauty, comfort, outdoors, room); the map supplies it later.</summary>
        public IEnvironmentSampler? environment;

        /// <summary>
        /// The <see cref="Things.Corpse"/> holding this pawn's body, once it has died on a map (RimWorld:
        /// <c>Pawn.Corpse</c>, which reads the ThingOwner holding the pawn — this port has no container
        /// layer, so the corpse writes the link here instead; see <see cref="Things.Corpse.InnerPawn"/>).
        /// Null for a living pawn and for one that died unspawned, which leaves no body. Never Scribed: the
        /// corpse re-establishes it on load from the side that deep-saves the pawn.
        /// </summary>
        [Unsaved] public Things.Corpse? corpse;

        public Pawn()
        {
        }

        public Pawn(ThingDef def, string? name = null)
        {
            this.def = def ?? throw new ArgumentNullException(nameof(def));
            if (def.race == null) throw new ArgumentException("ThingDef " + def.defName + " has no race properties.", nameof(def));
            this.name = name;
            thingIDNumber = AllocateThingId();
            PostMake();
            InitializeTrackers();
            needs.AddOrRemoveNeedsAsAppropriate();
            if (RaceProps.Humanlike) workSettings.EnableAndInitialize();
        }

        public RaceProperties RaceProps => def.race!;

        /// <summary>A generated pawn's short name, else the nickname it was constructed with, else the species label.</summary>
        public override string Label => Name?.ToStringShort ?? name ?? def.label ?? def.defName;

        // ---- state other systems set; kept as plain flags until those systems land ----

        /// <summary>Set by the job system while the pawn is in bed asleep.</summary>
        public bool Asleep { get; set; }

        /// <summary>The body cannot act: pain shock, unconsciousness, no working legs, or forced (see <see cref="Pawn_HealthTracker.ForceDowned"/>).</summary>
        public bool Downed => health != null && health.Downed;

        public bool Dead => health != null && health.Dead;

        /// <summary>In a caravan or a pod: needs freeze.</summary>
        public bool Suspended { get; set; }

        public bool InMentalState => mindState.mentalStateHandler.InMentalState;

        public MentalStateDef? MentalStateDef => mindState.mentalStateHandler.CurStateDef;

        public bool Awake() => !Asleep && !Dead;

        /// <summary>Not standing: in bed or downed. Speeds healing (RimWorld posture).</summary>
        public bool Lying => Asleep || Downed;

        public float BodySize => RaceProps.baseBodySize * (ageTracker?.CurLifeStage?.bodySizeFactor ?? 1f);

        /// <summary>Multiplies every body part's hit points (RimWorld: <c>Pawn.HealthScale</c>), scaled by the current life stage.</summary>
        public virtual float HealthScale => RaceProps.baseHealthScale * (ageTracker?.CurLifeStage?.healthScaleFactor ?? 1f);

        /// <summary>Species hunger rate × hediff hunger factors × the current life stage's hunger factor × a
        /// gene-metabolism factor (<see cref="Genes.GeneTuning.HungerRateFactorFromMetabolism"/>) — the same
        /// seam every other hunger-rate contributor already joins, rather than a parallel calculation.</summary>
        public virtual float HungerRate => RaceProps.baseHungerRate * HungerRateFactorFromHealth
            * (ageTracker?.CurLifeStage?.hungerRateFactor ?? 1f)
            * (genes != null ? GeneTuning.HungerRateFactorFromMetabolism(genes.MetabolismTotal) : 1f);

        public virtual float HungerRateFactorFromHealth => health.hediffSet.HungerRateFactor;

        public virtual float RestFallFactorFromHealth => health.hediffSet.RestFallFactor;

        /// <summary>Rest gain multiplier (RimWorld: <c>StatDefOf.RestRateMultiplier</c>) — capacity-factored by
        /// BloodPumping/Metabolism/Breathing, so a wounded heart or lungs slow rest gain; beds raise it later
        /// through <see cref="Need_Rest.lastRestEffectiveness"/>, which this stat does not carry (RimWorld
        /// applies bed effectiveness as a separate multiplier alongside the stat, not through it).</summary>
        public virtual float RestRateMultiplier => this.GetStatValue(StatDefOf.RestRateMultiplier);

        /// <summary>Immunity gain multiplier while sick (RimWorld: <c>StatDefOf.ImmunityGainSpeed</c>).</summary>
        public virtual float ImmunityGainSpeed => this.GetStatValue(StatDefOf.ImmunityGainSpeed);

        /// <summary>Pain level that downs the pawn (RimWorld: <c>StatDefOf.PainShockThreshold</c>).</summary>
        public virtual float PainShockThreshold => this.GetStatValue(StatDefOf.PainShockThreshold);

        /// <summary>Mood level under which minor breaks become possible (RimWorld: <c>StatDefOf.MentalBreakThreshold</c>,
        /// a race's own <c>statBases</c> entry rather than a <see cref="RaceProperties"/> field — see the Human
        /// ThingDef's content).</summary>
        public virtual float MentalBreakThreshold => this.GetStatValue(StatDefOf.MentalBreakThreshold);

        /// <summary>Scales indirect (learning-by-doing) skill XP (RimWorld: <c>StatDefOf.GlobalLearningFactor</c>).</summary>
        public virtual float GlobalLearningFactor => this.GetStatValue(StatDefOf.GlobalLearningFactor);

        /// <summary>
        /// Work tags disabled by traits, backstories and genes. RimWorld also folds in health (e.g. a missing
        /// arm barring Violent-tagged work); that joins here once its system lands.
        /// </summary>
        public virtual WorkTags CombinedDisabledWorkTags =>
            story.DisabledWorkTagsBackstoryAndTraits | (genes?.CombinedDisabledWorkTags ?? WorkTags.None);

        public bool WorkTagIsDisabled(WorkTags tags) => (CombinedDisabledWorkTags & tags) != WorkTags.None;

        /// <summary>True for every non-Humanlike pawn, or when the combined disabled tags hit this work type's
        /// own tags or <see cref="WorkTags.AllWork"/>.</summary>
        public bool WorkTypeIsDisabled(WorkTypeDef workType)
        {
            if (workType == null) throw new ArgumentNullException(nameof(workType));
            if (!RaceProps.Humanlike) return true;
            WorkTags combined = CombinedDisabledWorkTags;
            if ((combined & WorkTags.AllWork) != WorkTags.None) return true;
            return (workType.workTags & combined) != WorkTags.None;
        }

        public IEnumerable<WorkTypeDef> GetDisabledWorkTypes()
        {
            foreach (WorkTypeDef workType in DefDatabase<WorkTypeDef>.AllDefsListForReading)
            {
                if (WorkTypeIsDisabled(workType)) yield return workType;
            }
        }

        public bool HasHediff(HediffDef hediffDef) => health.hediffSet.HasHediff(hediffDef);

        /// <summary>
        /// Starvation builds malnutrition each food interval; eating again lets it fade at the same pace.
        /// Hunger also spends the pawn's hidden lifespan budget: malnutrition is survivable and still costs
        /// years, so a civilization that starves its people repeatedly buries them younger.
        /// <para/>
        /// <b>It takes no count of slices, and twice now it nearly did.</b>
        /// <c>Needs.Need_Food.NeedIntervalBulk</c> calls this once for a whole elapsed span where the
        /// per-interval path calls it every 150 ticks, so malnutrition accrues about 13× slow for a citizen
        /// nobody is watching. The correction — a <c>float intervals</c> argument, scaled by
        /// <c>elapsedTicks / IntervalTicks</c> — has been written and measured twice and reverted twice. See
        /// that method's own doc for both measurements and for what is actually still in the way.
        /// </summary>
        /// <summary>
        /// One interval of starving, or of not starving, applied to <c>Malnutrition</c>.
        ///
        /// <para/><paramref name="slices"/> is how many <see cref="Needs.Need.IntervalTicks"/> slices this
        /// one call stands for, and it exists so the bulk path can land where the per-interval path would
        /// have. The per-tick path calls this every 150 ticks and passes 1; a coarse-tier citizen is brought
        /// current in one bulk call covering many slices, and before this parameter existed that call still
        /// counted as one — so the same citizen accrued, and healed, malnutrition about thirteen times slower
        /// at Interval than at Full, for no reason anybody chose.
        ///
        /// <para/>It is a float rather than an int because a span is not generally a whole number of slices
        /// and rounding it down loses real time on every single call.
        /// </summary>
        public virtual void Notify_StarvationInterval(bool starving, float slices = 1f)
        {
            if (Dead || HediffDefOf.Malnutrition == null || slices <= 0f) return;
            float magnitude = HealthTuning.MalnutritionSeverityPerInterval * slices;
            HealthUtility.AdjustSeverity(this, HediffDefOf.Malnutrition,
                starving ? magnitude * StarvingFrailty() : -magnitude * WastingRecovery());
            if (starving)
            {
                ageTracker?.AdjustLifespan(-DemographyTuning.StarvationLifespanPenaltyDays * slices, "hunger");
            }
        }

        /// <summary>
        /// How fast a hungry body wins back what starving took, as a share of the rate it lost it (famine lane). Nothing
        /// while the person is still urgently hungry, and otherwise the share of the last season they spent eating
        /// enough (<see cref="Needs.Need_Food.WellFedShare"/>), never below <see cref="HealthTuning.WastingRecoveryFloor"/>.
        /// <para/><b>Why.</b> Malnutrition healed at the rate it grew the moment the stomach held anything, so a town on
        /// half rations, its people at zero for part of each day and eating a little in between, never wasted: in the
        /// round 5 playtests 118 people of seed 99 stood starving for weeks and none died of it, under a letter saying the
        /// weakest go first. Real hunger does not work that way. A body on too little food loses weight steadily, and the
        /// weight comes back slowly and only on full meals: the Minnesota starvation study's men took months of
        /// refeeding to recover what six months on half rations had cost, and in the Irish and Bengal famines people
        /// died after long stretches of too little, not of a single empty week. Not sourced as a number; pinned by tests
        /// that half rations kill and full meals heal.
        /// </summary>
        public float WastingRecovery()
        {
            Needs.Need_Food? food = needs?.food;
            if (food == null) return 1f;
            if (food.CurCategory >= Needs.HungerCategory.UrgentlyHungry) return 0f;
            return Math.Max(HealthTuning.WastingRecoveryFloor, food.WellFedShare);
        }

        /// <summary>
        /// How much faster than a grown body a person starves: a child or a baby has less to live on, and in every
        /// famine on record the youngest died first (the letter that tells of starving says so). One over the square
        /// root of the person's body size, from 1 for an adult to <see cref="HealthTuning.StarvingFrailtyMax"/> for a
        /// baby. People only; animals starve at the rate they always have. Not sourced as a number.
        /// </summary>
        public float StarvingFrailty()
        {
            if (RaceProps?.Humanlike != true) return 1f;
            float size = BodySize;
            if (size <= 0f) return HealthTuning.StarvingFrailtyMax;
            return Math.Min(HealthTuning.StarvingFrailtyMax, Math.Max(1f, 1f / (float)Math.Sqrt(size)));
        }

        public virtual void Notify_TraitsChanged() => Notify_DisabledWorkTagsChanged();

        /// <summary>
        /// Drops every cache that was computed from <see cref="CombinedDisabledWorkTags"/>. Traits are one
        /// input; genes are the other, and <see cref="Genes.Pawn_GeneTracker"/> raises this for the same reason
        /// <see cref="Notify_TraitsChanged"/> does. Without it a gene that bars work lands silently: the skill
        /// record has already cached "not disabled" from before the gene arrived, so the pawn keeps reporting a
        /// rolled level for work its germline forbids.
        /// </summary>
        public virtual void Notify_DisabledWorkTagsChanged()
        {
            skills?.Notify_SkillDisablesChanged();
            workSettings?.Notify_DisabledWorkTypesChanged();
        }

        /// <summary>
        /// This pawn just grew into (or, after a debug age change, back into) a different life stage
        /// (RimWorld: <c>LifeStageWorker.Notify_LifeStageStarted</c>, raised from the same place —
        /// <see cref="Pawn_AgeTracker"/>'s recompute). <paramref name="previousLifeStage"/> is the stage it
        /// left, null when the race defines none.
        ///
        /// <para/>A life stage is not read once and kept: every factor on it scales something that is
        /// recomputed constantly (<see cref="BodySize"/>, <see cref="HealthScale"/>,
        /// <see cref="HungerRate"/>, <c>Need_Food.MaxLevel</c>) and those all follow on their own. What does
        /// not follow on its own is anything <i>cached</i> off them, and anything that is a latched state
        /// rather than a computed value. Both are settled here, which is why this exists at all:
        /// <list type="bullet">
        /// <item><description>the health caches, because part max health is <c>hitPoints * HealthScale</c>
        /// and the crossing just changed it with no hediff involved;</description></item>
        /// <item><description>need levels, which are absolute amounts under a stage-scaled ceiling
        /// (<see cref="Needs.Pawn_NeedsTracker.Notify_LifeStageStarted"/>);</description></item>
        /// <item><description>downed, which is a latched state — a pawn held down by
        /// <see cref="LifeStageDef.alwaysDowned"/> gets up by leaving the stage, and nothing else would
        /// notice it had.</description></item>
        /// </list>
        /// </summary>
        public virtual void Notify_LifeStageStarted(LifeStageDef? previousLifeStage)
        {
            health?.hediffSet?.DirtyCache();
            needs?.Notify_LifeStageStarted();
            // Last, and after the cache drop above: this re-derives downed and dead, and both are read off
            // the caches this call just invalidated.
            health?.CheckForStateChange(null, null);
        }

        public virtual void Notify_Downed()
        {
            // A downed pawn cannot walk (CapableOf(Moving) fails), but a job with no pathing step left
            // (already-arrived toils, an in-progress wait) would otherwise keep ticking to completion.
            if (jobs?.curJob != null) jobs.EndCurrentJob(JobCondition.Incompletable, startNewJob: false);
        }

        /// <summary>
        /// The one funnel every death in this port passes through (<see cref="Pawn_HealthTracker.Kill"/>
        /// calls it however the pawn died) — and therefore where the body is made.
        /// <para/>
        /// The current job is ended <b>before</b> the body goes into the corpse, and that order is
        /// load-bearing: <see cref="Pawn_JobTracker.EndCurrentJob"/> releases this pawn's reservations
        /// through <c>pawn.Map</c>, which is null the moment <see cref="Things.CorpseMaker"/> takes it off
        /// the map — so ending afterwards would strand every claim this pawn held (a bench, a bed, the
        /// stockpile cell it was walking to) permanently reserved by a dead man.
        /// </summary>
        public virtual void Notify_Died()
        {
            mindState?.mentalStateHandler.ClearMentalStateDirect();
            if (jobs?.curJob != null) jobs.EndCurrentJob(JobCondition.Incompletable, startNewJob: false);
            Things.CorpseMaker.MakeAndSpawnCorpseFor(this);
        }

        /// <summary>Spreads per-pawn periodic work across ticks (RimWorld: <c>Gen.IsHashIntervalTick</c>).</summary>
        public bool IsHashIntervalTick(int interval)
        {
            return GenMath.PositiveMod(Find.TickManager.TicksGame + HashOffsetTicks(), interval) == 0;
        }

        /// <summary>
        /// This pawn's fixed phase within any hash interval (RimWorld: <c>Gen.HashOffset</c>, which hashes the
        /// thing id — it does not scale it).
        ///
        /// <para/><b>Why a hash and not a multiply.</b> This used to be <c>thingIDNumber * 3</c>, and ids are
        /// handed out consecutively, so the offsets were an arithmetic progression with step 3. Against an
        /// interval divisible by 3 only <c>interval / 3</c> phases were reachable at all, and the pawns piled
        /// three-deep onto each of them — three times the intended peak-tick cost for every system that
        /// spreads itself this way, and every one of the busy intervals is divisible by 3 (the constant think
        /// tree's 30, needs and mental-break checks at 150, bleeding at 60, healing at 600). Hashing the id
        /// spreads it over the whole modulus for any interval, which is what the idiom was for.
        ///
        /// <para/>The hash itself lives in <see cref="Sim.HashInterval"/>, shared with every other periodic
        /// system — <c>Building.CompTurretGun</c> and <c>Things.Fire</c> open-coded the same <c>* 3</c> and
        /// clustered the same way until they were brought onto it. See that helper for the constants, why the
        /// result is masked rather than <c>Math.Abs</c>'d, and what the behaviour is pinned by.
        ///
        /// <para/><see cref="HashOffsetTuning.UseLegacyMultiplyOffset"/> puts the old offset back for the
        /// bench's A/B and is never assigned by the sim; what that measured is in
        /// <c>docs/perf/hash-phasing.md</c>.
        /// </summary>
        public int HashOffsetTicks() =>
            HashOffsetTuning.UseLegacyMultiplyOffset
                ? HashOffsetTuning.LegacyOffsetTicks(thingIDNumber)
                : Sim.HashInterval.OffsetTicks(thingIDNumber);

        protected virtual void InitializeTrackers()
        {
            health ??= new Pawn_HealthTracker(this);
            needs ??= new Pawn_NeedsTracker(this);
            story ??= new Pawn_StoryTracker(this);
            mindState ??= new Pawn_MindState(this);
            skills ??= new Pawn_SkillTracker(this);
            workSettings ??= new Pawn_WorkSettings(this);
            ageTracker ??= new Pawn_AgeTracker(this);
            relations ??= new Pawn_RelationsTracker(this);
            genes ??= new Pawn_GeneTracker(this);
            training ??= new Pawn_TrainingTracker(this);
            tier ??= new Pawn_TierTracker(this);
            jobs ??= new Pawn_JobTracker(this);
            pather ??= new Pawn_PathFollower(this);
            equipment ??= new Pawn_EquipmentTracker(this);
            apparel ??= new Pawn_ApparelTracker(this);
            carryTracker ??= new Pawn_CarryTracker(this);
        }

        // ---- ITickable ----

        /// <summary>Full ticks every tick (system 9: AI's <c>Normal</c> list); Interval and Statistical sit on
        /// the <c>Long</c> list instead (<see cref="Pawn_TierTracker.TickerTypeFor"/>) — the dispatch by tier
        /// the brief this module was built from asked for, done by which tick list the pawn is <i>on</i> rather
        /// than by a per-tracker <c>if</c> inside this method.</summary>
        public override TickerType TickerType => tier != null ? Pawn_TierTracker.TickerTypeFor(tier.Tier) : base.TickerType;

        public override void Tick()
        {
            base.Tick();
            if (Dead || Suspended) return;
            // Defensive, not the mechanism: a Full-only pawn should never reach here from anywhere but the
            // Normal tick list, which TickerType above already restricts to Full. Guards a list/tier desync
            // rather than doing the tier's own work — see the class doc on TickerType.
            if (tier.Tier != PawnTier.Full) return;
            long p = TickProfiler.Begin();
            health.HealthTick();
            TickProfiler.End("pawn/health", p);
            if (Dead) return;
            p = TickProfiler.Begin();
            needs.NeedsTrackerTick();
            TickProfiler.End("pawn/needs", p);
            p = TickProfiler.Begin();
            mindState.MindStateTick();
            TickProfiler.End("pawn/mindState", p);
            p = TickProfiler.Begin();
            skills.SkillsTick();
            ageTracker.AgeTick();
            training.TrainingTrackerTick();
            apparel.ApparelTrackerTick();
            TickProfiler.End("pawn/skills+age+training+apparel", p);
            // Jobs run last: a job's think-tree choice and its toils' FailOn checks should see this tick's
            // fresh needs/health/mind-state numbers rather than last tick's, and nothing else this tick
            // reacts to a job starting, ending, or a pawn moving, so nothing needs to run after it.
            p = TickProfiler.Begin();
            jobs.JobTrackerTick();
            TickProfiler.End("pawn/jobs", p);
        }

        /// <summary>Where a non-Full pawn actually advances (system 11: tiering) — see <see cref="Pawn_TierTracker.CoarseTick"/>.</summary>
        public override void TickLong()
        {
            base.TickLong();
            if (Dead || Suspended) return;
            tier.CoarseTick();
        }

        // ---- Scribe ----

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref name, "name");
            Scribe_Values.Look(ref spawnedByIncident, "spawnedByIncident");
            bool asleep = Asleep, suspended = Suspended;
            Scribe_Values.Look(ref asleep, "asleep");
            Scribe_Values.Look(ref suspended, "suspended");
            Asleep = asleep; Suspended = suspended;

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                InitializeTrackers();
            }
            Pawn_HealthTracker? h = health;
            Scribe_Deep.Look(ref h, "healthTracker", this);
            health = h ?? new Pawn_HealthTracker(this);
            Pawn_NeedsTracker? n = needs;
            Scribe_Deep.Look(ref n, "needs", this);
            needs = n ?? new Pawn_NeedsTracker(this);
            Pawn_StoryTracker? s = story;
            Scribe_Deep.Look(ref s, "story", this);
            story = s ?? new Pawn_StoryTracker(this);
            Pawn_MindState? m = mindState;
            Scribe_Deep.Look(ref m, "mindState", this);
            mindState = m ?? new Pawn_MindState(this);
            Pawn_SkillTracker? sk = skills;
            Scribe_Deep.Look(ref sk, "skills", this);
            skills = sk ?? new Pawn_SkillTracker(this);
            Pawn_WorkSettings? ws = workSettings;
            Scribe_Deep.Look(ref ws, "workSettings", this);
            workSettings = ws ?? new Pawn_WorkSettings(this);
            Pawn_AgeTracker? at = ageTracker;
            Scribe_Deep.Look(ref at, "ageTracker", this);
            ageTracker = at ?? new Pawn_AgeTracker(this);
            Pawn_RelationsTracker? rel = relations;
            Scribe_Deep.Look(ref rel, "relations", this);
            relations = rel ?? new Pawn_RelationsTracker(this);
            Pawn_GeneTracker? gn = genes;
            Scribe_Deep.Look(ref gn, "genes", this);
            genes = gn ?? new Pawn_GeneTracker(this);
            Pawn_TrainingTracker? tr = training;
            Scribe_Deep.Look(ref tr, "training", this);
            training = tr ?? new Pawn_TrainingTracker(this);
            Pawn_TierTracker? tt = tier;
            Scribe_Deep.Look(ref tt, "tier", this);
            tier = tt ?? new Pawn_TierTracker(this);
            Pawn_JobTracker? j = jobs;
            Scribe_Deep.Look(ref j, "jobs", this);
            jobs = j ?? new Pawn_JobTracker(this);
            Pawn_PathFollower? pf = pather;
            Scribe_Deep.Look(ref pf, "pather", this);
            pather = pf ?? new Pawn_PathFollower(this);
            Pawn_EquipmentTracker? eq = equipment;
            Scribe_Deep.Look(ref eq, "equipment", this);
            equipment = eq ?? new Pawn_EquipmentTracker(this);
            Pawn_ApparelTracker? ap = apparel;
            Scribe_Deep.Look(ref ap, "apparel", this);
            apparel = ap ?? new Pawn_ApparelTracker(this);
            // A save written before pawns carried anything has no node here and loads an empty pair of hands.
            Pawn_CarryTracker? ct = carryTracker;
            Scribe_Deep.Look(ref ct, "carryTracker", this);
            carryTracker = ct ?? new Pawn_CarryTracker(this);
            Scribe_Values.Look(ref gender, "gender", Gender.None);
            PawnKindDef? kd = kindDef;
            Scribe_Defs.Look(ref kd, "kindDef");
            kindDef = kd;
            Name? nm = Name;
            Scribe_Deep.Look(ref nm, "fullName");
            Name = nm;
            Faction? f = faction;
            Scribe_References.Look(ref f, "faction");
            faction = f;
        }
    }

    /// <summary>What the surroundings offer a seeker need; the map supplies real values later.</summary>
    public interface IEnvironmentSampler
    {
        /// <summary>Instant level in [0, 1] for an environment-driven need, or null to use the need's default.</summary>
        float? InstantLevelFor(NeedDef need, Pawn pawn);
    }
}
