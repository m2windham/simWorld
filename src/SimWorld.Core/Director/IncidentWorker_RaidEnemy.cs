using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Director
{
    /// <summary>
    /// Real raid squad generation (RimWorld: <c>RimWorld.IncidentWorker_RaidEnemy</c>), replacing
    /// <see cref="IncidentWorker_Placeholder"/> for <see cref="IncidentDefOf.RaidEnemy"/>. Picks a hostile
    /// faction, a <see cref="RaidStrategyDef"/> that faction's tech level allows, and spends
    /// <see cref="IncidentParms.points"/> — scaled by the strategy's <see cref="RaidStrategyDef.pointsFactor"/> —
    /// against that faction's own <see cref="FactionDef.pawnGroupMakers"/> through
    /// <see cref="PawnGroupMakerUtility"/>. A neolithic faction can never field an industrial raider: its own
    /// <see cref="PawnGroupMaker"/> only lists neolithic <see cref="PawnKindDef"/>s in the first place, and
    /// every generated pawn's weapon is separately capped at the same faction's tech level
    /// (<see cref="Pawns.Generation.PawnWeaponGenerator"/>) as a second, independent check.
    /// <para/>
    /// <b>Every raid resolves, and exactly one of two ways.</b> A civilization is several settlements and the
    /// player has at most one of them open, so most raids land somewhere nobody is looking — that is by
    /// design (<see cref="CivilizationTarget.ChooseTargetSettlement"/> weights by population and excludes
    /// nobody, and it deliberately still does, because a world that is only raided where the camera points is
    /// a stage set). What was wrong was the *other* half: a raid on a settlement with no reachable map
    /// generated a full squad, spawned nobody, changed nothing and returned true, so the chronicle recorded a
    /// raid on a world that had not moved. The two paths now are:
    /// <list type="bullet">
    /// <item><b>On the watched settlement's own interior</b> — the squad spawns and fights for real. This is
    /// the only physical path, and the condition is attention rather than merely "a map exists": only a
    /// <see cref="PawnTier.Full"/> citizen is ever placed on an interior
    /// (<c>World.Settlement.SyncCitizenSpawns</c>), and for an ordinary citizen only attention holds them
    /// there (spec §11.2/§11.3). Spawning raiders onto the cached-but-unattended interior of a town the
    /// player once opened would put them in an empty map with nobody to fight — the same silent nothing in a
    /// different costume, and one <c>GodCommands.GenerateSettlementInterior</c> makes directly reachable.</item>
    /// <item><b>Anywhere else</b> — <see cref="SettlementRaidResolver"/> resolves it abstractly against the
    /// settlement's own ability to defend itself, kills on both sides, takes goods if it got in, and says so
    /// in the chronicle. See that class for why the alternative (generating the interior on demand) is
    /// rejected.</item>
    /// </list>
    /// <para/>
    /// <see cref="CivilizationTarget.Map"/> — the settable hook nothing in the core has ever set — survives as
    /// exactly what it is: the arrival map for a target that has no settlements at all, which is a test pose
    /// rather than a running game. A civilization with settlements resolves through them.
    /// <para/>
    /// Arrival is RimWorld's <c>PawnsArrivalModeWorker_EdgeWalkIn</c>: one entry cell on a random map edge for
    /// the group, then each pawn placed on a walkable cell near it (<see cref="ClosewalkRadius"/>), and then
    /// — the part that used to be missing, and that left a generated raid standing on the map edge for as
    /// long as anyone cared to watch — the squad is handed the standing goal that walks it to the town
    /// (<see cref="SimWorld.AI.DutyDefOf.AssaultSettlement"/>, assigned in <see cref="Arrive"/>). The
    /// behaviour behind that goal is the AI module's, as it always was; what this module owes it is the
    /// order, which is RimWorld's own division too (its arrival worker spawns, and <c>LordMaker</c> is called
    /// beside it).
    /// </summary>
    public sealed class IncidentWorker_RaidEnemy : IncidentWorker
    {
        /// <summary>Test/inspection hook (mirrors <see cref="Combat.Verb_LaunchProjectile.LastShot"/>'s
        /// pattern): the faction the most recent successful firing raided with.</summary>
        public Faction? LastRaidFaction { get; private set; }

        /// <summary>The faction the most recent unforced firing drew and then kept home because it is
        /// <see cref="Sworn"/>, or because its tribute demand still waits on the town's answer
        /// (<see cref="Quests.BandTribute.AwaitingAnswer"/>), or null when the last firing was not kept home. A diagnostic like the other
        /// <c>Last*</c> members, not saved state.</summary>
        public Faction? LastKeptHome { get; private set; }

        /// <summary>The raiding band whose demand for tribute went out in place of this firing's raid (backlog 74,
        /// <see cref="Quests.BandTribute"/>); null when the firing raided or was kept home.</summary>
        public Faction? LastDemanded { get; private set; }

        /// <summary>The people whose war party the most recent firing reported sighted (RaidForewarning) in place of
        /// landing it, or null. A diagnostic like the other <c>Last*</c> members.</summary>
        public Faction? LastWarned { get; private set; }

        /// <summary>Whether the most recent firing sent outlaws (<see cref="OutlawBand"/>) because no people could
        /// raid. A diagnostic like the other <c>Last*</c> members.</summary>
        public bool LastOutlaws { get; private set; }

        /// <summary>What outlaws took from the town's carts when the most recent firing kept them to the roads
        /// (<see cref="OutlawRoads"/>), or null. A diagnostic like the other <c>Last*</c> members.</summary>
        public OutlawRoads.Robbery? LastRoadRobbery { get; private set; }

        /// <summary>What outlaws stole when the most recent firing sent them into a small town by night
        /// (<see cref="OutlawNightTheft"/>), or null. A diagnostic like the other <c>Last*</c> members.</summary>
        public OutlawNightTheft.Theft? LastNightTheft { get; private set; }

        /// <summary>Whether any people hostile to the player, able to raid yet, in reach and not sworn to peace exists:
        /// the same test <see cref="ResolveFaction"/>'s draw applies, without the draw.</summary>
        private static bool AnyRaiderInReach(IncidentParms parms)
        {
            Faction? player = Find.FactionManager.OfPlayer;
            if (player == null) return false;
            foreach (Faction f in Find.FactionManager.GetFactions())
            {
                if (ReferenceEquals(f, player) || !f.HostileTo(player)) continue;
                if (FactionRaidRules.CanRaidYet(f) && RaidReach.CanRaid(f, parms.target) && !Sworn(f)) return true;
            }
            return false;
        }

        /// <summary>The tactic the most recent successful firing picked.</summary>
        public RaidStrategyDef? LastRaidStrategy { get; private set; }

        /// <summary>The squad the most recent successful firing generated.</summary>
        public IReadOnlyList<Pawn>? LastRaidPawns { get; private set; }

        /// <summary>The settlement the most recent successful firing aimed at, or null when the civilization
        /// had none attached. A diagnostic of the last fire like the other <c>Last*</c> members here, not
        /// saved state.</summary>
        public SimWorld.World.Settlement? LastRaidSettlement { get; private set; }

        /// <summary>What the most recent firing did when it resolved abstractly, or null when it resolved on a
        /// map (or had no settlement to resolve against). A diagnostic like the other <c>Last*</c> members.</summary>
        public SettlementRaidOutcome? LastRaidOutcome { get; private set; }

        /// <summary>RimWorld's own <c>PawnsArrivalModeWorker_EdgeWalkIn</c> constant: each arriving pawn is
        /// placed on a walkable cell within this radius of the group's entry cell.</summary>
        public const int ClosewalkRadius = 8;

        /// <summary>Tries before <see cref="RandomClosewalkCellNear"/> gives up and uses the entry cell itself
        /// — RimWorld's <c>CellFinder.RandomClosewalkCellNear</c> bails to the root the same way rather than
        /// searching exhaustively for a cell a raid does not need to be on.</summary>
        private const int ClosewalkTries = 30;

        /// <summary>
        /// Points to spend, a faction to send, and no lull on: raiders who have just stripped a town move on for a
        /// season (<see cref="RaidAftermath"/>), nobody raids in winter before industry (<see cref="RaidingSeason"/>),
        /// and a people that has been beating raids off is left alone for a while (<see cref="RaidReputation"/>).
        /// A forced firing is a decision someone else already made and is not held back.
        /// </summary>
        protected override bool CanFireNowSub(IncidentParms parms) =>
            parms.points > 0f
            && (parms.forced || !InLull(parms.target))
            && (ResolveFaction(parms) != null
                || (!parms.forced && parms.faction == null && OutlawBand.CanCome(parms.target)));

        /// <summary>Whether any of the raid lulls holds for <paramref name="target"/> now.</summary>
        public static bool InLull(IIncidentTarget? target)
        {
            int now = Find.TickManager.TicksGame;
            Storyteller st = Find.Storyteller;
            return st.raidAftermath.InRespite(now) || st.raidReputation.Deters(now) || RaidingSeason.InLull(target);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            // The draw runs over every people able to raid, sworn ones included, and a sworn pick stays home: a
            // town that has bought off one of three raiding neighbours is raided about a third less, not raided
            // as often by the other two (backlog 68). With nobody sworn this is the same draw as before.
            bool unforced = parms.faction == null;
            Faction? faction = ResolveFaction(parms, includeSworn: true);
            LastKeptHome = null;
            LastDemanded = null;
            LastWarned = null;
            LastOutlaws = false;
            LastRoadRobbery = null;
            LastNightTheft = null;
            // No people can raid this town (every one in reach is sworn to peace, or none is hostile): outlaws may
            // come instead (OutlawBand, backlog 127). The roll is made only here, so a town with an enemy in reach
            // draws exactly as it did before.
            // The people drawn has told the town it is too few to come (WarBandRestraint): the land it no longer
            // holds is open to outlaws, as brigands fill the roads a weakened power can no longer keep (round 5
            // blind review, hands-off seed 99: once both neighbours stayed home, nothing came for the last 125 days
            // of a 600-day run). Outlaws take the turn on the usual roll; otherwise the people is asked again, so it
            // still comes once its numbers have grown.
            if (unforced && faction != null && !OutlawBand.Is(faction)
                && Find.Storyteller.raidAftermath.Restraint.Told(faction) && OutlawBand.CanCome(parms.target)
                && !OutlawRoads.Cleared(Find.TickManager.TicksGame) && Rand.Value < OutlawBand.ChanceNow(parms.target))
            {
                faction = OutlawBand.GetOrMake();
                parms.points *= OutlawBand.PointsFactor * Find.Storyteller.raidAftermath.Outlaws.Factor;
                LastOutlaws = true;
            }
            else if (unforced && !AnyRaiderInReach(parms) && OutlawBand.CanCome(parms.target))
            {
                // A posse broke the last band: the roads stay clear for a while (OutlawRoads).
                if (OutlawRoads.Cleared(Find.TickManager.TicksGame))
                {
                    LastKeptHome = faction;
                    return false;
                }
                // Always one draw, so the stream moves as it did; quiet roads only change the odds (OutlawBand.ChanceNow).
                if (!(Rand.Value < OutlawBand.ChanceNow(parms.target)))
                {
                    LastKeptHome = faction;
                    return false;
                }
                faction = OutlawBand.GetOrMake();
                parms.points *= OutlawBand.PointsFactor * Find.Storyteller.raidAftermath.Outlaws.Factor;
                LastOutlaws = true;
            }
            if (faction == null) return false;
            bool outlaws = OutlawBand.Is(faction);
            int now = Find.TickManager.TicksGame;
            RaidAftermath aftermath = Find.Storyteller.raidAftermath;

            // A war party that was seen coming arrives (RaidForewarning, lane L3) — unless it is bound by a truce made
            // since it set out, or is no longer our enemy, in which case it turns for home and the town is told.
            PendingWarParty? arriving = unforced ? null : aftermath.Forewarning.ClaimArrival(faction, now);
            if (arriving != null)
            {
                string? turnedBack = RaidForewarning.WhyTurnedBack(faction);
                if (turnedBack != null)
                {
                    RaidForewarning.TellTurnedBack(arriving, faction, turnedBack);
                    return false;
                }
            }
            bool campaign = !unforced && arriving == null && WarCampaign.IsFiring(faction);
            // One war party on the road at a time: while one is coming, or a raid already aimed at the town (a
            // reprisal) waits to land, an ordinary raid waits behind it.
            if (unforced && (aftermath.Forewarning.AnyOnTheRoad(now) || Find.Storyteller.incidentQueue.AnyRaidQueued()))
            {
                LastKeptHome = faction;
                return false;
            }
            if (parms.faction == null && !outlaws && Sworn(faction))
            {
                LastKeptHome = faction;
                return false;
            }
            // A raiding band that has not asked this year sends its demand instead of its war party, and raids only if
            // it is refused (Quests.BandTribute, backlog 74). A raid someone already aimed, a reprisal among them, is
            // not turned back into a demand.
            if (parms.faction == null && !outlaws && Quests.BandTribute.TryDemand(faction, parms.points, out _))
            {
                LastDemanded = faction;
                return false;
            }
            // While its demand waits on the town's answer, the people that made it stays home: the raid it holds back
            // is the reprisal, if the answer is no.
            if (parms.faction == null && Quests.BandTribute.AwaitingAnswer(faction))
            {
                LastKeptHome = faction;
                return false;
            }

            RaidStrategyDef strategy = ChooseStrategy(faction);
            var groupParms = new PawnGroupMakerParms
            {
                faction = faction,
                groupKind = strategy.Worker.PawnGroupKind,
                points = Math.Max(parms.points * strategy.pointsFactor, 0f),
                raidStrategy = strategy,
            };

            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(groupParms);
            int mustered = pawns.Count;
            // A war party is the raiders' own fighting men, however rich the town they come for (WarBand, backlog 68).
            WarBand.HoldToBand(pawns, faction);
            // A people that can field less than half the party taking this town would want keeps its men at home: an
            // ordinary raid looks for plunder it can carry off, not a town that will break it (WarBandRestraint).
            // A reprisal, a campaign or a party already on the road still comes; outlaws have their own cap.
            if (unforced && !outlaws)
            {
                if (WarBandRestraint.TooFew(mustered, pawns.Count))
                {
                    aftermath.Restraint.Notify_KeptHome(faction, pawns.Count, mustered);
                    LastKeptHome = faction;
                    return false;
                }
                aftermath.Restraint.Notify_Fielded(faction);
            }
            // A war party that was seen coming arrives as large as it was seen, not as a fresh muster draws it (backlog 129).
            RaidForewarning.HoldToSighted(pawns, arriving);
            // Outlaws are a robber band, not a people's fighting men: a handful to a dozen (OutlawBand.BandCap).
            if (outlaws) OutlawBand.HoldToBand(pawns, parms.target, Find.Storyteller.raidAftermath.Outlaws.Factor);
            // ...and never fewer than three: two men on a road are thieves, not a band (OutlawBand.TopUp).
            if (outlaws) OutlawBand.TopUp(pawns, faction);
            if (pawns.Count == 0) return false;

            // Every raider remembers that this incident put it here, exactly as IncidentWorker_ManhunterPack's
            // animals do — and before either path below, because both read it. On a watched map a citizen shot
            // dead is credited through the killer (StorytellerDeathEvents.SourceOf), and a citizen who is only
            // wounded carries the raid on the wound itself (Hediff.sourceIncident, stamped from this field by
            // DamageWorker_AddInjury), so bleeding out or dying of the infection a day later is still the
            // raid's doing. Unwatched, SettlementRaidResolver credits its kills to whatever the squad says it
            // came from. Without this line every one of those read null, and a raid that wiped out a
            // settlement was reported as having killed nobody (docs/perf/storyteller-populated).
            for (int i = 0; i < pawns.Count; i++) pawns[i].spawnedByIncident = def?.defName;

            // Which settlement the raid falls on: a civilization of several towns is raided somewhere in
            // particular, weighted by where its people are and how near the raiders are (RaidReach: the
            // frontier facing them, not the capital behind it). Watched or not is still no part of it — the fix
            // for "raids land where nobody is looking" is to make those raids real, not to aim them at the camera.
            var civ = parms.target as CivilizationTarget;
            // A war party that was seen coming falls on the town it was seen coming for, if that town still stands.
            SimWorld.World.Settlement? warnedFor = arriving == null || civ == null ? null : SettlementAt(civ, arriving.settlementTile);
            LastRaidSettlement = civ == null ? null : warnedFor ?? RaidReach.ChooseTargetSettlement(civ, faction, Rand.Current);
            LastRaidOutcome = null;

            // A band that comes for a small town steals from it by night (OutlawNightTheft): frontier homesteads lost
            // stores and stock to thieves far more often than they were stormed, and a hamlet has few carts to rob.
            // Asked before the roads, so a small town that outnumbers the band is still stolen from, not robbed on the
            // road. No draw either way.
            if (outlaws && unforced && LastRaidSettlement != null && OutlawNightTheft.StealsAtNight(LastRaidSettlement))
            {
                LastRaidPawns = null;
                LastRaidFaction = faction;
                LastNightTheft = Find.Storyteller.raidAftermath.Watch.TryTurnBack(LastRaidSettlement, pawns.Count, atNight: true)
                    ? null
                    : OutlawNightTheft.Steal(LastRaidSettlement, pawns.Count, faction);
                return true;
            }
            // Outlaws too few to come at a bigger town that outnumbers them two to one keep to the roads and rob its
            // carts instead (OutlawRoads.OutnumberedBy): highwaymen did not storm towns.
            if (outlaws && unforced && LastRaidSettlement != null && OutlawRoads.KeepToTheRoads(LastRaidSettlement, pawns.Count))
            {
                // Nobody arrived: no squad for a reader to count as raiders, and none left over from the last raid.
                LastRaidPawns = null;
                LastRaidFaction = faction;
                // A watch on the roads may turn the band back before it robs anything (RoadWatch).
                LastRoadRobbery = Find.Storyteller.raidAftermath.Watch.TryTurnBack(LastRaidSettlement, pawns.Count)
                    ? null
                    : OutlawRoads.Rob(LastRaidSettlement, pawns.Count);
                return true;
            }
            // A band that comes at the town spends itself on the walls, win or lose (OutlawBoldness).
            if (outlaws && unforced) Find.Storyteller.raidAftermath.Outlaws.Notify_CameAtTown();

            // Why they came and why this many, read before anybody is hurt: the abstract fight below changes
            // the very wealth and head count the raid was sized from (RaidCause).
            string why = RaidCause.Describe(faction, parms.target);

            Map.Map? map = ArrivalMapFor(civ, LastRaidSettlement);
            if (map != null)
            {
                // The watch sees the band before it lands (RaidForewarning, lane L3): the raid is queued for when it
                // arrives and nothing spawns now. Only a raid of the storyteller's own choosing, or a war campaign, on a
                // real settlement; a band that slips past the watch lands now, as before.
                if ((unforced || campaign) && arriving == null && LastRaidSettlement != null)
                {
                    int side = RaidForewarning.SideOf(FindEntryCell(map, faction, LastRaidSettlement, Rand.Current, -1), map);
                    if (aftermath.Forewarning.TryWarn(def!, parms, faction, LastRaidSettlement, pawns.Count, side, why, campaign, Rand.Current))
                    {
                        LastWarned = faction;
                        return false;
                    }
                }
                // What they came for, read from the odds now that the band stands at the edge (RaidShapes, backlog 82).
                strategy = RaidShapes.Choose(strategy, faction, pawns, LastRaidSettlement, map, Rand.Current);
                parms.location = Arrive(pawns, faction, map, LastRaidSettlement, Rand.Current, arriving?.side ?? -1, strategy, out SimWorld.AI.Group.Lord lord);
                if (LastRaidSettlement != null)
                {
                    parms.location.tile = LastRaidSettlement.tile;
                    // The raid's account opens as it lands, and is written once the band is gone (RaidAccounts).
                    aftermath.Accounts.OpenFor(faction, lord, LastRaidSettlement, pawns.Count, arriving != null);
                }
                SendLetter(LastRaidSettlement, faction, strategy, pawns.Count, null, parms.location, pawns,
                    arriving == null ? why : "", arriving);
            }
            else if (LastRaidSettlement != null)
            {
                int ledgerBefore = Find.Storyteller.deaths.AttributedTo(def?.defName);
                LastRaidOutcome = SettlementRaidResolver.Resolve(LastRaidSettlement, pawns, faction, Rand.Current);
                // Its dead are charged to this people here, so the accounts do not charge them again (lane L3).
                aftermath.Accounts.Absorb(Find.Storyteller.deaths.AttributedTo(def?.defName) - ledgerBefore);
                // The raiders who fell were the band's own men (WarBand). On a watched map the death funnel charges
                // each one as he falls; here the fight was one engagement, so it is charged once.
                WarBand.ChargeLosses(faction, LastRaidSettlement.tile, LastRaidOutcome.Value.RaidersKilled);
                // Held, and at a price the neighbours would call a defence: a town that kept the band out but buried
                // more of its own than it killed is not one raiders learn to leave alone (LordJob_AssaultColony.BeatenOff).
                SettlementRaidOutcome held = LastRaidOutcome.Value;
                bool beaten = held.Repelled && held.TotalLivesLost <= held.RaidersKilled;
                // The run's recap counts it beaten off by the same measure (Sim.RunStory.RaidsWithstood).
                if (beaten) Find.CurrentGame?.RunStory.NoteRaidBeatenOff();
                // The renown goes into this raid's own letter, not a letter of its own (lane L3, boredom C5).
                string? renown = beaten
                    ? Find.Storyteller.raidReputation.Notify_RaidRepulsed(now, faction.name, sendLetter: false)
                    : null;
                // The blood between us (BloodLedger): their dead and ours, and whether this pays back an older debt.
                Factions.BloodLedger blood = aftermath.Blood;
                int owedBefore = blood.Owed(faction);
                blood.CreditOurDead(faction, held.TotalLivesLost, null, now);
                blood.CreditTheirDead(faction, held.RaidersKilled);
                blood.CreditRaid(faction, pawns.Count, beaten);
                string? avenged = beaten && owedBefore > 0 && held.RaidersKilled > held.TotalLivesLost
                    ? blood.Avenge(faction, "beating off their raid on " + (LastRaidSettlement.name ?? "the town") + ", where " + held.RaidersKilled + " of them fell,", now)
                    : null;
                parms.location = new Letters.EventLocation(LastRaidSettlement.tile);
                string after = (renown == null ? "" : " " + renown) + (avenged == null ? "" : " " + avenged);
                SendLetter(LastRaidSettlement, faction, strategy, pawns.Count, LastRaidOutcome, parms.location, null, why, null, after);
            }

            // Neither path taken means the target has no settlement and no map hook — a bare
            // CivilizationTarget, which is a test pose rather than a state a running game reaches (Game's own
            // SyncCivilizationTargetIfDue attaches the player's settlements every storyteller interval). There
            // is genuinely nothing there to raid, so the squad is handed back through LastRaidPawns as before.
            parms.faction = faction;
            LastRaidFaction = faction;
            LastRaidStrategy = strategy;
            LastRaidPawns = pawns;
            return true;
        }

        /// <summary>
        /// RimWorld's raid sends a ThreatBig letter naming the attackers and their tactic. The player is told on
        /// both paths, as <see cref="IncidentWorker_ManhunterPack"/> does: on a watched map as the squad arrives,
        /// and elsewhere with how it ended. Both end with <paramref name="why"/>, <see cref="RaidCause"/>'s account of
        /// why they came and why this many. The wording is SimWorld's own.
        /// </summary>
        private static void SendLetter(SimWorld.World.Settlement? settlement, Faction faction, RaidStrategyDef strategy,
            int raiders, SettlementRaidOutcome? outcome, Letters.EventLocation location, IReadOnlyList<Pawn>? present,
            string why, PendingWarParty? warned = null, string after = "")
        {
            string where = string.IsNullOrEmpty(settlement?.name) ? "a settlement" : settlement!.name;
            string squad = OutlawWording.Squad(faction, raiders);
            string from = OutlawWording.From(faction);
            string text;
            if (outcome == null && warned != null)
            {
                // The band the watch reported is here: the true count now, against the scouts' estimate.
                text = $"The war party seen coming from the {RaidForewarning.SideName(warned.side)} is here: {squad.ToLowerInvariant()}{from} has come for {where}"
                    + (warned.toldSize != raiders ? $" (the scouts said about {warned.toldSize})." : ".");
                if (strategy.Worker.ChosenByOdds) text += " " + strategy.description;
            }
            else if (outcome == null)
            {
                text = $"{squad}{from} has come for {where}. {strategy.description}";
            }
            else
            {
                string ending = outcome.Value.Repelled ? "The settlement held." : "They broke in.";
                text = Letters.Letter.LatePrefix + $"{squad.ToLowerInvariant()}{from} fell on {where}. "
                    + $"{ending} Dead: {outcome.Value.TotalLivesLost} of the settlement, {outcome.Value.RaidersKilled} of the raiders."
                    + after;
            }

            // The why goes last, on its own line: what happened first, then what brought it on.
            if (!string.IsNullOrEmpty(why)) text += "\n\n" + why;

            Letters.Letter? letter = Find.LetterStack?.ReceiveLetter("Raid: " + where, text, LetterDefOf.ThreatBig, LoadIdsOf(present));
            if (letter != null)
            {
                letter.location = location;
                letter.reportedLate = outcome != null;
                letter.subjectDefName = faction.def?.defName;
                letter.headline = Headline(raiders, faction);
                letter.cause = string.IsNullOrEmpty(why) ? null : why;
            }
        }

        /// <summary>A raid letter in a line: "7 raiders from the Ashfell", "A lone raider from the Ashfell". The
        /// count is the true one; the scouts' guess stays in the text.</summary>
        internal static string Headline(int raiders, Faction faction)
        {
            string squad = raiders == 1 ? "A lone raider" : $"{raiders} raiders";
            return string.IsNullOrEmpty(faction.name) ? squad : squad + " from " + faction.name;
        }

        /// <summary>The civilization's settlement at <paramref name="tile"/>, or null if none stands there now.</summary>
        private static SimWorld.World.Settlement? SettlementAt(CivilizationTarget civ, int tile)
        {
            IReadOnlyList<SimWorld.World.Settlement> all = civ.Settlements;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].tile == tile) return all[i];
            }
            return null;
        }

        /// <summary>The letter's look targets (RimWorld: the raid letter's <c>LookTargets</c> are the raiders),
        /// so the view can say where each one is now, not only where they came in. Null when nobody is on a map
        /// to point at — an unwatched raid was settled in the abstract.</summary>
        internal static List<string>? LoadIdsOf(IReadOnlyList<Pawn>? present)
        {
            if (present == null) return null;
            var ids = new List<string>(present.Count);
            for (int i = 0; i < present.Count; i++)
            {
                if (present[i].Spawned) ids.Add(present[i].GetUniqueLoadID());
            }
            return ids;
        }

        /// <summary>
        /// Who is raiding. A caller that already named one (a test, a forced incident, a quest) gets exactly
        /// that faction — RimWorld's <c>TryResolveRaidFaction</c> only picks when <c>parms.faction</c> is
        /// null, and pinning one is a deliberate override of selection, not a request to re-run it.
        /// <para/>
        /// Otherwise the choice is <see cref="FactionManager.RandomEnemyFaction"/>'s, narrowed to factions
        /// whose own <see cref="FactionDef.earliestRaidDays"/> says they have started raiding
        /// (<see cref="FactionRaidRules.CanRaidYet"/>). That filter runs <i>before</i> the
        /// <see cref="FactionDef.raidCommonality"/> weight roll, as RimWorld's does, so a civilization too
        /// young to be raided by anyone yet has no eligible raider at all and
        /// <see cref="CanFireNowSub"/> refuses the incident rather than the worker generating a squad with
        /// nobody behind it.
        /// <para/>
        /// The same validator asks whether the faction can reach the civilization at all
        /// (<see cref="RaidReach.CanRaid"/>, backlog 15): a people with no boat for the sea between, or a march
        /// longer than its war parties make, is not a raider of this civilization, however hostile.
        /// <para/>
        /// A people <see cref="Sworn"/> not to raid is left out of <see cref="CanFireNowSub"/>'s check, so when every
        /// raider in reach is sworn no raid is due at all. The worker itself draws with the sworn included
        /// (<paramref name="includeSworn"/>) and keeps a sworn pick at home, so a truce with one neighbour of
        /// several takes that neighbour's share of the raids away instead of handing it to the others.
        /// </summary>
        private static Faction? ResolveFaction(IncidentParms parms, bool includeSworn = false) =>
            parms.faction ?? Find.FactionManager.RandomEnemyFaction(
                validator: f => FactionRaidRules.CanRaidYet(f) && RaidReach.CanRaid(f, parms.target) && (includeSworn || !Sworn(f)));

        /// <summary>
        /// Whether <paramref name="faction"/> has bound itself not to raid the player's civilization: a truce bought
        /// with tribute (<see cref="Faction.InTruceWith"/>, backlog 68) or a non-aggression pact. Before this a pact
        /// stopped a war being declared and nothing else, so a hostile people that had sworn not to attack still
        /// raided on the storyteller's schedule. A forced raid names its faction and is not asked.
        /// </summary>
        public static bool Sworn(Faction faction)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            Faction? player = Find.FactionManager.OfPlayer;
            if (player == null || ReferenceEquals(player, faction)) return false;
            return faction.InTruceWith(player) || faction.HasNonAggressionPactWith(player) || player.HasNonAggressionPactWith(faction);
        }

        /// <summary>Uniformly among the tactics <paramref name="faction"/>'s tech level allows, weighted by <see cref="RaidStrategyDef.selectionWeight"/>; falls back to <see cref="RaidStrategyDefOf.ImmediateAttack"/> if content somehow leaves nothing usable.</summary>
        private static RaidStrategyDef ChooseStrategy(Faction faction)
        {
            List<RaidStrategyDef> usable = DefDatabase<RaidStrategyDef>.AllDefsListForReading
                .Where(s => !s.Worker.ChosenByOdds && s.Worker.CanUseWith(faction))
                .ToList();
            if (usable.Count == 0) return RaidStrategyDefOf.ImmediateAttack;
            return GenCollection.TryRandomElementByWeight((IReadOnlyList<RaidStrategyDef>)usable, s => s.selectionWeight, Rand.Current, out RaidStrategyDef picked)
                ? picked
                : usable[0];
        }

        /// <summary>
        /// The map this raid physically arrives on, or null when it must resolve abstractly.
        ///
        /// <para/>A settlement's interior counts only while the god is watching that settlement — see the
        /// class doc. With no settlement at all (a target posed by hand), the bare
        /// <see cref="CivilizationTarget.Map"/> hook is still honoured through
        /// <see cref="CivilizationTarget.MapFor"/>, which is the one caller it has ever had.
        /// </summary>
        private static Map.Map? ArrivalMapFor(CivilizationTarget? civ, SimWorld.World.Settlement? settlement)
        {
            if (civ == null) return null;
            if (settlement == null) return civ.MapFor(null);
            return IsWatched(settlement) ? civ.MapFor(settlement) : null;
        }

        /// <summary>
        /// Whether the god currently has this settlement open. Asked of the god layer rather than answered
        /// here, through the same <see cref="Find"/> service locator <c>Pawns.FamilyManager</c> already uses
        /// to reach the Director layer from outside it, so "which settlement is being watched" keeps having
        /// exactly one definition (<c>God.AttentionManager</c>'s own class doc) instead of a second one that
        /// drifts.
        /// </summary>
        private static bool IsWatched(SimWorld.World.Settlement settlement) =>
            Find.God.Attention.FocusedTile == settlement.tile;

        /// <summary>
        /// RimWorld's <c>PawnsArrivalModeWorker_EdgeWalkIn.Arrive</c>: one entry cell for the group, then
        /// <c>CellFinder.RandomClosewalkCellNear(spawnCenter, map, 8)</c> per pawn. The port previously
        /// computed the edge cell once and spawned the whole squad on that single cell — a bug, not a
        /// simplification: a raid arrived as one stack of pawns standing inside each other.
        /// </summary>
        private static Letters.EventLocation Arrive(IReadOnlyList<Pawn> pawns, Faction faction, Map.Map map,
            SimWorld.World.Settlement? settlement, RandomStream rand, int side, RaidStrategyDef strategy, out SimWorld.AI.Group.Lord lord)
        {
            IntVec3 entry = FindEntryCell(map, faction, settlement, rand, side);
            // Where the god view marks it: the entry cell, and where each raider came in.
            Letters.EventLocation location = Letters.EventLocation.On(map, entry);
            for (int i = 0; i < pawns.Count; i++)
            {
                IntVec3 at = RandomClosewalkCellNear(entry, map, ClosewalkRadius, rand);
                GenSpawn.Spawn(pawns[i], at, map);
                location.AddAffected(at);
            }

            // The line this class's own doc used to describe as somebody else's problem ("walking the squad
            // from there to the colony is AI's, not this module's") — and for two batches nobody owned it, so
            // a raid landed on the edge of a 200x200 interior 103 cells from the nearest citizen, outside
            // every acquire radius on either side, and stood there. RimWorld's own call at this site
            // (RaidStrategyWorker.MakeLords): the squad becomes one Lord running LordJob_AssaultColony, whose
            // first toil hands every member the assault duty — and which, unlike the bare duty this used to
            // hand out, remembers how many it came with, so it can break and run (SimWorld.AI.Group.Lord).
            // The strategy makes the lord job (RaidStrategyWorker.MakeLordJob): an assault, or the raid shape the odds
            // picked (RaidShapes). This port's Siege strategy still runs as an assault.
            lord = SimWorld.AI.Group.LordMaker.MakeNewLord(faction, strategy.Worker.MakeLordJob(faction, map, settlement), map, pawns);
            return location;
        }

        /// <summary>
        /// A standable cell within <paramref name="radius"/> of <paramref name="root"/> (RimWorld:
        /// <c>Verse.CellFinder.RandomClosewalkCellNear</c>), falling back to <paramref name="root"/> after
        /// <see cref="ClosewalkTries"/> misses. Like RimWorld's, the cell must be reachable from the root, so
        /// no raider is scattered across a river or into a sealed pocket the rest of the squad cannot reach.
        /// </summary>
        private static IntVec3 RandomClosewalkCellNear(IntVec3 root, Map.Map map, int radius, RandomStream rand)
        {
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            int inRadius = GenRadial.NumCellsInRadius(radius);
            for (int i = 0; i < ClosewalkTries; i++)
            {
                IntVec3 candidate = root + pattern[rand.Range(0, inRadius)];
                if (!GenGrid.InBounds(candidate, map) || !GenGrid.Standable(candidate, map)) continue;
                if (GenGrid.Standable(root, map) && !map.reachability.CanReachCells(root, candidate)) continue;
                return candidate;
            }
            return root;
        }

        /// <summary>RimWorld's <c>RCellFinder.TryFindRandomPawnEntryCell</c> tries this many edge cells.
        /// Recalled, not sourced; the behaviour is pinned by a test rather than the number.</summary>
        private const int EntryTries = 200;

        /// <summary>
        /// The squad's entry cell (RimWorld: <c>RCellFinder.TryFindRandomPawnEntryCell</c>): a standable edge
        /// cell under open sky from which the people being raided can be walked to. The port used to take any
        /// edge cell at all, and when that cell was water or rock every raider was spawned onto it, stood in a
        /// region-less cell, could reach nothing, and re-ran its whole think tree every tick until it froze to
        /// death: a 60-day run went from ten minutes to over an hour on the seeds where that happened.
        /// <para/>
        /// <b>Open sky</b> (backlog 62): RimWorld's finder also refuses a roofed cell, so a war band never
        /// materialises inside a cave mouth or under an overhanging mountain at the map edge. A band walks in
        /// across open ground; it does not appear out of the rock.
        /// <para/>
        /// Falls back, in order, to an open-sky standable edge cell that reaches nobody (an enclosed town still
        /// gets raided), a roofed standable one, and only then any edge cell.
        /// </summary>
        private static IntVec3 FindEntryCell(Map.Map map, Faction faction, SimWorld.World.Settlement? settlement, RandomStream rand, int side)
        {
            IntVec3? target = RaidTarget(map, faction, settlement);
            IntVec3? openSky = null;
            IntVec3? roofed = null;
            for (int i = 0; i < EntryTries; i++)
            {
                // A band seen coming from one side comes in on that side (RaidForewarning): the first half of the tries
                // keep to it, and only then is any edge taken, so a sealed edge still lets the raid in.
                IntVec3 c = side >= 0 && i < EntryTries / 2 ? EdgeCell(map, side, rand) : RandomEdgeCell(map, rand);
                if (!GenGrid.Standable(c, map)) continue;
                if (GenGrid.Roofed(c, map))
                {
                    roofed ??= c;
                    continue;
                }
                if (target == null || map.reachability.CanReachCells(c, target.Value)) return c;
                openSky ??= c;
            }
            return openSky ?? roofed ?? RandomEdgeCell(map, rand);
        }

        /// <summary>
        /// Where the raid is going: the people of the settlement it came for (backlog 62). It used to be the
        /// first humanlike on the map not of the raiding faction, which could be a passing trader, a visitor or
        /// a prisoner standing somewhere the town is not, so the entry cell was chosen to reach the wrong
        /// person. Now it is the citizen of the raided settlement nearest the middle of where its people are:
        /// a raid comes for the town, and the town is where most of it stands. Draw-free, so it moves no roll.
        /// <para/>
        /// With no settlement named (a hand-posed target), the town is whoever on the map is hostile to the
        /// raiders, and only failing that anybody not of their faction. Null on a map with nobody to raid.
        /// </summary>
        internal static IntVec3? RaidTarget(Map.Map map, Faction faction, SimWorld.World.Settlement? settlement)
        {
            var people = new List<Pawn>();
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            if (settlement != null)
            {
                IReadOnlyList<Pawn> citizens = settlement.Citizens;
                for (int i = 0; i < citizens.Count; i++)
                {
                    Pawn p = citizens[i];
                    if (p != null && !p.Dead && p.Spawned && p.Map == map && p.RaceProps.Humanlike) people.Add(p);
                }
            }
            if (people.Count == 0)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    Pawn p = all[i];
                    if (p.RaceProps.Humanlike && !p.Dead && p.Faction != faction && p.Faction != null
                        && p.Faction.HostileTo(faction)) people.Add(p);
                }
            }
            if (people.Count == 0)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    Pawn p = all[i];
                    if (p.RaceProps.Humanlike && !p.Dead && p.Faction != faction) people.Add(p);
                }
            }
            if (people.Count == 0) return null;

            long sx = 0, sz = 0;
            for (int i = 0; i < people.Count; i++)
            {
                sx += people[i].Position.x;
                sz += people[i].Position.z;
            }
            int cx = (int)(sx / people.Count), cz = (int)(sz / people.Count);
            Pawn best = people[0];
            long bestD = long.MaxValue;
            for (int i = 0; i < people.Count; i++)
            {
                long dx = people[i].Position.x - cx, dz = people[i].Position.z - cz;
                long d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = people[i]; }
            }
            return best.Position;
        }

        /// <summary>A random cell on one of the four map edges (RimWorld's usual raid entry point) — the
        /// group's entry point, which <see cref="Arrive"/> then scatters around.</summary>
        private static IntVec3 RandomEdgeCell(Map.Map map, RandomStream rand) => EdgeCell(map, rand.Range(0, 4), rand);

        /// <summary>A random cell on edge <paramref name="side"/>: 0 west, 1 east, 2 south, 3 north.</summary>
        private static IntVec3 EdgeCell(Map.Map map, int side, RandomStream rand)
        {
            switch (side)
            {
                case 0: return new IntVec3(0, rand.Range(0, map.Size.z));
                case 1: return new IntVec3(map.Size.x - 1, rand.Range(0, map.Size.z));
                case 2: return new IntVec3(rand.Range(0, map.Size.x), 0);
                default: return new IntVec3(rand.Range(0, map.Size.x), map.Size.z - 1);
            }
        }
    }
}
