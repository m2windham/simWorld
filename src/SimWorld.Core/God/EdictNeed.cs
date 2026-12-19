using System.Collections.Generic;
using System.Runtime.CompilerServices;

using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.God
{
    /// <summary>
    /// The crisis an emergency edict answers (<see cref="EdictDef.reason"/>). An edict with a reason is a measure taken
    /// for a danger; one with none is an institution and needs no crisis to stand.
    /// </summary>
    public enum EdictReason
    {
        /// <summary>An institution: it stands on its own merits.</summary>
        None,

        /// <summary>Raids: the call to arms, the war economy. The reason holds while raiders keep coming.</summary>
        Threat,

        /// <summary>Hunger: rationing. The reason holds while the stores are short or people go hungry.</summary>
        Hunger,
    }

    /// <summary>
    /// Whether the crisis an emergency edict answers is still there, and how long it has been gone (backlog 91).
    ///
    /// <para/><b>What was wrong.</b> A long run left a mobilization on for years with nothing to fight, and its mood
    /// cost never told the difference between a war and a decade of peace. Real emergency measures were lifted when
    /// the danger passed (the Home Guard stood down in 1944, wartime controls ended with the war) or, where they were
    /// kept, were resented far more for having no cause (British rationing, borne through the war, was the most
    /// resented thing about the peace until 1954).
    ///
    /// <para/><b>Now.</b> The god tick samples each edict in force that has a reason, and remembers the last tick its
    /// crisis was seen: the last raid for <see cref="EdictReason.Threat"/>, the last day the stores were short or
    /// anyone hungry for <see cref="EdictReason.Hunger"/>. <see cref="DaysWithoutCause"/> counts from the later of
    /// that and the edict's issue. The town asks to lift it once the reason is gone (<see cref="EdictReview"/>), and
    /// its cost grows the longer it runs without cause (<see cref="EdictWear.IdleFactorForDays"/>). Nothing is ever
    /// lifted for the player: keeping an emergency measure after its emergency is unwise, not impossible.
    ///
    /// <para/>Kept per game beside <see cref="GodManager"/> (one line in its <c>ExposeData</c>), as
    /// <see cref="FoodWatch"/> is.
    /// </summary>
    public sealed class EdictNeed : IExposable
    {
        private static readonly ConditionalWeakTable<GodManager, EdictNeed> ByGame = new ConditionalWeakTable<GodManager, EdictNeed>();

        /// <summary>By edict defName, the last tick its crisis was seen.</summary>
        private Dictionary<string, int> lastNeededTick = new Dictionary<string, int>();

        /// <summary>The record belonging to the current game.</summary>
        public static EdictNeed Current => ByGame.GetValue(Find.God, _ => new EdictNeed());

        /// <summary>Days after its crisis is last seen that an emergency edict is felt to be without cause: a month of
        /// no raids (<see cref="EdictReview.QuietDaysToAsk"/>), ten days of stores that hold.</summary>
        public static int GraceDays(EdictReason reason) => reason == EdictReason.Hunger ? HungerGraceDays : EdictReview.QuietDaysToAsk;

        /// <summary>Days of stores that hold before rationing is felt to be without cause: a week and a half. A town eats
        /// its fill again once the harvest is in, not a month after.</summary>
        public const int HungerGraceDays = 10;

        /// <summary>Whether <paramref name="reason"/>'s crisis is there now.</summary>
        public static bool CrisisNow(EdictReason reason, int now)
        {
            switch (reason)
            {
                case EdictReason.Threat:
                    int raid = EdictReview.LastRaidTick();
                    return raid >= 0 && now - raid < GraceDays(reason) * GenDate.TicksPerDay;
                case EdictReason.Hunger:
                    return TownShortOfFood();
                default:
                    return false;
            }
        }

        /// <summary>A town of the player's whose steward's warning that the food will not last stands, or with anyone
        /// going hungry.</summary>
        public static bool TownShortOfFood()
        {
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null || Find.World == null) return false;
            foreach (World.Settlement town in Find.World.Settlements)
            {
                if (!ReferenceEquals(town.faction, player)) continue;
                FoodWatch.Entry? entry = null;
                IReadOnlyList<FoodWatch.Entry> entries = FoodWatch.Current.Entries;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].tile == town.tile) entry = entries[i];
                }
                if (entry != null && entry.warned) return true;
                if (FoodForecast.Hungry(town) > 0) return true;
            }
            return false;
        }

        /// <summary>The god tick's sample: every edict in force with a reason whose crisis is there now is marked as
        /// needed now; the last raid is carried over for a threat, so a chronicle that has dropped it keeps its date.</summary>
        public void Sample(int now)
        {
            GodManager? god = Find.God;
            if (god == null) return;
            IReadOnlyList<EdictDef> issued = god.IssuedEdicts;
            for (int i = 0; i < issued.Count; i++)
            {
                EdictDef e = issued[i];
                if (e.reason == EdictReason.None) continue;
                // A threat is dated by the raid itself, not by every day inside the month after it: the grace is
                // counted once, from the raid.
                if (e.reason == EdictReason.Threat) Note(e, EdictReview.LastRaidTick());
                else if (CrisisNow(e.reason, now)) Note(e, now);
            }
        }

        /// <summary>Marks <paramref name="edict"/>'s crisis as seen at <paramref name="tick"/>, if that is later than
        /// what is remembered.</summary>
        public void Note(EdictDef edict, int tick)
        {
            if (edict == null || tick < 0) return;
            if (!lastNeededTick.TryGetValue(edict.defName, out int at) || tick > at) lastNeededTick[edict.defName] = tick;
        }

        /// <summary>The last tick <paramref name="edict"/>'s crisis was seen, or -1.</summary>
        public int LastNeededTick(EdictDef edict)
        {
            int at = edict != null && lastNeededTick.TryGetValue(edict.defName, out int t) ? t : -1;
            if (edict != null && edict.reason == EdictReason.Threat) at = System.Math.Max(at, EdictReview.LastRaidTick());
            return at;
        }

        /// <summary>Whole days <paramref name="edict"/> has stood since its crisis was last seen (or since it was issued,
        /// if later), past the grace its reason allows; 0 while the crisis is there or within the grace; -1 for an edict
        /// not issued or with no reason.</summary>
        public static int DaysWithoutCause(EdictDef edict, int now)
        {
            int quiet = QuietDays(edict, now);
            return quiet < 0 ? -1 : System.Math.Max(0, quiet - GraceDays(edict.reason));
        }

        /// <summary>The tick <paramref name="edict"/>'s quiet spell began: the later of its issue and the last time its
        /// crisis was seen; -1 for one not issued or with no reason.</summary>
        public static int QuietFromTick(EdictDef edict)
        {
            GodManager? god = Find.God;
            if (edict == null || god == null || edict.reason == EdictReason.None || !god.IsIssued(edict)) return -1;
            return System.Math.Max(god.IssuedAtTick(edict), Current.LastNeededTick(edict));
        }

        /// <summary>Whole days since <paramref name="edict"/>'s crisis was last seen, or since it was issued if later; -1
        /// for one not issued or with no reason.</summary>
        public static int QuietDays(EdictDef edict, int now)
        {
            int from = QuietFromTick(edict);
            return from < 0 ? -1 : System.Math.Max(0, now - from) / GenDate.TicksPerDay;
        }

        /// <summary>Whether <paramref name="edict"/>'s reason has gone: it has one, and its crisis has not been seen for
        /// the grace its reason allows.</summary>
        public static bool ReasonGone(EdictDef edict, int now)
        {
            int quiet = QuietDays(edict, now);
            return quiet >= 0 && quiet >= GraceDays(edict.reason);
        }

        /// <summary>Forgets an edict no longer issued, so the next issue starts afresh.</summary>
        public void Forget(EdictDef edict)
        {
            if (edict != null) lastNeededTick.Remove(edict.defName);
        }

        /// <summary>Saves or loads the record belonging to <paramref name="owner"/>. Called from
        /// <see cref="GodManager.ExposeData"/>.</summary>
        public static void ExposeData(GodManager owner)
        {
            EdictNeed? need = Scribe.mode == LoadSaveMode.Saving ? ByGame.GetValue(owner, _ => new EdictNeed()) : null;
            Scribe_Deep.Look(ref need, "edictNeed");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                ByGame.Remove(owner);
                ByGame.Add(owner, need ?? new EdictNeed());
            }
        }

        public void ExposeData()
        {
            Dictionary<string, int>? map = lastNeededTick;
            Scribe_Collections.Look(ref map, "lastNeededTick", LookMode.Value, LookMode.Value);
            lastNeededTick = map ?? new Dictionary<string, int>();
        }
    }
}
