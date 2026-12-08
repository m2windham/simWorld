using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// A stand-in player who sends a war party whenever a town's council would (<c>--strike auto</c>, backlog 79).
    /// Nobody presses StrikeCamp in a bench run, so without this an arc run says nothing about what striking a raiders'
    /// camp does over the ages. Each day it asks <see cref="StrikeCouncil.Consider"/> of every town of ours and, where
    /// the council would march, launches through the god's own command (<see cref="GodCommands.StrikeCamp"/>), exactly
    /// as a player would. It reads no outcome before choosing, and counts what came of each party.
    /// </summary>
    internal sealed class StrikeStandIn
    {
        private readonly List<(int Day, string Why, StrikeParty Party)> launched = new List<(int, string, StrikeParty)>();
        private int refused;

        public void DayTick(int day, Game game)
        {
            Faction? player = Find.FactionManager.OfPlayer;
            SimWorld.World.World? world = game.World;
            if (player == null || world == null) return;
            int now = Find.TickManager.TicksGame;
            foreach (SimWorld.World.Settlement town in world.Settlements.Where(s => ReferenceEquals(s.faction, player)).ToList())
            {
                StrikeCounsel? counsel = StrikeCouncil.Consider(town, now);
                if (counsel == null) continue;
                GodCommandResult result = GodCommands.StrikeCamp(town.tile, counsel.Camp.tile, counsel.Fighters);
                if (result.Outcome != GodCommandOutcome.Done)
                {
                    refused++;
                    continue;
                }
                StrikeParty? party = PunitiveStrike.PartyFrom(town.tile);
                if (party != null) launched.Add((day, counsel.Why, party));
            }
        }

        /// <summary>Strikes launched so far, for the per-sample line.</summary>
        public string Line()
        {
            int away = launched.Count(l => !l.Party.Finished);
            return "strikes: " + Num(launched.Count) + " launched, " + Num(away) + " away"
                + (launched.Count > 0 ? "; last d" + Num(launched[launched.Count - 1].Day) + " " + launched[launched.Count - 1].Why : "");
        }

        public string Summary()
        {
            var lines = new List<string>();
            int burned = 0, beaten = 0, gone = 0, stood = 0, none = 0, pending = 0, ourDead = 0, theirDead = 0, wounded = 0, sent = 0, broken = 0;
            foreach ((int day, string why, StrikeParty p) in launched)
            {
                sent += p.Sent;
                ourDead += p.OurDead;
                theirDead += p.TheirDead;
                wounded += p.Wounded;
                if (p.CampBroken) broken++;
                switch (p.Result)
                {
                    case StrikeResult.CampBurned: burned++; break;
                    case StrikeResult.BeatenOff: beaten++; break;
                    case StrikeResult.CampGone: gone++; break;
                    case StrikeResult.StoodDown: stood++; break;
                    case StrikeResult.NoneArrived: none++; break;
                    default: pending++; break;
                }
                lines.Add("  d" + Num(day) + " " + p.FromName + " -> " + p.CampName + ": " + p.Result + ", sent " + Num(p.Sent)
                    + ", ours dead " + Num(p.OurDead) + ", theirs dead " + Num(p.TheirDead) + ", wounded " + Num(p.Wounded)
                    + (p.CampBroken ? ", camp gone" : "") + " (" + why + ")");
            }
            string head = "strike stand-in: " + Num(launched.Count) + " launched (" + Num(sent) + " fighters), " + Num(burned)
                + " burned, " + Num(beaten) + " beaten off, " + Num(gone) + " camp gone, " + Num(stood) + " stood down, "
                + Num(none) + " none arrived, " + Num(pending) + " still out; camps broken " + Num(broken) + "; ours dead "
                + Num(ourDead) + ", theirs dead " + Num(theirDead) + ", wounded " + Num(wounded) + "; refused " + Num(refused);
            return lines.Count == 0 ? head : head + "\n" + string.Join("\n", lines);
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
