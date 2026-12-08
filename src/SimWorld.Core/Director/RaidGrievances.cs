using System;
using System.Collections.Generic;

using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Which people has raided which of our towns, and when; and when each town last sent a war party out
    /// (backlog 79). The memory a town's council reads before it answers raids with a strike (<see cref="StrikeCouncil"/>).
    ///
    /// <para/><b>Why it exists.</b> Nothing kept it. <see cref="RaidReputation"/> remembers raids beaten off, by
    /// nobody in particular; <see cref="RaidAftermath"/> remembers deaths; the chronicle is a capped narrative. None
    /// can say "the band at the ford has raided this town three times since spring", which is the one fact a frontier
    /// town went to war on. A raid is recorded here as it lands (<see cref="IncidentWorker_RaidEnemy"/>, both the
    /// watched and the abstract path), against the town it fell on and the people that sent it, whatever came of it:
    /// a raid beaten off at the palisade was still a raid.
    ///
    /// <para/>Peoples are keyed by <see cref="Faction.loadID"/> and towns by tile, so the ledger holds no reference
    /// into the world and saves as plain values. A raid is forgotten after <see cref="MemoryTicks"/>: grievance fades,
    /// and a band that has kept away for a year is not what a town marches on.
    /// </summary>
    public sealed class RaidGrievances : IExposable
    {
        /// <summary>A raid is remembered this long: a year, one raiding season and the winter after it.</summary>
        public const int MemoryTicks = GenDate.TicksPerYear;

        private List<Entry> raids = new List<Entry>();
        private Dictionary<int, int> lastStrikeTick = new Dictionary<int, int>();

        /// <summary>Every raid still remembered, oldest first. For readings and tests.</summary>
        public int RaidsRemembered => raids.Count;

        /// <summary>A raid by <paramref name="raider"/> landed on the town on <paramref name="townTile"/> at
        /// <paramref name="tick"/>. Forgets raids older than <see cref="MemoryTicks"/> as it goes.</summary>
        public void Notify_Raid(int townTile, Faction raider, int tick)
        {
            if (raider == null) throw new ArgumentNullException(nameof(raider));
            Forget(tick);
            raids.Add(new Entry { townTile = townTile, raider = raider.loadID, tick = tick });
        }

        /// <summary>Raids by <paramref name="raider"/> on the town on <paramref name="townTile"/> within
        /// <see cref="MemoryTicks"/> of <paramref name="now"/>.</summary>
        public int RaidsBy(int townTile, Faction raider, int now)
        {
            if (raider == null) throw new ArgumentNullException(nameof(raider));
            int n = 0;
            for (int i = 0; i < raids.Count; i++)
            {
                Entry e = raids[i];
                if (e.townTile == townTile && e.raider == raider.loadID && now - e.tick <= MemoryTicks && e.tick <= now) n++;
            }
            return n;
        }

        /// <summary>A war party left the town on <paramref name="townTile"/> at <paramref name="tick"/>, whoever sent it
        /// (<see cref="PunitiveStrike.Launch"/>).</summary>
        public void Notify_StrikeLaunched(int townTile, int tick) => lastStrikeTick[townTile] = tick;

        /// <summary>When the town on <paramref name="townTile"/> last sent a war party out, or -1 if it never has.</summary>
        public int LastStrikeTick(int townTile) => lastStrikeTick.TryGetValue(townTile, out int t) ? t : -1;

        private void Forget(int now) => raids.RemoveAll(e => now - e.tick > MemoryTicks);

        public void ExposeData()
        {
            List<Entry>? r = raids;
            Scribe_Collections.Look(ref r, "raids", LookMode.Deep);
            raids = r ?? new List<Entry>();
            Dictionary<int, int>? s = lastStrikeTick;
            Scribe_Collections.Look(ref s, "lastStrikeTick", LookMode.Value, LookMode.Value);
            lastStrikeTick = s ?? new Dictionary<int, int>();
        }

        /// <summary>One raid, as values.</summary>
        public sealed class Entry : IExposable
        {
            public int townTile = -1;
            public string raider = "";
            public int tick;

            public void ExposeData()
            {
                Scribe_Values.Look(ref townTile, "townTile", -1);
                Scribe_Values.Look(ref raider, "raider", "");
                Scribe_Values.Look(ref tick, "tick");
            }
        }
    }
}
