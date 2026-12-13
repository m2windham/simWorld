using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>
    /// One unfinished research project that gates the next era — part of an era's spine
    /// (<see cref="EraDef.SpineProjects"/>) — and where it stands.
    /// </summary>
    public sealed class EraGateLine
    {
        internal EraGateLine(string defName, string label, bool isCurrent, bool canStartNow,
            float progressPercent, IReadOnlyList<string> lockedBehind)
        {
            DefName = defName;
            Label = label;
            IsCurrent = isCurrent;
            CanStartNow = canStartNow;
            ProgressPercent = progressPercent;
            LockedBehind = lockedBehind;
        }

        /// <summary>The handle <see cref="GodCommands.SetResearchProject"/> takes.</summary>
        public string DefName { get; }

        public string Label { get; }

        /// <summary>Whether this is the project being researched right now.</summary>
        public bool IsCurrent { get; }

        /// <summary>Whether it can be picked now — the same test <see cref="ResearchProjectOption.CanStartNow"/>
        /// carries and <see cref="GodCommands.SetResearchProject"/> refuses against.</summary>
        public bool CanStartNow { get; }

        /// <summary>0-1.</summary>
        public float ProgressPercent { get; }

        /// <summary>Visible prerequisites still unfinished, by label; see
        /// <see cref="ResearchProjectOption.LockedBehind"/> for why hidden ones are never named.</summary>
        public IReadOnlyList<string> LockedBehind { get; }
    }

    /// <summary>One thing besides research the era asks before the civilization leaves it
    /// (<see cref="EraDef.conditions"/>), and where it stands.</summary>
    public sealed class EraConditionLine
    {
        internal EraConditionLine(string label, float current, float target, bool met, EraConditionUnit unit)
            : this(label, current, target, met, unit, EraConditionBlocker.None, 0)
        {
        }

        internal EraConditionLine(string label, float current, float target, bool met, EraConditionUnit unit,
            EraConditionBlocker blocker, int daysUnchanged)
        {
            Unit = unit;
            Label = label;
            Reading = current;
            Current = target > 0f && current > target ? target : current;
            Target = target;
            IsMet = met;
            Blocker = met ? null : blocker.Blocker;
            Lever = met ? null : blocker.Lever;
            DaysUnchanged = met ? 0 : daysUnchanged;
            Text = TextFor(label, current, target, met, unit, Blocker, Lever, DaysUnchanged);
        }

        /// <summary>What is in the way of an unmet condition, in the sim's own words ("waits on Electricity research
        /// (not the research focus)", "nothing calls for bronze: ..."); null when met, when the work is under way, or
        /// when nothing can be named (<see cref="EraConditionBlockers"/>). A fact, never advice: show it verbatim.</summary>
        public string? Blocker { get; }

        /// <summary>The control the player holds that starts an unmet condition ("a smithy can be placed from the town's build menu",
        /// "the Break the sod edict puts every hand in the fields"); null when none can honestly be
        /// named.</summary>
        public string? Lever { get; }

        /// <summary>Whole days the reading has not moved, counted from the day the town entered the era; 0 for a met
        /// condition. Never a countdown: it says how long the town has stood still, not how long is left.</summary>
        public int DaysUnchanged { get; }

        /// <summary>What is asked, in the player's words.</summary>
        public string Label { get; }

        /// <summary>Progress toward <see cref="Target"/>, in its units (a share, days of food, people, buildings),
        /// stopping at the target: a host that writes "(Current of Target)" reads "(10 of 10)" once the
        /// condition is met, not the fourth playtest's "Food in store for 10 days (95 of 10)". The reading
        /// itself, past the target or not, is <see cref="Reading"/>.</summary>
        public float Current { get; }

        /// <summary>The reading now, uncapped: 95 days of food held against a target of 10 is 95 here.</summary>
        public float Reading { get; }

        /// <summary>The whole line in words, composed here so every host says the same thing: "Food in store for
        /// 10 days: 95 days' worth held", "20 people: 14 so far", "Everyone housed: 80% are". An unmet line carries
        /// its <see cref="Blocker"/> and <see cref="Lever"/> after the reading: "50 bronze cast: none yet; waits on
        /// Bronze research (not the research focus)".</summary>
        public string Text { get; }

        public float Target { get; }

        /// <summary>What <see cref="Current"/> and <see cref="Target"/> count. A <see cref="EraConditionUnit.Share"/>
        /// is 0-1, to be shown as a percentage ("Everyone housed" at 1 reads 100%, not "1 of 1").</summary>
        public EraConditionUnit Unit { get; }

        public bool IsMet { get; }

        private static string TextFor(string label, float reading, float target, bool met, EraConditionUnit unit,
            string? blocker, string? lever, int daysUnchanged)
        {
            string text = label + ": " + StateFor(reading, met, unit);
            if (met) return text;
            // Lane L2: the cause and the lever after the reading. A stall's age is named once it has lasted a
            // season (15 days), since a slow week is not a stall.
            if (daysUnchanged >= 15 && reading > 0f) text += ", unchanged for " + daysUnchanged + " days";
            if (blocker != null) text += "; " + blocker;
            if (lever != null) text += "; " + lever;
            return text;
        }

        /// <summary>The reading in words: "30 made so far", "none yet", "95 days' worth held".</summary>
        internal static string StateFor(float reading, bool met, EraConditionUnit unit)
        {
            // "0 stand so far" read as a count of nothing for months; "none yet" says the same thing plainly.
            if (!met && reading <= 0f && unit is EraConditionUnit.Made or EraConditionUnit.PoweredDays
                or EraConditionUnit.Buildings or EraConditionUnit.People)
            {
                return "none yet";
            }
            string n = reading >= 10f || reading == (float)System.Math.Round(reading)
                ? reading.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                : reading.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            return unit switch
            {
                EraConditionUnit.Share => (reading * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "% now",
                EraConditionUnit.Days => n + (n == "1" ? " day's" : " days'") + " worth held",
                EraConditionUnit.People => n + (met ? " now" : " so far"),
                EraConditionUnit.Made => n + " made" + (met ? "" : " so far"),
                EraConditionUnit.PoweredDays => n + (n == "1" ? " day" : " days") + (met ? "" : " so far"),
                _ => n + (n == "1" ? " stands" : " stand") + (met ? "" : " so far"),
            };
        }
    }

    /// <summary>
    /// The era the civilization is in, what it takes to leave it, and what entering it changed.
    ///
    /// <para/><b>The era model</b> (<c>docs/design/era-progression.md</c> §1): the civilization is in
    /// <see cref="CurrentEraDefName"/> (<see cref="ResearchManager.CurrentEra"/>) while it learns that era's
    /// research; it works toward <see cref="NextEraDefName"/>, which it enters once the current era's research
    /// spine is finished and its conditions are met. The gates counted here are the current era's.
    ///
    /// <para/><b>Why this exists beside <see cref="CivilizationSummary.EraProgress"/>.</b> That number is the
    /// share of <i>every</i> project tagged with the current era that is finished. The era turns on its spine
    /// (<see cref="EraDef.IsComplete"/>), the projects some other project depends on, and its conditions — so a
    /// playtester who had researched fifteen projects in 25 days saw "Sticks and stones" and a bar that said
    /// nothing about what would move it. This lists what is missing, by name.
    ///
    /// <para/>The older names stay for the host that binds them: <see cref="FrontierEraDefName"/> is the era whose
    /// gates are counted, which is now the current era, and <see cref="ReachedEraDefName"/> is the era mastered,
    /// the one before it.
    /// </summary>
    public sealed class EraOutlook
    {
        internal EraOutlook(
            EraDef? current, EraDef? next, EraDef? mastered,
            int gatesFinished, int gatesTotal, bool gatesAreWholeEra,
            int eraProjectsFinished, int eraProjectsTotal,
            IReadOnlyList<EraGateLine> missingGates,
            IReadOnlyList<EraConditionLine> conditions,
            EraDef? rivalEra, EraDef? rivalArmsEra, float researchProgress = 1f)
        {
            ResearchProgress = researchProgress;
            CurrentEraDefName = current?.defName;
            CurrentEraLabel = current?.LabelCap;
            NextEraDefName = next?.defName;
            NextEraLabel = next?.LabelCap;
            List<EraDef> ladder = ResearchManager.OrderedEras();
            CurrentEraOrder = current == null ? -1 : ladder.IndexOf(current);
            NextEraOrder = next == null ? (int?)null : ladder.IndexOf(next);
            EraCount = ladder.Count;
            ReachedEraDefName = mastered?.defName;
            ReachedEraLabel = mastered?.LabelCap;
            FrontierEraDefName = next == null && current != null && current.IsComplete ? null : current?.defName;
            FrontierEraLabel = FrontierEraDefName == null ? null : current?.LabelCap;
            GatesFinished = gatesFinished;
            GatesTotal = gatesTotal;
            GatesAreWholeEra = gatesAreWholeEra;
            EraProjectsFinished = eraProjectsFinished;
            EraProjectsTotal = eraProjectsTotal;
            MissingGates = missingGates;
            Conditions = conditions;
            RivalEraDefName = rivalEra?.defName;
            RivalEraLabel = rivalEra?.LabelCap;
            RivalArmsEraDefName = rivalArmsEra?.defName;
            RivalLead = rivalEra != null && current != null ? rivalEra.order - current.order : 0;

            var edicts = new List<string>();
            var buildings = new List<string>();
            var houses = new List<string>();
            if (current != null)
            {
                foreach (God.EdictDef e in EraUnlocks.EdictsOpened(current)) edicts.Add(e.defName);
                foreach (ThingDef t in EraUnlocks.Buildings(current)) buildings.Add(t.defName);
                foreach (Building.DwellingDef d in EraUnlocks.Dwellings(current)) houses.Add(d.defName);
            }
            EdictsOpenedHere = edicts;
            BuildingsOfThisEra = buildings;
            DwellingsOfThisEra = houses;
            NewInThisEra = current == null ? new List<string>() : EraUnlocks.Describe(current);
        }

        /// <summary>The era the civilization is in: learning its research, issuing its edicts.</summary>
        public string? CurrentEraDefName { get; }

        public string? CurrentEraLabel { get; }

        /// <summary>The era it is working toward; null in the last era.</summary>
        public string? NextEraDefName { get; }

        public string? NextEraLabel { get; }

        /// <summary>Where the current era stands on the ladder: 0 for the first era, counting up in the order the
        /// core walks for progress (<see cref="EraDef.order"/>). -1 only when no era is loaded. A host bands by
        /// this ("before Bronze", "Industrial or later") rather than by naming defNames, so an era the core adds
        /// or renames lands in the right band without a host edit.</summary>
        public int CurrentEraOrder { get; }

        /// <summary>The <see cref="CurrentEraOrder"/> of <see cref="NextEraDefName"/>; null in the last era.</summary>
        public int? NextEraOrder { get; }

        /// <summary>How many eras the ladder holds, so the last one is <c>EraCount - 1</c>.</summary>
        public int EraCount { get; }

        /// <summary>The era mastered: the one before the current era; null in the first.</summary>
        public string? ReachedEraDefName { get; }

        public string? ReachedEraLabel { get; }

        /// <summary>The era whose gates are counted: the current era, until the last era's research is done.</summary>
        public string? FrontierEraDefName { get; }

        public string? FrontierEraLabel { get; }

        /// <summary>Gating projects of the current era already finished.</summary>
        public int GatesFinished { get; }

        /// <summary>Gating projects of the current era in all.</summary>
        public int GatesTotal { get; }

        /// <summary>True when the current era has no spine and so every one of its projects gates it
        /// (<see cref="EraDef.IsComplete"/>'s fallback); the count above is then the whole era.</summary>
        public bool GatesAreWholeEra { get; }

        /// <summary>The conditions of the current era, met or not, in content order.</summary>
        public IReadOnlyList<EraConditionLine> Conditions { get; }

        /// <summary>Every condition of the current era holds.</summary>
        public bool ConditionsMet
        {
            get
            {
                for (int i = 0; i < Conditions.Count; i++)
                {
                    if (!Conditions[i].IsMet) return false;
                }
                return true;
            }
        }

        /// <summary>
        /// 0-1: how far the way into the next era is open, which is the bar a player should be shown. The way has
        /// one part for the era's research and one for each condition, all of equal weight: the research part is
        /// <see cref="ResearchProgress"/>, and each condition counts its own share done (<c>Current / Target</c>,
        /// at most 1), so a condition at nothing counts nothing. 1 with nothing asked.
        ///
        /// <para/><b>Changed meaning (lane L2, goals C3).</b> Until Dec 2026 each gate and each met condition counted
        /// one whole unit, so a Bronze era with its research done and both its asks at zero read 89%, and the
        /// Industrial bar sat at 95% for 60 days while its grid had not run a day. Real-life analogue: earned-value
        /// accounting, where a task 0% done earns 0 however many other tasks are finished.
        /// </summary>
        public float Progress
        {
            get
            {
                int parts = (GatesTotal > 0 ? 1 : 0) + Conditions.Count;
                if (parts == 0) return 1f;
                float done = GatesTotal > 0 ? ResearchProgress : 0f;
                for (int i = 0; i < Conditions.Count; i++) done += ConditionShare(Conditions[i]);
                return done / parts;
            }
        }

        /// <summary>0-1: the share of the gating research done, by research points (each gate priced as the town
        /// pays for it, <see cref="EraPacing.CostFactorFor"/>, with the work already put into an unfinished one), so
        /// one long project left reads as the long road it is. 1 with no gates.</summary>
        public float ResearchProgress { get; }

        private static float ConditionShare(EraConditionLine line)
        {
            if (line.IsMet) return 1f;
            if (line.Target <= 0f) return 0f;
            return System.Math.Clamp(line.Current / line.Target, 0f, 1f);
        }

        /// <summary>Every project of the current era finished, gating or not — the context line ("15 of 22
        /// researched"), never the progress.</summary>
        public int EraProjectsFinished { get; }

        public int EraProjectsTotal { get; }

        /// <summary>The gating projects still unfinished, in content order. Empty once the research is done,
        /// whatever the conditions say.</summary>
        public IReadOnlyList<EraGateLine> MissingGates { get; }

        /// <summary>The edicts the current era opened (<see cref="God.EdictDef.requiredEra"/>), by defName.</summary>
        public IReadOnlyList<string> EdictsOpenedHere { get; }

        /// <summary>Buildings whose research belongs to the current era, by defName.</summary>
        public IReadOnlyList<string> BuildingsOfThisEra { get; }

        /// <summary>Houses of the current era (<see cref="Building.DwellingDef.era"/>), by defName.</summary>
        public IReadOnlyList<string> DwellingsOfThisEra { get; }

        /// <summary>The era-turn letter's own lines about the current era (<see cref="EraUnlocks.Describe"/>).</summary>
        public IReadOnlyList<string> NewInThisEra { get; }

        /// <summary>The era rival civilizations are in (<see cref="Factions.FactionAdvancement.RivalEra"/>).</summary>
        public string? RivalEraDefName { get; }

        public string? RivalEraLabel { get; }

        /// <summary>The era whose raiders the rivals field: the one before theirs, as the civilization's own arms
        /// are the era it has mastered. Null while they have mastered none.</summary>
        public string? RivalArmsEraDefName { get; }

        /// <summary>Eras the rivals are ahead (positive) or behind (negative) of the civilization.</summary>
        public int RivalLead { get; }

        private RenewalSummary? renewal;

        /// <summary>How far the town has rebuilt itself in this era's forms (<see cref="RenewalSummary"/>). Built
        /// the first time it is read, like <see cref="GodViewSnapshot.Era"/> itself.</summary>
        public RenewalSummary Renewal => renewal ??= RenewalSummary.Capture();

        private EraPathView? path;
        private bool pathCaptured;

        /// <summary>The era's civic path and the choice of it (<see cref="EraPathView"/>, host ux-plan 2.5); null when
        /// the current era offers none. Built the first time it is read.</summary>
        public EraPathView? Path
        {
            get
            {
                if (!pathCaptured)
                {
                    path = EraPathView.Capture();
                    pathCaptured = true;
                }
                return path;
            }
        }

        private IReadOnlyList<string>? pathsTaken;

        /// <summary>Every path the civilization has followed, one per era that offered any, oldest first, by defName:
        /// the run's story of the ages ("tillage, then the palace, then letters").</summary>
        public IReadOnlyList<string> PathsTaken => pathsTaken ??= EraPathView.TakenDefNames();

        private IReadOnlyList<EraPathTaken>? pathHistory;

        /// <summary><see cref="PathsTaken"/> with each era's and path's label and whether the player chose it, oldest
        /// first, for the path history ("tillage, then the palace, then letters"; host request REQ 010).</summary>
        public IReadOnlyList<EraPathTaken> PathHistory => pathHistory ??= EraPathView.History();

        internal static EraOutlook Capture()
        {
            ResearchManager manager = Find.ResearchManager;
            EraDef? current = manager.CurrentEra;
            EraDef? next = manager.NextEra;
            EraDef? mastered = manager.MasteredEra;
            EraDef? rival = Factions.FactionAdvancement.RivalEra();
            EraDef? rivalArms = Factions.FactionAdvancement.ArmsEra(rival);

            if (current == null)
            {
                return new EraOutlook(null, null, null, 0, 0, false, 0, 0, new List<EraGateLine>(),
                    new List<EraConditionLine>(), rival, rivalArms);
            }

            IReadOnlyList<ResearchProjectDef> spine = current.SpineProjects;
            bool whole = spine.Count == 0;
            IReadOnlyList<ResearchProjectDef> gates = whole ? current.Projects : spine;

            ResearchProjectDef? researching = manager.CurrentProj;
            int finished = 0;
            float pointsTotal = 0f, pointsDone = 0f;
            var missing = new List<EraGateLine>();
            for (int i = 0; i < gates.Count; i++)
            {
                ResearchProjectDef p = gates[i];
                float points = System.Math.Max(p.baseCost, 0f) * EraPacing.CostFactorFor(p);
                pointsTotal += points;
                if (p.IsFinished)
                {
                    pointsDone += points;
                    finished++;
                    continue;
                }
                pointsDone += points * p.ProgressPercent;
                ResearchProjectOption option = ResearchProjectOption.For(p, p == researching);
                missing.Add(new EraGateLine(
                    p.defName, p.LabelCap, option.IsCurrent, option.CanStartNow, option.ProgressPercent,
                    option.LockedBehind));
            }

            int eraFinished = 0;
            IReadOnlyList<ResearchProjectDef> all = current.Projects;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].IsFinished) eraFinished++;
            }

            // The last era leads nowhere: nothing to leave it for, so nothing it asks.
            var conditions = new List<EraConditionLine>();
            if (next != null && current.conditions.Count > 0)
            {
                EraConditionContext context = EraConditionContext.Now();
                EraGoalWatch goals = Find.God.EraGoals;
                for (int i = 0; i < current.conditions.Count; i++)
                {
                    EraCondition c = current.conditions[i];
                    bool met = c.IsMet(context);
                    conditions.Add(new EraConditionLine(c.Label, c.Current(context), c.Target, met, c.Unit,
                        met ? EraConditionBlocker.None : EraConditionBlockers.Explain(c, context),
                        goals.DaysUnchanged(current, i)));
                }
            }

            float researchProgress = gates.Count == 0 ? 1f
                : pointsTotal > 0f ? pointsDone / pointsTotal : (float)finished / gates.Count;
            return new EraOutlook(current, next, mastered, finished, gates.Count, whole, eraFinished, all.Count,
                missing, conditions, rival, rivalArms, researchProgress);
        }
    }

    public sealed partial class GodViewSnapshot
    {
        private EraOutlook? era;

        /// <summary>
        /// The era the civilization is in and what stands between it and the next — see <see cref="EraOutlook"/>.
        /// Built the first time it is read and cached on this snapshot, like <see cref="Research"/>.
        /// </summary>
        public EraOutlook Era => era ??= EraOutlook.Capture();
    }
}
