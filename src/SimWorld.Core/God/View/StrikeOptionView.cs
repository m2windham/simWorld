using System;
using System.Collections.Generic;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.God.View
{
    /// <summary>
    /// One enemy camp one of our towns could send a war party at (<see cref="GodCommands.StrikeCamp"/>): who holds it,
    /// how many fighting men, how far, how many the town can send, and whether it can go now.
    ///
    /// <para/><b>The view lists what the command would accept and nothing it would not.</b> A row exists for every
    /// pair of one of our towns and an enemy camp within its march; <see cref="CanStrike"/> is true exactly when the
    /// command, given a party of one to <see cref="AbleFighters"/>, does it; and when it is false,
    /// <see cref="Reason"/> is the command's own refusal, word for word, read from the one place both read it
    /// (<see cref="PunitiveStrike.Refusal(CoreSettlement, CoreSettlement, Faction)"/>). A camp beyond the march is not
    /// listed: there is nothing the player can do about it from here.
    /// </summary>
    public sealed class StrikeOptionView
    {
        internal StrikeOptionView(
            int fromTile, string fromName, int ableFighters, int campTile, string campName, string bandName,
            string civilizationId, int campPeople, int fightingMen, float marchDays, bool canStrike, string reason)
        {
            FromTile = fromTile;
            FromName = fromName;
            AbleFighters = ableFighters;
            CampTile = campTile;
            CampName = campName;
            BandName = bandName;
            CivilizationId = civilizationId;
            CampPeople = campPeople;
            FightingMen = fightingMen;
            MarchDays = marchDays;
            CanStrike = canStrike;
            Reason = reason;
        }

        /// <summary>The town a party would set out from: the first handle <see cref="GodCommands.StrikeCamp"/> takes.</summary>
        public int FromTile { get; }

        public string FromName { get; }

        /// <summary>How many of the town's people are fit to fight now: the most a party can be.</summary>
        public int AbleFighters { get; }

        /// <summary>The camp's tile: the second handle <see cref="GodCommands.StrikeCamp"/> takes.</summary>
        public int CampTile { get; }

        public string CampName { get; }

        /// <summary>The people who hold the camp.</summary>
        public string BandName { get; }

        /// <summary>Their <see cref="FactionRelationView.CivilizationId"/>, to cross-reference the diplomacy screen.</summary>
        public string CivilizationId { get; }

        /// <summary>Everyone in the camp, fighting or not.</summary>
        public int CampPeople { get; }

        /// <summary>The men who would meet a war party there (<see cref="PunitiveStrike.FightingMenAt"/>).</summary>
        public int FightingMen { get; }

        /// <summary>Days of march each way.</summary>
        public float MarchDays { get; }

        /// <summary>True when the town can send a party there now.</summary>
        public bool CanStrike { get; }

        /// <summary>Why not, in the simulation's own words; empty when it can.</summary>
        public string Reason { get; }

        /// <summary>Every row, for every town of ours and every enemy camp within its march. Empty with no player
        /// civilization or no world.</summary>
        internal static IReadOnlyList<StrikeOptionView> Now()
        {
            var rows = new List<StrikeOptionView>();
            Faction? player = Find.FactionManager?.OfPlayer;
            CoreWorld? world = Find.World;
            if (player == null || world == null) return rows;

            var ours = new List<CoreSettlement>();
            var camps = new List<CoreSettlement>();
            foreach (CoreSettlement s in world.Settlements)
            {
                if (ReferenceEquals(s.faction, player)) ours.Add(s);
                else if (PunitiveStrike.IsEnemyCamp(s, player)) camps.Add(s);
            }

            float reach = RaidReach.MaxTravelDays(player);
            for (int t = 0; t < ours.Count; t++)
            {
                CoreSettlement town = ours[t];
                int able = PunitiveStrike.AbleFighters(town).Count;
                for (int c = 0; c < camps.Count; c++)
                {
                    CoreSettlement camp = camps[c];
                    float days = PunitiveStrike.MarchDays(town, camp, player);
                    if (float.IsInfinity(days) || days > reach) continue;
                    string? refusal = PunitiveStrike.Refusal(town, camp, player);
                    Faction band = camp.faction!;
                    rows.Add(new StrikeOptionView(
                        town.tile, town.name, able, camp.tile, camp.name, band.name, band.loadID,
                        camp.TotalPopulation, PunitiveStrike.FightingMenAt(camp), days,
                        refusal == null, refusal ?? ""));
                }
            }
            return rows;
        }
    }

    /// <summary>A war party that is away: where from, where to, how many, and when it is due at the camp and home.
    /// What happened at the camp is told in a letter when it returns, not here.</summary>
    public sealed class StrikeUnderwayView
    {
        internal StrikeUnderwayView(
            int fromTile, string fromName, int campTile, string campName, string bandName, int sent, int living,
            int departTick, int arriveTick, int returnTick, bool arrived)
        {
            FromTile = fromTile;
            FromName = fromName;
            CampTile = campTile;
            CampName = campName;
            BandName = bandName;
            Sent = sent;
            Living = living;
            DepartTick = departTick;
            ArriveTick = arriveTick;
            ReturnTick = returnTick;
            MarchingHome = arrived;
        }

        public int FromTile { get; }

        public string FromName { get; }

        public int CampTile { get; }

        public string CampName { get; }

        public string BandName { get; }

        /// <summary>How many set out.</summary>
        public int Sent { get; }

        /// <summary>How many of them are alive now.</summary>
        public int Living { get; }

        public int DepartTick { get; }

        /// <summary>When the party reaches the camp.</summary>
        public int ArriveTick { get; }

        /// <summary>When the survivors are home.</summary>
        public int ReturnTick { get; }

        /// <summary>False on the way out, true on the way back.</summary>
        public bool MarchingHome { get; }

        internal static IReadOnlyList<StrikeUnderwayView> Now()
        {
            List<StrikeParty> parties = PunitiveStrike.Underway();
            var rows = new List<StrikeUnderwayView>(parties.Count);
            for (int i = 0; i < parties.Count; i++)
            {
                StrikeParty p = parties[i];
                rows.Add(new StrikeUnderwayView(p.FromTile, p.FromName, p.CampTile, p.CampName, p.Band?.name ?? "",
                    p.Sent, p.Living.Count, p.DepartTick, p.ArriveTick, p.ReturnTick, p.Arrived));
            }
            return rows;
        }
    }
}
