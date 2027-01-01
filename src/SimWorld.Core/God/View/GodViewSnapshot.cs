using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>
    /// Everything a god looking at their civilization can see, as one plain snapshot
    /// (<c>docs/spec/simworld-spec.md</c> §10 and §12). RimWorld has no equivalent: a RimWorld player looks
    /// straight at the map, and its UI reads live game objects because the game and the UI are one assembly.
    /// SimWorld's core is engine-free on purpose, so the host needs a seam — and this is it.
    ///
    /// <para/><b>Why a snapshot rather than live references.</b> The obvious cheap thing is to hand the host a
    /// <see cref="GodManager"/> and let it read what it likes. That fails three ways at once, and each one has
    /// already bitten some UI somewhere:
    /// <list type="bullet">
    /// <item>A live reference is a write surface. Anything holding a <see cref="EdictDef"/> can reach
    /// <see cref="EdictDef.Worker"/> and drive the simulation from the render thread, and nothing in the type
    /// system says it may not.</item>
    /// <item>A live reference tears. The host renders across frames while the sim ticks; a list read halfway
    /// through a tick shows a civilization that never existed at any single instant.</item>
    /// <item>A live reference is not a contract. Every internal rename becomes a host-side break, so the core
    /// stops being free to refactor — which is most of what being engine-free was for.</item>
    /// </list>
    /// A snapshot is a value taken at one tick. The host may hold it, diff it against the last one, render it
    /// twice, or throw it away, and none of that can touch the simulation.
    ///
    /// <para/><b>Everything is identified by defName, never by Def.</b> A <c>string</c> is stable across a
    /// reload, serializes to anything, and — the point — cannot be used to reach a worker. The host names what
    /// it wants; <see cref="GodCommands"/> resolves the name and decides. That resolution living on this side
    /// of the seam is what makes the read model read-only in fact rather than by convention.
    ///
    /// <para/><b>What this deliberately does not carry.</b> No per-citizen detail: opening every person to
    /// paint a civilization is exactly what §11.3's tiering exists to prevent, and <see cref="GodRollup"/>
    /// already answers "how is my civilization doing" without walking a Statistical cohort. When the host needs
    /// one named citizen it will need its own request for that citizen, and that is a different seam from this
    /// one — a detail query, not a civilization view. No map or rendering data either: what a settlement's
    /// interior looks like belongs to the map layer, and this snapshot only reports whether one exists yet.
    /// </summary>
    public sealed partial class GodViewSnapshot
    {
        /// <summary>How many chronicle lines <see cref="Capture()"/> carries when the caller does not say.
        /// Enough to read as a recent history, few enough that a snapshot stays cheap to take every time the
        /// view opens. Not sourced from anything — a display default, and the overload exists precisely so a
        /// host that wants a different number does not have to argue with this one.</summary>
        public const int DefaultRecentHistoryCount = 20;

        private GodViewSnapshot(
            bool contentLoaded,
            int ticksGame,
            string dateLabel,
            string dateTimeLabel,
            string dateShortLabel,
            float hourOfDay,
            CivilizationSummary civilization,
            IReadOnlyList<SettlementSummary> settlements,
            int? focusedSettlementTile,
            IReadOnlyList<EdictOption> edicts,
            int edictSlotLimit,
            int edictSlotsUsed,
            IReadOnlyList<ConditionLine> conditions,
            IReadOnlyList<ChronicleLine> recentHistory,
            IReadOnlyList<ChronicleLine> moments,
            LossSummary losses)
        {
            ContentLoaded = contentLoaded;
            TicksGame = ticksGame;
            DateLabel = dateLabel;
            DateTimeLabel = dateTimeLabel;
            DateShortLabel = dateShortLabel;
            HourOfDay = hourOfDay;
            Civilization = civilization;
            Settlements = settlements;
            FocusedSettlementTile = focusedSettlementTile;
            Edicts = edicts;
            EdictSlotLimit = edictSlotLimit;
            EdictSlotsUsed = edictSlotsUsed;
            Conditions = conditions;
            RecentHistory = recentHistory;
            Moments = moments;
            Losses = losses;
        }

        /// <summary>
        /// Whether any content has been loaded into <see cref="DefDatabase.Global"/> at all.
        ///
        /// <para/>This exists because of a trap a host hits exactly once, and silently. A host that never
        /// loaded the core's content gets a perfectly valid-looking snapshot back: no edicts, no settlements,
        /// no era — which is indistinguishable from a game that has not started yet, and is the state a god
        /// view would legitimately draw at the main menu. The host then reasonably concludes the read model
        /// is working and the civilization is simply empty.
        ///
        /// <para/>It is false only when nothing at all is loaded, so it does not lie for content that
        /// genuinely ships no edicts. A host should treat false as "I have not loaded content yet" and say so
        /// on screen, rather than drawing an empty civilization.
        ///
        /// <para/>The fix is one call before anything else, which <see cref="Capture()"/>'s own doc spells
        /// out: <c>CoreContent.Load</c> into a <see cref="DefDatabase"/>, and that database assigned to
        /// <see cref="DefDatabase.Global"/>.
        /// </summary>
        public bool ContentLoaded { get; }

        /// <summary>The tick this snapshot was taken at. Every number below is that tick's, not a mixture.</summary>
        public int TicksGame { get; }

        /// <summary>The in-game date, already formatted (<see cref="GenDate.DateReadoutStringAt"/>), so the host
        /// does not reimplement a 60-day-quadrum calendar to print one string.</summary>
        public string DateLabel { get; }

        /// <summary>The date with the hour on the end — "Day 3 of Aprimay, 5500, 13h"
        /// (<see cref="GenDate.DateFullStringAt"/>) — for a host that shows the clock moving within a day,
        /// which <see cref="DateLabel"/> alone cannot. Read off <see cref="TickManager.TicksAbs"/>, the
        /// calendar clock, like <see cref="HourOfDay"/>.</summary>
        public string DateTimeLabel { get; }

        /// <summary>The short form a status bar shows — "15 Frosttide, 18h" (<see cref="GenDate.DateShortStringAt"/>)
        /// — with <see cref="DateTimeLabel"/> left for its tooltip. Same clock as <see cref="DateTimeLabel"/>.</summary>
        public string DateShortLabel { get; }

        /// <summary>
        /// The hour of the day, 0 up to but never reaching 24, with its fraction: 13.5 is half past one in
        /// the afternoon. Fractional so a host can move a sun smoothly rather than in twenty-four jumps;
        /// truncate it for the whole hour <see cref="DateTimeLabel"/> prints.
        ///
        /// <para/>Read off <see cref="TickManager.TicksAbs"/> at longitude 0, which is the clock the
        /// simulation's own daylight runs on (<c>Building.PlantUtility.GrowthRateFactor_Light</c>) — so the
        /// light a host draws and the light the crops are growing in are the same light.
        /// </summary>
        public float HourOfDay { get; }

        public CivilizationSummary Civilization { get; }

        /// <summary>Every settlement of the world, in world-object order.</summary>
        public IReadOnlyList<SettlementSummary> Settlements { get; }

        /// <summary>
        /// The <see cref="SettlementSummary.Tile"/> of the settlement the god currently has open, or null at
        /// civilization scope. This is the read-back half of
        /// <see cref="GodCommands.FocusSettlement"/>/<see cref="GodCommands.ClearSettlementFocus"/>, and it is
        /// here because the simulation can move the focus without being asked to: the settlement in focus can
        /// be destroyed, in which case attention falls back to civilization scope on its own
        /// (<see cref="AttentionManager.Reconcile"/>). A view that only ever remembered what it last sent
        /// would keep drawing a settlement nobody is attending — and, worse, keep believing that settlement's
        /// citizens are still being simulated at <see cref="Pawns.PawnTier.Full"/>, which is the one thing
        /// focus actually decides.
        /// </summary>
        public int? FocusedSettlementTile { get; }

        /// <summary>Every edict in content — including ones that cannot be issued right now, each carrying why
        /// not. A view that only received the issuable ones could draw a menu but never explain it.</summary>
        public IReadOnlyList<EdictOption> Edicts { get; }

        /// <summary>How many edicts can stand at once (<see cref="GodManager.EdictSlots"/>, which grows with the era). Carried so
        /// a view can say "2 of 3" beside the list instead of leaving the player to find the cap by running
        /// into <see cref="EdictAvailability.NoSlotFree"/>.</summary>
        public int EdictSlotLimit { get; }

        /// <summary>How many of those are taken — the edicts in force at this tick. A slot is free exactly
        /// when this is below <see cref="EdictSlotLimit"/>, which is the same comparison that decided every
        /// <see cref="EdictOption.Availability"/> on this snapshot.</summary>
        public int EdictSlotsUsed { get; }

        /// <summary>Every condition standing over the whole civilization right now — a heat wave, a cold
        /// snap, a flashstorm — empty when nothing is in force. See <see cref="ConditionLine"/> for why this
        /// is here at all when weather deliberately is not.</summary>
        public IReadOnlyList<ConditionLine> Conditions { get; }

        /// <summary>The tail of the chronicle, oldest first, so it reads as history rather than a stack.</summary>
        public IReadOnlyList<ChronicleLine> RecentHistory { get; }

        /// <summary>The curated historical moments — the first raid, the first caravan — which the storyteller
        /// keeps separately from the running chronicle because they are the civilization's landmarks rather
        /// than its news.</summary>
        public IReadOnlyList<ChronicleLine> Moments { get; }

        /// <summary>What this civilization has lost, and to what — <see cref="Director.DeathLedger"/> and
        /// <see cref="Director.ResourceImpactLedger"/> read straight through onto the seam. Unlike
        /// <see cref="RecentHistory"/> and <see cref="Moments"/> these are uncapped running totals, so a
        /// player can still see the true cost of a threat the chronicle has long since forgotten.</summary>
        public LossSummary Losses { get; }

        /// <summary>
        /// The latitude the calendar's quarter names follow: the civilization's home (<see cref="GenDate.QuadrumLabel(Quadrum, float)"/>),
        /// 0 with no game or no home. A host dating a letter passes this too, so every date in the game names the
        /// same quarter.
        /// </summary>
        public static float CalendarLatitude()
        {
            World.World? world = Find.World;
            if (Find.CurrentGame == null || world == null) return 0f;
            Weather.MapClimate? climate = Weather.MapClimate.ForTile(world, Find.CurrentGame.CivilizationTarget.Tile);
            return climate?.latitude ?? 0f;
        }

        /// <summary>Takes a snapshot of the current game with <see cref="DefaultRecentHistoryCount"/> lines of
        /// history.</summary>
        public static GodViewSnapshot Capture() => Capture(DefaultRecentHistoryCount);

        /// <summary>
        /// Takes a snapshot of the current game.
        ///
        /// <para/>Recomputes <see cref="GodManager.Rollup"/> rather than reading whatever it last held: that
        /// class's own doc says to recompute directly "the instant the god view opens", which is exactly here.
        /// The cost is O(settlements + Full/Interval citizens) and explicitly never O(Statistical population),
        /// plus, for each settlement whose interior has been generated, one walk of the items lying on it
        /// (<see cref="SettlementSummary.Stock"/>).
        ///
        /// <para/>Safe before a world exists — a game at the main menu has no settlements and no era, and this
        /// reports that rather than throwing, because "nothing founded yet" is a state the view has to draw.
        ///
        /// <para/><b>Content must be loaded first.</b> The host's very first call, before a game and before
        /// this, is to load the core's shipped defs and make that database current:
        /// <code>
        /// var db = new DefDatabase();
        /// CoreContent.Load(db, new DefTypeResolver(), new DefLoadOptions { BindDefOfs = true });
        /// DefDatabase.Global = db;
        /// </code>
        /// Skip it and this still returns a snapshot rather than throwing — an empty one, which reads exactly
        /// like a civilization that has not started. <see cref="ContentLoaded"/> is how a host tells those
        /// two apart; check it before drawing.
        /// </summary>
        /// <param name="recentHistoryCount">How many chronicle lines to carry. Clamped at zero; a count larger
        /// than the chronicle holds simply yields all of it.</param>
        public static GodViewSnapshot Capture(int recentHistoryCount)
        {
            if (recentHistoryCount < 0) recentHistoryCount = 0;

            int ticks = Find.TickManager.TicksGame;
            int ticksAbs = Find.TickManager.TicksAbs;
            World.World? world = Find.World;
            GodManager god = Find.God;

            var settlements = new List<World.Settlement>();
            if (world != null)
            {
                foreach (World.WorldObject obj in world.worldObjects)
                {
                    if (obj is World.Settlement settlement) settlements.Add(settlement);
                }
            }

            god.Rollup.Recompute(settlements);

            var settlementSummaries = new List<SettlementSummary>(settlements.Count);
            for (int i = 0; i < settlements.Count; i++)
            {
                settlementSummaries.Add(SettlementSummary.From(settlements[i]));
            }

            // Reported only when a settlement actually sits on the focused tile: a focus whose settlement has
            // been destroyed reads as "nothing focused" here from the instant it is gone, rather than after
            // whenever the next GodTick happens to clear the stale tile. The view and the simulation agree at
            // every tick that way, not merely eventually.
            int? focusedTile = god.Attention.FocusedSettlement?.tile;
            float calendarLatitude = CalendarLatitude();

            return new GodViewSnapshot(
                DefDatabase.Global.DefCount > 0,
                ticks,
                GenDate.DateReadoutStringAt(ticks, 0f, calendarLatitude),
                GenDate.DateFullStringAt(ticksAbs, 0f, calendarLatitude),
                GenDate.DateShortStringAt(ticksAbs, 0f, calendarLatitude),
                GenDate.HourFloat(ticksAbs, 0f),
                CivilizationSummary.From(god.Rollup, settlements.Count),
                settlementSummaries,
                focusedTile,
                BuildEdictOptions(god),
                god.EdictSlots,
                god.IssuedEdicts.Count,
                ConditionLine.ActiveOn(world?.gameConditionManager),
                ChronicleLine.TailOf(Find.Storyteller.Chronicle, recentHistoryCount),
                ChronicleLine.TailOf(Find.Storyteller.Moments, recentHistoryCount),
                LossSummary.From(Find.Storyteller.deaths, Find.Storyteller.resourceImpact));
        }

        private static List<EdictOption> BuildEdictOptions(GodManager god)
        {
            IReadOnlyList<EdictDef> all = DefDatabase<EdictDef>.AllDefsListForReading;

            var options = new List<EdictOption>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                options.Add(EdictOption.For(all[i], god));
            }
            return options;
        }

        internal static List<string>? NobodyMayDo(EdictDef edict)
        {
            List<Work.WorkTypeDef> blocked = EdictWorkUtility.WorkNobodyMayDo(edict);
            if (blocked.Count == 0) return null;
            var labels = new List<string>(blocked.Count);
            for (int i = 0; i < blocked.Count; i++) labels.Add(blocked[i].gerundLabel ?? blocked[i].label ?? blocked[i].defName);
            return labels;
        }
    }
}
