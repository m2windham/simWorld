using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.God.View
{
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
            Effects = EffectsOf(def);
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

        internal static List<string> EffectsOf(EraPathDef def)
        {
            var lines = new List<string>();
            for (int i = 0; i < def.statFactors.Count; i++)
            {
                StatModifier m = def.statFactors[i];
                if (m.stat != null) lines.Add(EdictOption.StatLine(m.stat, (m.value - 1f) * 100f));
            }
            for (int i = 0; i < def.statOffsets.Count; i++)
            {
                StatModifier m = def.statOffsets[i];
                if (m.stat != null) lines.Add(EdictOption.StatLine(m.stat, m.value * 100f));
            }
            if (def.edictSlotOffset != 0)
            {
                int n = def.edictSlotOffset;
                lines.Add(n > 0
                    ? (n == 1 ? "One more edict" : n + " more edicts") + " can stand at once."
                    : (n == -1 ? "One fewer edict" : -n + " fewer edicts") + " can stand at once.");
            }
            AddFactor(lines, def.fieldSizeFactor, "Fields are kept {0}% larger.", "Fields are kept {0}% smaller.");
            AddFactor(lines, def.raidDeterrenceFactor,
                "A beaten-off raid keeps raiders away {0}% longer.", "A beaten-off raid keeps raiders away {0}% less long.");
            AddFactor(lines, def.researchCostFactor, "Research costs {0}% more.", "Research costs {0}% less.");
            AddFactor(lines, def.importCostFactor, "Ore bought by caravan costs {0}% more.", "Ore bought by caravan costs {0}% less.");
            float mood = EdictOption.MoodOf(def.moodThought);
            if (mood != 0f) lines.Add("Mood " + EdictOption.Signed(mood) + " for the whole age.");
            return lines;
        }

        private static void AddFactor(List<string> lines, float factor, string more, string less)
        {
            if (factor == 1f) return;
            float percent = (float)System.Math.Round(System.Math.Abs(factor - 1f) * 100f);
            lines.Add(string.Format(CultureInfo.InvariantCulture, factor > 1f ? more : less, percent));
        }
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
    }
}
