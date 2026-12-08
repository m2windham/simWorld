using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Director
{
    /// <summary>What a town's council would do about the raids on it: send these men at that camp.</summary>
    public sealed class StrikeCounsel
    {
        public StrikeCounsel(CoreSettlement town, CoreSettlement camp, int fighters, int able, int raids, float winChance,
            float marchDays, float provisioned)
        {
            Town = town;
            Camp = camp;
            Fighters = fighters;
            Able = able;
            Raids = raids;
            WinChance = winChance;
            MarchDays = marchDays;
            Provisioned = provisioned;
        }

        public CoreSettlement Town { get; }

        public CoreSettlement Camp { get; }

        /// <summary>The party: every fit fighter beyond the home guard.</summary>
        public int Fighters { get; }

        /// <summary>Everyone in the town fit to fight, the party and the home guard together.</summary>
        public int Able { get; }

        /// <summary>The camp's people's raids on this town still remembered (<see cref="RaidGrievances"/>).</summary>
        public int Raids { get; }

        /// <summary>The party's chance of carrying the fight, as the fight itself reckons it (<see cref="PunitiveStrike.WinChance"/>).</summary>
        public float WinChance { get; }

        public float MarchDays { get; }

        /// <summary>The share of the round trip's food the town's granary can send with them.</summary>
        public float Provisioned { get; }

        /// <summary>One line, for a reading or a log.</summary>
        public string Why =>
            PunitiveStrike.Num(Raids) + " raids from " + (Camp.faction?.name ?? "the band") + " this year; "
            + PunitiveStrike.Num(Fighters) + " of " + PunitiveStrike.Num(Able) + " fit to fight go against "
            + PunitiveStrike.Num(PunitiveStrike.FightingMenAt(Camp)) + " at " + Camp.name + ", "
            + PunitiveStrike.Days(MarchDays) + " days off; odds "
            + WinChance.ToString("0.00", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Whether a town, left to its own council, would answer the raids on it by sending a war party at the raiders'
    /// camp, and with whom (backlog 79). The rule a frontier town actually followed before it marched, read off the
    /// same world the strike itself is fought in (<see cref="PunitiveStrike"/>, <see cref="StrikeParty"/>).
    ///
    /// <para/><b>Who asks it.</b> Only a hand that stands in for the player's own: today the arc bench's stand-in
    /// (<c>--strike auto</c>), which launches through <see cref="God.View.GodCommands.StrikeCamp"/> exactly as a player
    /// tapping the button does. Nothing in the simulation launches a strike on its own. The player's towns are the
    /// player's to send, as declaring war is (<see cref="DiplomacyAI"/> never acts for the player), and the only towns
    /// raiders raid are the player's (<see cref="IncidentWorker_RaidEnemy"/> aims at the storyteller's
    /// <see cref="CivilizationTarget"/>, which holds the player's settlements alone), so no computer-run town has a
    /// grievance to answer. The rule is written against any town's own faction, so it carries over unchanged the day
    /// raiders raid other peoples' towns too.
    ///
    /// <para/><b>RimWorld.</b> Nothing: RimWorld's factions never send a party at a raider base, and the player's caravan
    /// is the player's alone. The shape and every number are this port's own; the tests pin the behaviour (it waits
    /// for repeated raids, refuses poor odds, keeps a guard, honours a truce, sends one party, rests), not the literals.
    ///
    /// <para/><b>The history it follows.</b> A frontier did not march at the first raid. Pennsylvania endured a
    /// season of raids from Kittanning, through the autumn of 1755 into the summer of 1756, before Armstrong's column
    /// went; Rome crossed the Rhine after incursions, not before; colonial militia drafted a share of a town's men and
    /// left the rest to hold the stockade, because a town stripped of its men was the raider's easiest prize. And it
    /// counted heads first: a column went when it could expect to win, and commanders who could choose wanted clear
    /// superiority, not an even fight. So, in order:
    /// <list type="bullet">
    /// <item><b>Provoked</b>: one people has raided this town at least <see cref="RaidsToProvoke"/> times within
    /// <see cref="RaidGrievances.MemoryTicks"/> (a season's raiding). A raid beaten off still counts.</item>
    /// <item><b>Not bound</b>: no truce bought with tribute, in either direction, and no non-aggression pact. A people
    /// no longer hostile is no target at all (<see cref="PunitiveStrike.IsEnemyCamp"/>).</item>
    /// <item><b>The camp the raids come from</b>: that people's settlement nearest the town (where
    /// <see cref="WarBand.HomeOf"/> charges a raid's dead), within our march (<see cref="RaidReach.MaxTravelDays"/>).
    /// Not a farther one because the near one is too strong.</item>
    /// <item><b>The home guard stays</b> (<see cref="HomeGuard"/>): at least <see cref="HomeGuardShare"/> of those fit
    /// to fight, and never fewer than <see cref="MinHomeGuard"/>. Everyone else fit to fight goes: the frontier turned
    /// out every man it could spare, and a bigger column wins more often and is beaten off less badly.</item>
    /// <item><b>Clear superiority</b>: that party, at the food the granary can send with it, must carry the fight at
    /// least <see cref="RequiredWinChance"/> of the time by the fight's own square law (two to one in strength).
    /// Otherwise the town waits, and endures, or grows.</item>
    /// <item><b>One campaign at a time</b>: no party already out, and none sent from this town within
    /// <see cref="RestTicks"/>, whoever sent it. A column beaten off was not sent again the next month: Harmar's
    /// defeat in 1790 was answered by St Clair's column a year later.</item>
    /// </list>
    /// No roll decides it: the same world gives the same answer. The fight itself rolls, on its own stream.
    /// </summary>
    public static class StrikeCouncil
    {
        /// <summary>Raids from one people on one town, within a year, before the town marches on them.</summary>
        public const int RaidsToProvoke = 3;

        /// <summary>The least chance of carrying the fight a council marches on: strength two to one under the
        /// square law (<see cref="PunitiveStrike.WinChance"/>), the clear superiority a commander who could choose
        /// waited for.</summary>
        public const float RequiredWinChance = 0.8f;

        /// <summary>The share of a town's fit fighters that stays home to hold it.</summary>
        public const float HomeGuardShare = 0.5f;

        /// <summary>The fewest who stay home, however small the town.</summary>
        public const int MinHomeGuard = 2;

        /// <summary>After a party leaves, the town sends no other for this long: a year, one campaign.</summary>
        public const int RestTicks = GenDate.TicksPerYear;

        /// <summary>How many of <paramref name="able"/> fit fighters stay home.</summary>
        public static int HomeGuard(int able)
        {
            if (able <= 0) return 0;
            int guard = Math.Max(MinHomeGuard, (int)Math.Ceiling(able * HomeGuardShare));
            return Math.Min(able, guard);
        }

        /// <summary>The share of a round trip's food for <paramref name="fighters"/> over <paramref name="marchDays"/>
        /// each way that <paramref name="town"/>'s granary holds, 0 to 1: what <see cref="PunitiveStrike.Launch"/> would
        /// give them.</summary>
        public static float EstimatedProvisioned(CoreSettlement town, int fighters, float marchDays)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            float wanted = fighters * PunitiveStrike.NutritionPerHeadPerDay * marchDays * 2f;
            if (wanted <= 0f) return 1f;
            return Math.Min(1f, SettlementLarder.StoredNutrition(town) / wanted);
        }

        /// <summary>
        /// What <paramref name="town"/>'s council would send, and at which camp, at <paramref name="now"/>; null when it
        /// would send nobody. Reads only; launches nothing. The answer always passes
        /// <see cref="PunitiveStrike.Refusal(CoreSettlement, CoreSettlement, Faction, int)"/>.
        /// </summary>
        public static StrikeCounsel? Consider(CoreSettlement town, int now)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            Faction? ours = town.faction;
            CoreWorld? world = Find.World;
            if (ours == null || world == null) return null;

            if (PunitiveStrike.PartyFrom(town.tile) != null) return null;
            RaidGrievances grievances = Find.Storyteller.raidGrievances;
            int last = grievances.LastStrikeTick(town.tile);
            if (last >= 0 && now - last < RestTicks) return null;

            List<Pawn> able = PunitiveStrike.AbleFighters(town);
            int fighters = able.Count - HomeGuard(able.Count);
            if (fighters < 1) return null;
            List<Pawn> party = able.GetRange(0, fighters);

            float reach = RaidReach.MaxTravelDays(ours);
            StrikeCounsel? best = null;
            var weighed = new HashSet<Faction>();
            foreach (CoreSettlement s in world.Settlements)
            {
                Faction? theirs = s.faction;
                if (theirs == null || !PunitiveStrike.IsEnemyCamp(s, ours) || !weighed.Add(theirs)) continue;

                int raids = grievances.RaidsBy(town.tile, theirs, now);
                if (raids < RaidsToProvoke) continue;
                if (ours.InTruceWith(theirs) || theirs.InTruceWith(ours) || ours.HasNonAggressionPactWith(theirs)) continue;

                CoreSettlement? camp = CampOf(town, theirs, out float days);
                if (camp == null || days > reach) continue;
                if (PunitiveStrike.Refusal(town, camp, ours, fighters) != null) continue;

                float provisioned = EstimatedProvisioned(town, fighters, days);
                float chance = PunitiveStrike.WinChance(PunitiveStrike.PartyStrength(party, provisioned), PunitiveStrike.CampStrength(camp));
                if (chance < RequiredWinChance) continue;

                var counsel = new StrikeCounsel(town, camp, fighters, able.Count, raids, chance, days, provisioned);
                if (best == null || Better(counsel, best)) best = counsel;
            }
            return best;
        }

        /// <summary>The worst raider first; then the surest fight; then the nearer camp; then the lower tile.</summary>
        private static bool Better(StrikeCounsel a, StrikeCounsel b)
        {
            if (a.Raids != b.Raids) return a.Raids > b.Raids;
            if (a.WinChance != b.WinChance) return a.WinChance > b.WinChance;
            if (a.MarchDays != b.MarchDays) return a.MarchDays < b.MarchDays;
            return a.Camp.tile < b.Camp.tile;
        }

        /// <summary>The camp <paramref name="town"/> would march on to answer <paramref name="theirs"/>: their settlement
        /// with people in it nearest by march, reachable or not (a farther one is not struck in its place); null when
        /// they hold none with a route.</summary>
        public static CoreSettlement? CampOf(CoreSettlement town, Faction theirs, out float days)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (theirs == null) throw new ArgumentNullException(nameof(theirs));
            CoreSettlement? nearest = null;
            days = float.PositiveInfinity;
            CoreWorld? world = Find.World;
            Faction? ours = town.faction;
            if (world == null || ours == null) return null;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (!ReferenceEquals(s.faction, theirs) || s.TotalPopulation <= 0) continue;
                float d = PunitiveStrike.MarchDays(town, s, ours);
                if (float.IsInfinity(d)) continue;
                if (nearest == null || d < days || (d == days && s.tile < nearest.tile))
                {
                    nearest = s;
                    days = d;
                }
            }
            return nearest;
        }
    }
}
