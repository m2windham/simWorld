using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>Which way an effect line cuts for the player: the host inks a gain and a cost differently. The
    /// values are the request's own (+1, -1, 0), so a host may read them as ints.</summary>
    public enum EffectSide
    {
        Cost = -1,
        Neutral = 0,
        Gain = 1,
    }

    /// <summary>One line of what a path does, with the side it falls on (host request REQ 010).</summary>
    public sealed class EraPathEffect
    {
        internal EraPathEffect(string text, EffectSide side)
        {
            Text = text;
            Side = side;
        }

        /// <summary>The line in the player's words, the same string <see cref="EraPathOption.Effects"/> carries.</summary>
        public string Text { get; }

        /// <summary>Whether it helps or hurts the town, judged from the player's side: research costing less is a
        /// gain, a stat that falls is a cost unless lower is better for it (<see cref="StatDef.higherIsBetter"/>).</summary>
        public EffectSide Side { get; }
    }

    /// <summary>One civic path the current era offers (<see cref="EraPathDef"/>), as the choice card shows it.</summary>
    public sealed class EraPathOption
    {
        internal EraPathOption(EraPathDef def, bool isCurrent, string? refusal)
        {
            DefName = def.defName;
            Label = def.LabelCap;
            Description = def.description ?? "";
            IsDefault = def.isDefault;
            IsCurrent = isCurrent;
            CanChoose = refusal == null;
            RefusalReason = refusal;
            EffectLines = EffectsOf(def);
            var texts = new List<string>(EffectLines.Count);
            for (int i = 0; i < EffectLines.Count; i++) texts.Add(EffectLines[i].Text);
            Effects = texts;
        }

        /// <summary>The handle <see cref="GodCommands.ChooseEraPath"/> takes.</summary>
        public string DefName { get; }

        public string Label { get; }

        public string Description { get; }

        /// <summary>The path the town takes when nobody chooses.</summary>
        public bool IsDefault { get; }

        /// <summary>The path in force now.</summary>
        public bool IsCurrent { get; }

        /// <summary>Whether <see cref="GodCommands.ChooseEraPath"/> would take it now (true for the current path
        /// while the choice is open: naming it confirms it).</summary>
        public bool CanChoose { get; }

        /// <summary>Why it cannot be chosen, in the words the command would refuse with; null when it can.</summary>
        public string? RefusalReason { get; }

        /// <summary>What it does, one line per lever, built from the def's own fields so a line can never describe a
        /// mechanism the path does not carry (the same rule as <see cref="EdictOption.Effects"/>).</summary>
        public IReadOnlyList<string> Effects { get; }

        /// <summary><see cref="Effects"/> line for line, each with the side it falls on, so a host can ink gains and
        /// costs without a second description of the mechanism (host request REQ 010).</summary>
        public IReadOnlyList<EraPathEffect> EffectLines { get; }

        /// <summary>The lines and their sides, built from the def's levers. A lever's side is the sign of its change
        /// times whether more of it helps the town: more edicts, wider fields and longer quiet after a raid help;
        /// dearer research and dearer ore hurt.</summary>
        internal static List<EraPathEffect> EffectsOf(EraPathDef def)
        {
            var lines = new List<EraPathEffect>();
            for (int i = 0; i < def.statFactors.Count; i++)
            {
                StatModifier m = def.statFactors[i];
                if (m.stat != null) AddStat(lines, m.stat, (m.value - 1f) * 100f);
            }
            for (int i = 0; i < def.statOffsets.Count; i++)
            {
                StatModifier m = def.statOffsets[i];
                if (m.stat != null) AddStat(lines, m.stat, m.value * 100f);
            }
            if (def.edictSlotOffset != 0)
            {
                int n = def.edictSlotOffset;
                lines.Add(new EraPathEffect(n > 0
                    ? (n == 1 ? "One more edict" : n + " more edicts") + " can stand at once."
                    : (n == -1 ? "One fewer edict" : -n + " fewer edicts") + " can stand at once.",
                    SideOf(n, moreIsBetter: true)));
            }
            AddFactor(lines, def.fieldSizeFactor, true, "Fields are kept {0}% larger.", "Fields are kept {0}% smaller.");
            AddFactor(lines, def.raidDeterrenceFactor, true,
                "A beaten-off raid keeps raiders away {0}% longer.", "A beaten-off raid keeps raiders away {0}% less long.");
            AddFactor(lines, def.researchCostFactor, false, "Research costs {0}% more.", "Research costs {0}% less.");
            AddFactor(lines, def.importCostFactor, false,
                "Ore bought by caravan costs {0}% more.", "Ore bought by caravan costs {0}% less.");
            float mood = EdictOption.MoodOf(def.moodThought);
            if (mood != 0f)
            {
                lines.Add(new EraPathEffect("Mood " + EdictOption.Signed(mood) + " for the whole age.",
                    SideOf(mood, moreIsBetter: true)));
            }
            return lines;
        }

        private static void AddStat(List<EraPathEffect> lines, StatDef stat, float percent) =>
            lines.Add(new EraPathEffect(EdictOption.StatLine(stat, percent), SideOf(percent, stat.higherIsBetter)));

        private static void AddFactor(List<EraPathEffect> lines, float factor, bool moreIsBetter, string more, string less)
        {
            if (factor == 1f) return;
            float percent = (float)System.Math.Round(System.Math.Abs(factor - 1f) * 100f);
            lines.Add(new EraPathEffect(string.Format(CultureInfo.InvariantCulture, factor > 1f ? more : less, percent),
                SideOf(factor - 1f, moreIsBetter)));
        }

        private static EffectSide SideOf(float change, bool moreIsBetter)
        {
            if (change == 0f) return EffectSide.Neutral;
            return (change > 0f) == moreIsBetter ? EffectSide.Gain : EffectSide.Cost;
        }
    }

    /// <summary>One era's path in the run's history (<see cref="EraOutlook.PathHistory"/>): the era, the path the
    /// town followed through it, and whether the player chose it or the town took the default.</summary>
    public sealed class EraPathTaken
    {
        internal EraPathTaken(EraPathDef path, bool chosenByPlayer)
        {
            EraDefName = path.era?.defName ?? "";
            EraLabel = path.era?.LabelCap ?? "";
            PathDefName = path.defName;
            PathLabel = path.LabelCap;
            ChosenByPlayer = chosenByPlayer;
        }

        public string EraDefName { get; }

        public string EraLabel { get; }

        public string PathDefName { get; }

        public string PathLabel { get; }

        /// <summary>The player named this path, rather than the town taking the default. False for the current era
        /// while its choice is still open.</summary>
        public bool ChosenByPlayer { get; }
    }

    /// <summary>
    /// The era's civic path and the choice of it (host ux-plan 2.5, core request C2): what the town follows now,
    /// whether the player can still choose, and every path the era offers with what each does. Null on
    /// <see cref="EraOutlook.Path"/> when the current era offers no path (the first era) or a save from before
    /// paths existed has not turned an era since. Answer with <see cref="GodCommands.ChooseEraPath"/>.
    /// </summary>
    public sealed class EraPathView
    {
        internal EraPathView(EraPaths paths, IReadOnlyList<EraPathOption> options)
        {
            EraPathDef? current = paths.Current;
            CurrentPathDefName = current?.defName;
            CurrentPathLabel = current?.LabelCap;
            ChosenByPlayer = paths.ChosenByPlayer;
            ChoiceTicksLeft = paths.TicksLeftToChoose;
            Options = options;
            string? fallback = null;
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].IsDefault) fallback = options[i].DefName;
            }
            DefaultPathDefName = fallback;
        }

        /// <summary>The path in force; null only while the era offers paths but none has been taken (a save from
        /// before paths existed).</summary>
        public string? CurrentPathDefName { get; }

        public string? CurrentPathLabel { get; }

        /// <summary>Whether the player named the current path, rather than the town taking the default.</summary>
        public bool ChosenByPlayer { get; }

        /// <summary>The choice is still open: the town has taken <see cref="CurrentPathDefName"/> and it stands if
        /// <see cref="ChoiceTicksLeft"/> runs out.</summary>
        public bool AwaitingChoice => ChoiceTicksLeft.HasValue;

        /// <summary>Game ticks left to choose while <see cref="AwaitingChoice"/>; null otherwise.</summary>
        public int? ChoiceTicksLeft { get; }

        /// <summary><see cref="ChoiceTicksLeft"/> as "2 days"; null when no choice is open.</summary>
        public string? ChoiceTimeLeftText =>
            ChoiceTicksLeft.HasValue ? GenDate.ToStringTicksToPeriod(ChoiceTicksLeft.Value) : null;

        /// <summary>The path the town takes unprompted.</summary>
        public string? DefaultPathDefName { get; }

        /// <summary>Every path the current era offers, in content order.</summary>
        public IReadOnlyList<EraPathOption> Options { get; }

        internal static EraPathView? Capture()
        {
            EraPaths paths = Find.God.EraPaths;
            List<EraPathDef> offered = EraPathDef.PathsFor(Find.ResearchManager.CurrentEra);
            if (offered.Count == 0) return null;
            var options = new List<EraPathOption>(offered.Count);
            for (int i = 0; i < offered.Count; i++)
            {
                options.Add(new EraPathOption(offered[i], offered[i] == paths.Current, paths.RefusalFor(offered[i])));
            }
            return new EraPathView(paths, options);
        }

        /// <summary>The defNames of the paths followed so far, one per era that offered any, oldest first.</summary>
        internal static List<string> TakenDefNames()
        {
            IReadOnlyList<EraPathDef> taken = Find.God.EraPaths.Taken;
            var names = new List<string>(taken.Count);
            for (int i = 0; i < taken.Count; i++) names.Add(taken[i].defName);
            return names;
        }

        /// <summary>The paths followed so far with their eras and labels, oldest first.</summary>
        internal static List<EraPathTaken> History()
        {
            EraPaths paths = Find.God.EraPaths;
            IReadOnlyList<EraPathDef> taken = paths.Taken;
            var history = new List<EraPathTaken>(taken.Count);
            for (int i = 0; i < taken.Count; i++) history.Add(new EraPathTaken(taken[i], paths.TakenByPlayer(i)));
            return history;
        }
    }
}
