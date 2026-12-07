using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.God
{
    /// <summary>How long an era's path stays the player's to choose after the era turns (host ux-plan 2.5, core
    /// request C2).</summary>
    public static class EraPathTuning
    {
        /// <summary>
        /// Three in-game days. Unsourced as a literal: long enough to come back to at normal speed after the era
        /// letter, the same span <see cref="View.PendingDecisionView.TreatyWarningTicks"/> warns ahead of a lapse,
        /// and short enough that the choice is about the age's start rather than a dial turned whenever it pays.
        /// <c>EraPathTests</c> pins the behaviour (open inside the window, refused after it).
        /// </summary>
        public const int WindowTicks = 3 * GenDate.TicksPerDay;
    }

    /// <summary>
    /// Which civic path (<see cref="EraPathDef"/>) the civilization follows in the era it is in, and whether the
    /// player may still choose another.
    ///
    /// <para/><b>Never waits on the player.</b> When the era turns the town takes the era's default path at once,
    /// and for <see cref="EraPathTuning.WindowTicks"/> the choice stays open: naming the default confirms it, naming
    /// another replaces it. This is the research pick's shape (<see cref="ResearchPickTuning"/>), for the same
    /// reason: a town nobody watches must never be worse off for an unanswered question, so it lives exactly as a
    /// town whose player chose the default. Once the window closes, or the player has chosen, the path stands until
    /// the next era replaces it. One pick per era: a lever flicked back whenever it pays would not be a choice.
    /// </summary>
    public sealed class EraPaths : IExposable
    {
        private EraPathDef? current;
        private bool chosenByPlayer;
        private int openUntilTick = -1;

        /// <summary>Every path the civilization has followed, one per era that offered any, oldest first.</summary>
        private List<EraPathDef> taken = new List<EraPathDef>();

        /// <summary>Whether the player chose each entry of <see cref="taken"/>, index for index.</summary>
        private List<bool> takenByPlayer = new List<bool>();

        /// <summary>The path in force; null in an era that offers none, or in a save made before paths existed
        /// until its next era turns.</summary>
        public EraPathDef? Current => current;

        /// <summary>Whether the player named <see cref="Current"/> rather than the town taking the default.</summary>
        public bool ChosenByPlayer => current != null && chosenByPlayer;

        /// <summary>The tick until which the player may still choose; -1 when no choice is open.</summary>
        public int OpenUntilTick => openUntilTick;

        /// <summary>Whether the player may choose this era's path right now.</summary>
        public bool ChoiceOpen => current != null && !chosenByPlayer && openUntilTick > Find.TickManager.TicksGame;

        /// <summary>Ticks left to choose while <see cref="ChoiceOpen"/>; null otherwise.</summary>
        public int? TicksLeftToChoose => ChoiceOpen ? openUntilTick - Find.TickManager.TicksGame : (int?)null;

        /// <summary>The paths followed so far, one per era that offered any, oldest first; the last is
        /// <see cref="Current"/> while it stands.</summary>
        public IReadOnlyList<EraPathDef> Taken => taken;

        /// <summary>Whether the player chose <see cref="Taken"/>[<paramref name="index"/>] rather than the town
        /// taking the default.</summary>
        public bool TakenByPlayer(int index) => takenByPlayer[index];

        /// <summary>
        /// The era turned to <paramref name="to"/>: the town takes its default path and the choice opens. An era
        /// that offers no path clears the last one, which belonged to the era left behind. Called from
        /// <see cref="GodManager"/>'s own era-transition handler, once per era crossed.
        /// </summary>
        public void Notify_EraReached(EraDef to)
        {
            if (to == null) throw new ArgumentNullException(nameof(to));
            EraPathDef? path = EraPathDef.DefaultFor(to);
            current = path;
            chosenByPlayer = false;
            if (path == null)
            {
                openUntilTick = -1;
                return;
            }
            openUntilTick = Find.TickManager.TicksGame + EraPathTuning.WindowTicks;
            taken.Add(path);
            takenByPlayer.Add(false);
            Find.Storyteller.RecordChronicle(
                "Path of the " + GodManager.AgeName(to) + ": " + path.LabelCap + ", unless another is chosen.");
        }

        /// <summary>Why <paramref name="path"/> cannot be chosen now, or null when it can.</summary>
        public string? RefusalFor(EraPathDef path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            EraDef? era = Find.ResearchManager.CurrentEra;
            if (path.era != era)
            {
                return path.LabelCap + " belongs to the " + (path.era == null ? "no" : GodManager.AgeName(path.era))
                    + ", not this one.";
            }
            if (current == null) return "No path is open in this era.";
            if (chosenByPlayer) return "The path of this age is chosen: " + current.LabelCap + ".";
            if (!ChoiceOpen) return "The path of this age is settled: " + current.LabelCap + ".";
            return null;
        }

        /// <summary>The player's choice: <paramref name="path"/> stands for the rest of the era and the choice
        /// closes. Validation is <see cref="RefusalFor"/>'s; this throws on a path it would refuse.</summary>
        public void Choose(EraPathDef path)
        {
            string? refusal = RefusalFor(path);
            if (refusal != null) throw new InvalidOperationException(refusal);
            bool changed = path != current;
            if (changed)
            {
                if (taken.Count > 0 && taken[taken.Count - 1] == current) taken[taken.Count - 1] = path;
                else
                {
                    taken.Add(path);
                    takenByPlayer.Add(false);
                }
                current = path;
            }
            chosenByPlayer = true;
            if (taken.Count > 0 && taken[taken.Count - 1] == path) takenByPlayer[taken.Count - 1] = true;
            openUntilTick = -1;
            Find.Storyteller.RecordChronicle((changed ? "Path chosen: " : "Path confirmed: ") + path.LabelCap + ".");
        }

        // ------------------------------------------------------------------------------------------------------
        // What the path in force does, read live by the machinery each lever acts through.
        // ------------------------------------------------------------------------------------------------------

        /// <summary>Whether the path's stat changes and mood reach <paramref name="pawn"/>: one of the player's own
        /// people. A raider does not study faster because the town took up letters.</summary>
        public static bool Reaches(Pawn pawn) =>
            pawn != null && pawn.RaceProps.Humanlike && pawn.Faction != null && pawn.Faction.def.isPlayer;

        /// <summary><see cref="EraPathDef.edictSlotOffset"/> of the path in force; 0 with none.</summary>
        public int EdictSlotOffset => current?.edictSlotOffset ?? 0;

        /// <summary><see cref="EraPathDef.fieldSizeFactor"/> of the path in force; 1 with none.</summary>
        public float FieldSizeFactor => current?.fieldSizeFactor ?? 1f;

        /// <summary><see cref="EraPathDef.raidDeterrenceFactor"/> of the path in force; 1 with none.</summary>
        public float RaidDeterrenceFactor => current?.raidDeterrenceFactor ?? 1f;

        /// <summary><see cref="EraPathDef.researchCostFactor"/> of the path in force; 1 with none.</summary>
        public float ResearchCostFactor => current?.researchCostFactor ?? 1f;

        /// <summary><see cref="EraPathDef.importCostFactor"/> of the path in force; 1 with none.</summary>
        public float ImportCostFactor => current?.importCostFactor ?? 1f;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref current, "current");
            Scribe_Values.Look(ref chosenByPlayer, "chosenByPlayer", false);
            Scribe_Values.Look(ref openUntilTick, "openUntilTick", -1);
            List<EraPathDef>? list = taken;
            Scribe_Collections.Look(ref list, "taken", LookMode.Def);
            taken = list ?? new List<EraPathDef>();
            List<bool>? byPlayer = takenByPlayer;
            Scribe_Collections.Look(ref byPlayer, "takenByPlayer", LookMode.Value);
            takenByPlayer = byPlayer ?? new List<bool>();
            if (Scribe.mode == LoadSaveMode.LoadingVars && takenByPlayer.Count != taken.Count)
            {
                // A save from before the record kept who chose: only the path in force can be told.
                takenByPlayer = new List<bool>(taken.Count);
                for (int i = 0; i < taken.Count; i++) takenByPlayer.Add(false);
                if (taken.Count > 0 && taken[taken.Count - 1] == current) takenByPlayer[taken.Count - 1] = chosenByPlayer;
            }
        }
    }
}
