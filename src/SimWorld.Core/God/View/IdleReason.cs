using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.MindState;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.God.View
{
    /// <summary>
    /// Why a person is not working, in one plain sentence, or null when they are busy (or not somebody who
    /// would be working at all). Read by <see cref="CitizenView.WhyNotWorking"/>.
    ///
    /// <para/><b>Why this exists.</b> A citizen standing about reads to a player as a bug. The think tree knows
    /// exactly why they are: <see cref="JobGiver_Work"/> refused them (a day of rest, a break, no work switched
    /// on) or scanned every work giver they have and found nothing, after which they wander. It answers with a
    /// bare null and the person wanders. This asks the same questions, in the order the think tree asks them, and
    /// says which one stopped them.
    ///
    /// <para/><b>What counts as idle.</b> No job at all while awake, or wandering
    /// (<see cref="JobDefOf.GotoWander"/>), which is what the think tree hands a person with nothing else to do.
    /// A person at a meal, in bed or relaxing has a reason the activity line already gives, and gets null here.
    ///
    /// <para/><b>Read-only and draw-free.</b> Reserves nothing and touches no random stream, so the host can
    /// ask it on every click. Wording is SimWorld's own.
    /// </summary>
    /// <summary>Why a person is idle, one value per answer <see cref="IdleReason.Of"/> can give.</summary>
    internal enum IdleKind
    {
        NotIdle,
        NotInRightMind,
        Downed,
        TakesNoWork,
        RestDay,
        WillDoNoWork,
        AllWorkOff,
        KeptInFromCold,
        /// <summary>Has work switched on and nothing of it needs doing: the town's work is caught up.</summary>
        CaughtUp,
    }

    internal static class IdleReason
    {
        /// <summary>At most this many building sites are asked why they are held, so a map strewn with
        /// blueprints does not make one click slow. The first held one is the answer.</summary>
        internal const int SitesAsked = 8;

        internal static string? Of(Pawn pawn)
        {
            IdleKind kind = KindOf(pawn);
            if (kind == IdleKind.NotIdle) return null;
            string who = pawn.Label;
            switch (kind)
            {
                case IdleKind.NotInRightMind:
                    MentalStateDef mental = pawn.MentalStateDef!;
                    return who + " is not in their right mind (" + (mental.label ?? mental.defName) + ") and won't work until it passes.";
                case IdleKind.Downed: return who + " can't get up, so can't work.";
                case IdleKind.TakesNoWork: return who + " does not take on work.";
                case IdleKind.RestDay: return "It is a day of rest by your decree, so " + who + " is not doing routine work.";
                case IdleKind.WillDoNoWork: return who + " will not do any kind of work.";
                case IdleKind.AllWorkOff: return "Every kind of work is switched off for " + who + ".";
                case IdleKind.KeptInFromCold:
                    return "It is too cold out for a child, so " + who + " is kept off outdoor work until it warms up.";
            }

            string nothing = "Nothing " + who + " is set to do needs doing right now.";
            string? held = pawn.workSettings!.WorkIsActive(WorkTypeDefOf.Construction) ? HeldBuilding(pawn.Map!) : null;
            return held == null ? nothing : nothing + " Building is held up: " + held;
        }

        /// <summary>
        /// Which of <see cref="Of"/>'s answers holds for <paramref name="pawn"/>, asked in the same order, so a
        /// reader that groups people (the idle alert, <c>Alerts.Alert_ColonistsIdle</c>) and the one-line answer on
        /// a citizen can never disagree. <see cref="IdleKind.NotIdle"/> for anybody busy or not a working citizen.
        /// </summary>
        internal static IdleKind KindOf(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map == null) return IdleKind.NotIdle;
            if (!pawn.RaceProps.Humanlike || !PawnUtility.IsColonist(pawn)) return IdleKind.NotIdle;

            // These stop work whatever there is to do, so they are true even mid-job (a break ends the job).
            if (pawn.MentalStateDef != null) return IdleKind.NotInRightMind;
            if (pawn.Downed) return IdleKind.Downed;

            if (!IsIdle(pawn)) return IdleKind.NotIdle;

            Pawn_WorkSettings? work = pawn.workSettings;
            if (work == null || !work.EverWork) return IdleKind.TakesNoWork;

            // A day of rest stops routine work by decree (JobGiver_Work).
            if (EdictWorkUtility.OnRestDay(pawn)) return IdleKind.RestDay;

            int able = 0;
            int active = 0;
            IReadOnlyList<WorkTypeDef> types = DefDatabase<WorkTypeDef>.AllDefsListForReading;
            for (int i = 0; i < types.Count; i++)
            {
                if (pawn.WorkTypeIsDisabled(types[i])) continue;
                able++;
                if (work.WorkIsActive(types[i])) active++;
            }
            if (able == 0) return IdleKind.WillDoNoWork;
            if (active == 0) return IdleKind.AllWorkOff;

            // A small child is not sent out to work in a frost that would harm it (AI.ChildColdWork), so an idle child
            // on such a day may be idle for the cold, not for want of work. Say so rather than "nothing needs doing".
            if (ChildColdWork.KeptInFromTheCold(pawn)) return IdleKind.KeptInFromCold;

            return IdleKind.CaughtUp;
        }

        /// <summary>The first building site on <paramref name="map"/> that something is holding back, as its own
        /// sentence, or null when every site is moving (or there are none).</summary>
        internal static string? HeldBuildingOn(Map.Map map) => HeldBuilding(map);

        /// <summary>Awake with no job, or wandering: what the think tree does with somebody who found nothing.</summary>
        internal static bool IsIdle(Pawn pawn)
        {
            Job? job = pawn.jobs?.curJob;
            if (job == null) return !pawn.Asleep;
            return job.def == JobDefOf.GotoWander;
        }

        /// <summary>The first building site on the map that something is holding back, as its own sentence, or
        /// null when every site is moving (or there are none).</summary>
        private static string? HeldBuilding(Map.Map map)
        {
            int asked = 0;
            string? found = FirstHeld(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame), ref asked);
            return found ?? FirstHeld(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), ref asked);
        }

        private static string? FirstHeld(IReadOnlyList<Thing> sites, ref int asked)
        {
            for (int i = 0; i < sites.Count && asked < SitesAsked; i++)
            {
                asked++;
                ConstructionHold hold = ConstructionHold.For(sites[i]);
                if (hold.IsHeld && hold.Kind != ConstructionHoldKind.NotASite) return hold.Text;
            }
            return null;
        }
    }
}
