using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using SimWorld.AI;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.World;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.PlayerIntervention
{
    /// <summary>
    /// What must stay true however the player behaves: a list of the things that would make a run wrong
    /// rather than merely unlucky. Every check here is a fact about the state, never a judgement about
    /// whether the player played well. A settlement the player starved is allowed; a stack of minus three
    /// berries is not.
    /// </summary>
    internal static class SimInvariants
    {
        private static readonly FieldInfo ReservationsField =
            typeof(ReservationManager).GetField("reservations", BindingFlags.NonPublic | BindingFlags.Instance)!;

        /// <summary>Every violation found, one sentence each. Empty means the state is sound.</summary>
        public static List<string> Check(CoreMap? map, Settlement? home)
        {
            var bad = new List<string>();
            if (home != null) CheckSettlement(home, bad);
            if (map != null) CheckMap(map, bad);
            return bad;
        }

        private static void CheckSettlement(Settlement home, List<string> bad)
        {
            foreach (KeyValuePair<global::SimWorld.Defs.ThingDef, int> s in home.Stores)
            {
                if (s.Value <= 0) bad.Add("store " + s.Key.defName + " holds " + s.Value);
            }
            if (home.StatisticalPopulation < 0) bad.Add("statistical population " + home.StatisticalPopulation);
            foreach (Pawn p in home.Citizens)
            {
                if (p.Destroyed && !p.Dead) bad.Add("citizen " + p.Label + " destroyed but not dead");
            }
            if (home.Citizens.Distinct().Count() != home.Citizens.Count) bad.Add("a citizen is on the roster twice");
        }

        private static void CheckMap(CoreMap map, List<string> bad)
        {
            IReadOnlyList<Thing> all = map.listerThings.AllThings;
            var ids = new HashSet<int>();
            foreach (Thing t in all)
            {
                string who = t.def.defName + "#" + t.thingIDNumber;
                if (!ids.Add(t.thingIDNumber)) bad.Add(who + " listed twice");
                if (t.Destroyed) bad.Add(who + " destroyed but still listed");
                if (!t.Spawned || t.Map != map) bad.Add(who + " listed but not spawned here");
                if (!GenGrid.InBounds(t.Position, map)) bad.Add(who + " off the map at " + t.Position);
                else if (!map.thingGrid.ThingsListAt(t.Position).Contains(t)) bad.Add(who + " missing from the grid at its own cell");
                if (t.stackCount < 1) bad.Add(who + " stack " + t.stackCount);
                if (!(t is Pawn) && t.MaxHitPoints > 0 && (t.HitPoints < 0 || t.HitPoints > t.MaxHitPoints))
                {
                    bad.Add(who + " hit points " + t.HitPoints + "/" + t.MaxHitPoints);
                }
                if (t is Pawn p) CheckPawn(p, who, bad);
            }

            foreach (Designation d in map.designationManager.AllDesignations)
            {
                Thing? th = d.target.Thing;
                if (th != null && (th.Destroyed || !th.Spawned)) bad.Add("designation " + d.def.defName + " on gone " + th.def.defName + "#" + th.thingIDNumber);
            }

            var reservations = (System.Collections.IEnumerable)ReservationsField.GetValue(map.reservationManager)!;
            foreach (Reservation r in reservations)
            {
                if (r.claimant == null) { bad.Add("reservation with no claimant"); continue; }
                if (r.claimant.Dead || r.claimant.Destroyed) bad.Add("reservation held by dead " + r.claimant.Label);
            }
        }

        /// <summary>Reservations on things that no longer exist. Not wrong in the instant: a hauler walking to a
        /// blueprint the player just cancelled holds its claim until its job notices, a tick or so later. Wrong
        /// only when it lingers, which is what <see cref="BotRun"/> ages these for.</summary>
        public static List<string> StaleReservations(CoreMap? map)
        {
            var stale = new List<string>();
            if (map == null) return stale;
            var reservations = (System.Collections.IEnumerable)ReservationsField.GetValue(map.reservationManager)!;
            foreach (Reservation r in reservations)
            {
                Thing? th = r.target.Thing;
                if (r.claimant != null && th != null && th.Destroyed)
                {
                    stale.Add(r.claimant.Label + " reserves destroyed " + th.def.defName + "#" + th.thingIDNumber);
                }
            }
            return stale;
        }

        private static void CheckPawn(Pawn p, string who, List<string> bad)
        {
            if (p.Dead) bad.Add(who + " dead but spawned");
            if (p.needs != null)
            {
                foreach (Need n in p.needs.AllNeeds)
                {
                    float v = n.CurLevel;
                    if (float.IsNaN(v) || float.IsInfinity(v) || v < -0.0001f || v > n.MaxLevel + 0.0001f)
                    {
                        bad.Add(who + " need " + n.GetType().Name + " = " + v + " (max " + n.MaxLevel + ")");
                    }
                }
            }
        }
    }
}
