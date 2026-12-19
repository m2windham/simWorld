using System;
using System.Collections.Generic;

using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI.Group
{
    /// <summary>
    /// Whether a town still has anybody standing against a raid, and how long the band stays once it has not
    /// (backlog 135).
    /// <para/>
    /// <b>Starting from RimWorld.</b> <c>LordJob_AssaultColony</c> has a raid that has put the colony down switch
    /// to its kidnap and steal subgraphs (carry off a downed colonist, carry off valuables) and leave, with the
    /// <c>AssaultTimeBeforeGiveUp</c> timeout as the backstop. This port has neither subgraph (see
    /// <see cref="LordJob_AssaultColony"/>), so only the backstop was left: a band that had cut down every
    /// defender stayed on the map for 10 to 15 hours, still assaulting. Its duty kept it hunting anyone of the
    /// town on their feet, the children and the hurt who had gone indoors included, and while it stayed
    /// <see cref="TurnOut.UnderRaid"/> held the hurt in cover, so nobody came out to tend the bleeding. Seed 2025's
    /// 600-day arc: the reprisal for a refused tribute reached a town of 23 and 14 died of blood loss within four
    /// hours, two more of infection after.
    /// <para/>
    /// <b>Translated.</b> Real raiding bands, from the Norse on the English coast to the border reivers, came for
    /// plunder and for a lesson, not to clear a village to the last child: once resistance broke they took what
    /// they could carry or drive and were gone before help came, and the wounded were carried off and bound by
    /// their own people once they had left. So the band here leaves in good order once no grown defender has
    /// stood against it for <see cref="HoldTicks"/>: it drives off the herd as it goes
    /// (<see cref="LordJob_AssaultColony.Notify_PawnExitedMap"/>, the "what they came for" that this port can
    /// carry), the town stops being under raid the moment it turns, and the hurt come out of cover to tend and
    /// carry the downed. The give-up timeout stays as RimWorld has it, for a band that is still being fought.
    /// </summary>
    public static class RaidResistance
    {
        /// <summary>
        /// How long a band stays once no defender stands against it, in ticks: a quarter of an hour, to gather up
        /// and to be sure the fight is done. Not sourced (RimWorld leaves at once into its kidnap and steal toils);
        /// what is pinned is that it is short against the bleeding and short against
        /// <see cref="LordJob_AssaultColony.AssaultTimeBeforeGiveUp"/>, not this number.
        /// </summary>
        public const int HoldTicks = GenDate.TicksPerHour / 4;

        /// <summary>
        /// A grown defender still in the fight: a humanlike on its feet, not a child, able to fight, not falling back
        /// hurt (<see cref="TurnOut.FallBackHealth"/>), and one the alarm turns out (armed, or called up by the
        /// <c>TakeUpArms</c> edict; <see cref="CombatPostureUtility.TargetAcquireRadiusFor"/>). The unarmed who fight
        /// only when cornered, the children and the hurt in cover are not resistance: they are who it shelters.
        /// </summary>
        public static bool StandsToFight(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (pawn.Dead || !pawn.Spawned || pawn.Downed || !pawn.RaceProps.Humanlike) return false;
            if (TurnOut.IsChild(pawn) || !CombatPostureUtility.CanFight(pawn)) return false;
            if (pawn.health.summaryHealth.SummaryHealthPercent < TurnOut.FallBackHealth) return false;
            return AttackVerbUtility.HasEquippedWeapon(pawn) || CombatPostureUtility.IsMustered(pawn);
        }

        /// <summary>
        /// Whether the band of <paramref name="lord"/> has broken the resistance on its map: it has put somebody down
        /// (<paramref name="killedSoFar"/> of the town dead since it came, or a grown person of a people hostile to it
        /// lying downed on the map now), and nobody of a people hostile to it <see cref="StandsToFight"/>. A town that
        /// never turned out anybody is broken by its first fallen; a band that has hurt nobody yet has broken nothing.
        /// </summary>
        public static bool Broken(Lord lord, int killedSoFar)
        {
            if (lord == null) throw new ArgumentNullException(nameof(lord));
            Map.Map? map = lord.Map;
            Faction? raiders = lord.faction;
            if (map == null || raiders == null) return false;
            int fallen = Math.Max(0, killedSoFar);
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead || !p.RaceProps.Humanlike || p.Faction == null || !p.Faction.HostileTo(raiders)) continue;
                if (p.Downed)
                {
                    if (p.health.DownedOtherThanByAge) fallen++;
                    continue;
                }
                if (StandsToFight(p)) return false;
            }
            return fallen > 0;
        }
    }

    /// <summary>
    /// Fires once <see cref="predicate"/> has held, asked every <see cref="Trigger_Check.Interval"/> ticks, for
    /// <see cref="HoldTicks"/> without a break (backlog 135, <see cref="RaidResistance"/>). A break resets the count,
    /// as does the lord coming back into a source toil from elsewhere. The predicate is rebuilt with the graph on
    /// load; when it first held is <see cref="data"/>, which the lord saves.
    /// </summary>
    public sealed class Trigger_HeldFor : Trigger
    {
        private readonly Func<Lord, bool> predicate;

        public Trigger_HeldFor(Func<Lord, bool> predicate, int holdTicks)
        {
            this.predicate = predicate ?? throw new ArgumentNullException(nameof(predicate));
            HoldTicks = holdTicks;
            data = new TriggerData_HeldFor();
        }

        public int HoldTicks { get; }

        private TriggerData_HeldFor Data
        {
            get
            {
                // A save from before this trigger existed has no data for it: start the count afresh.
                if (!(data is TriggerData_HeldFor d))
                {
                    d = new TriggerData_HeldFor();
                    data = d;
                }
                return d;
            }
        }

        /// <summary>The tick the predicate began holding, or -1 while it does not.</summary>
        public int HeldSinceTick => Data.heldSince;

        public override bool ActivateOn(Lord lord, TriggerSignal signal)
        {
            if (signal.type != TriggerSignalType.Tick) return false;
            int now = Find.TickManager.TicksGame;
            if (now % Trigger_Check.Interval != 0) return false;
            TriggerData_HeldFor d = Data;
            if (!predicate(lord))
            {
                d.heldSince = -1;
                return false;
            }
            if (d.heldSince < 0) d.heldSince = now;
            return now - d.heldSince >= HoldTicks;
        }

        public override void SourceToilBecameActive(Transition transition, LordToil? previousToil)
        {
            if (previousToil == null || !transition.sources.Contains(previousToil)) Data.heldSince = -1;
        }
    }

    /// <summary>When a <see cref="Trigger_HeldFor"/>'s predicate began holding.</summary>
    public sealed class TriggerData_HeldFor : TriggerData
    {
        public int heldSince = -1;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref heldSince, "heldSince", -1);
        }
    }
}
