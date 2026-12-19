using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Factions
{
    /// <summary>
    /// An alliance binds both ways (backlog 83, decisions blueprint C5).
    ///
    /// <para/><b>What was wrong.</b> An <c>Alliance</c> treaty (<c>Treaties.xml</c>) was free and permanent: better
    /// prices and a pact never to fight, and nothing owed for them. A builder stand-in signed eleven on day ten and
    /// never paid anything for any of them (Dec 11 playtest, F2). A promise that costs nothing to make is not a
    /// decision.
    ///
    /// <para/><b>The history it follows.</b> Every real alliance bound its members to help each other. The Delian
    /// League's members owed ships, or silver in their place (the <i>phoros</i>), for the common war, and a member
    /// that stopped paying was treated as a rebel (Naxos, about 470 BC). A feudal vassal owed forty days of service a
    /// year, or scutage instead from the twelfth century. An ally who did not come when called lost the alliance and
    /// his good name with it: allies were called for a campaign season, not every week. So:
    /// <list type="bullet">
    /// <item><b>The call</b> (<see cref="CallTick"/>). An ally at war with a people that can reach it calls on us:
    /// a raiding band camped within its reach (every ally is at war with the permanent raiders from the world's
    /// founding, and those bands raid our neighbours as they raid us), or a people that went to war with it. A newly
    /// declared war calls quickly (<see cref="DailyChanceDeclaredWar"/>); a band's raids at the pace of a campaign
    /// season (<see cref="DailyChanceRaiders"/>). Each ally calls at most once a year (<see cref="PerAllyIntervalTicks"/>),
    /// never in its first season (<see cref="GraceAfterSigningTicks"/>), and all allies together at most once a season
    /// (<see cref="AnyIntervalTicks"/>). No call in the closed raiding season (<see cref="RaidingSeason"/>), while the
    /// town is burying the dead of a sacking (<see cref="RaidAftermath.InRespite"/>), or with raiders on the road to
    /// it: a league did not ask a member under attack to send its men away. Only an alliance calls; the lesser
    /// pacts promise nothing of the kind.</item>
    /// <item><b>Send fighters.</b> A levy of about one able fighter in five (<see cref="LevyShare"/>, the select
    /// fyrd's one man from five hides), at most <see cref="MaxLevy"/>, the best first, from the seat, for the march to
    /// the ally's nearest town and back and <see cref="ServiceDays"/> in the field (forty days a year of a 365-day
    /// year is about a week of this game's sixty). They take food for the march; the ally feeds them in the field.
    /// They are away, suspended, as a war party is (<see cref="StrikeParty"/>): not working, not defending the town
    /// if it is raided meanwhile. Halfway through the service they meet the ally's foe, on a seeded roll a hard fight
    /// or a skirmish (<see cref="HardFightChance"/>); some may die, more come home wounded. The ally thanks us
    /// (<see cref="GoodwillForFighters"/>) and owes us help: the next time a raid costs us lives, it sends silver to
    /// rebuild (<see cref="AidOwedTicks"/>).</item>
    /// <item><b>Pay in their place.</b> The value of that service in silver or goods out of the treasury
    /// (<see cref="SilverPerFighterDay"/>, at least <see cref="LieuShareOfPayable"/> of what the treasury could hand
    /// over, paid as a tribute is, <see cref="TributeBurden.TryHandOver"/>). The alliance holds, the ally is
    /// satisfied (<see cref="GoodwillForPayment"/>), and owes nothing.</item>
    /// <item><b>Refuse, or say nothing</b> until the call lapses (<see cref="OfferTicks"/>). Faith is broken: the
    /// alliance ends (<see cref="Treaty.endTick"/>), with its better prices; the ally holds it against us
    /// (<see cref="GoodwillForRefusal"/>); our other allies (<see cref="GoodwillOtherAllies"/>) and every other people
    /// that is not our enemy (<see cref="GoodwillOthers"/>) hear of it; and for a year nobody will sign an alliance
    /// with a people that broke the last one (<see cref="FaithlessRefusal"/>).</item>
    /// </list>
    /// What is offered is only what is possible: no fighters when nobody is fit to fight, the ally is beyond our
    /// march, or a pact with its foe forbids fighting them; no payment when the treasury cannot cover it. Refusing is
    /// always possible, and the letter names what every answer costs.
    ///
    /// <para/><b>Across the eras.</b> In the first ages the calls come from the reaver bands every people fights, our
    /// fighters march a few days at most, and the price in lieu is a few baskets and hides; by the medieval age a
    /// levy or scutage; from the industrial age the bands are mostly gone, calls come from declared wars, our reach
    /// is the whole map, and the payment, held to a share of the treasury, grows with the town. A run that allies
    /// widely now carries the alliances on its back, and the choice between sending people and sending silver
    /// changes with what the town has more of.
    ///
    /// <para/>Every number here is this port's own (RimWorld has no alliance obligations); tests pin the behaviour,
    /// not the literals.
    /// </summary>
    public sealed class AllianceObligation : IExposable
    {
        // ---- the pace of calls ----

        /// <summary>Each ally calls at most once a year: a campaign season.</summary>
        public const int PerAllyIntervalTicks = GenDate.TicksPerYear;

        /// <summary>All allies together call at most once a season.</summary>
        public const int AnyIntervalTicks = GenDate.TicksPerQuadrum;

        /// <summary>A new alliance is not called on in its first season.</summary>
        public const int GraceAfterSigningTicks = GenDate.TicksPerQuadrum;

        /// <summary>Once an ally could call over a raiding band, the chance a day that it does: about once in ten days.</summary>
        public const float DailyChanceRaiders = 0.1f;

        /// <summary>Once a war has been declared on an ally, the chance a day that it calls: within a few days, the muster.</summary>
        public const float DailyChanceDeclaredWar = 0.4f;

        /// <summary>How long the call waits for an answer; silence after that is a refusal.</summary>
        public const int OfferTicks = 3 * GenDate.TicksPerDay;

        // ---- what is asked ----

        /// <summary>The share of the town's able fighters the ally asks for: the select fyrd's one man from five hides.</summary>
        public const float LevyShare = 0.2f;

        /// <summary>The most fighters one call asks for.</summary>
        public const int MaxLevy = 12;

        /// <summary>Days of service in the field, beside the march: a vassal's forty days a year, scaled to a 60-day year.</summary>
        public const float ServiceDays = 7f;

        /// <summary>Silver's worth one fighter's day away is reckoned at, for the payment in place of the fighters.</summary>
        public const float SilverPerFighterDay = 6f;

        /// <summary>The payment in lieu is never less than this share of what the treasury could hand over: the Delian
        /// assessment was set by what a city could bear, so a rich town is not let off with a pittance.</summary>
        public const float LieuShareOfPayable = 0.05f;

        // ---- the service ----

        /// <summary>The chance the contingent meets the foe in a hard fight rather than a skirmish.</summary>
        public const float HardFightChance = 0.5f;

        /// <summary>The chance each fighter dies in a hard fight.</summary>
        public const float DeathChanceHardFight = 0.12f;

        /// <summary>The chance each fighter dies in a skirmish.</summary>
        public const float DeathChanceSkirmish = 0.03f;

        /// <summary>A contingent that marched unfed fights worse: each fighter's chance of dying is raised by up to this share.</summary>
        public const float UnfedDeathFactor = 0.5f;

        // ---- what each answer earns or costs ----

        public const int GoodwillForFighters = 15;
        public const int GoodwillForPayment = 5;
        public const int GoodwillForRefusal = -40;
        public const int GoodwillOtherAllies = -15;
        public const int GoodwillOthers = -5;

        /// <summary>How long nobody will sign an alliance with a people that broke faith with an ally.</summary>
        public const int FaithlessTicks = GenDate.TicksPerYear;

        /// <summary>How long an ally remembers that it owes us help for fighters we sent.</summary>
        public const int AidOwedTicks = GenDate.TicksPerYear;

        private List<AllyCall> calls = new List<AllyCall>();
        private List<AllyContingent> away = new List<AllyContingent>();
        private List<AllyStanding> standings = new List<AllyStanding>();
        private int lastAnyCallTick = -1;
        private int brokenFaithTick = -1;
        private string brokenFaithWith = "";
        private int seenRaidDeaths = -1;

        /// <summary>Calls waiting for an answer.</summary>
        public IReadOnlyList<AllyCall> OpenCalls => calls;

        /// <summary>Contingents away serving an ally.</summary>
        public IReadOnlyList<AllyContingent> Away => away;

        /// <summary>When the player's people last broke faith with an ally, or -1.</summary>
        public int BrokenFaithTick => brokenFaithTick;

        public int CallsIssued { get; private set; }

        public AllyStanding? StandingWith(Faction ally)
        {
            for (int i = 0; i < standings.Count; i++)
            {
                if (ReferenceEquals(standings[i].ally, ally)) return standings[i];
            }
            return null;
        }

        private AllyStanding StandingFor(Faction ally)
        {
            AllyStanding? s = StandingWith(ally);
            if (s != null) return s;
            s = new AllyStanding { ally = ally };
            standings.Add(s);
            return s;
        }

        public AllyCall? CallByLetter(string letterID)
        {
            if (string.IsNullOrEmpty(letterID)) return null;
            for (int i = 0; i < calls.Count; i++)
            {
                if (calls[i].letterID == letterID) return calls[i];
            }
            return null;
        }

        // ---- who is an ally ----

        /// <summary>Whether <paramref name="player"/> and <paramref name="other"/> hold an alliance now.</summary>
        public static bool Allied(Faction player, Faction other)
        {
            if (player == null || other == null || ReferenceEquals(player, other)) return false;
            TreatyDef? alliance = AllianceDefOf.Alliance;
            return alliance != null && player.HasActiveTreaty(other, d => ReferenceEquals(d, alliance));
        }

        /// <summary>The tick the alliance in force between the two began (renewals do not restart it), or null.</summary>
        public static int? AlliedSince(Faction player, Faction other)
        {
            FactionRelation? rel = player.RelationWith(other, allowNull: true);
            if (rel == null) return null;
            int now = Find.TickManager.TicksGame;
            int? since = null;
            for (int i = 0; i < rel.treaties.Count; i++)
            {
                Treaty t = rel.treaties[i];
                if (!ReferenceEquals(t.def, AllianceDefOf.Alliance) || !t.IsActive(now)) continue;
                if (since == null || t.startTick < since.Value) since = t.startTick;
            }
            return since;
        }

        /// <summary>
        /// The people <paramref name="ally"/> needs help against now, or null: at war with it and hostile, not ours,
        /// not beaten, able to reach one of the ally's towns, and past its own first days of raiding. A people that
        /// declared war on the ally comes before a raiding band; then the nearer; then by id.
        /// </summary>
        public static Faction? FoeOf(Faction ally, Faction player, out bool declaredWar)
        {
            declaredWar = false;
            if (ally == null || player == null) return null;
            CoreWorld? world = Find.World;
            List<CoreSettlement> allyTowns = world == null
                ? new List<CoreSettlement>()
                : world.Settlements.Where(s => ReferenceEquals(s.faction, ally) && s.TotalPopulation > 0).ToList();

            Faction? best = null;
            bool bestDeclared = false;
            float bestDays = float.PositiveInfinity;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (ReferenceEquals(f, ally) || ReferenceEquals(f, player) || f.defeated || f.def.hidden || f.def.isPlayer) continue;
                if (!f.WarWith(ally) || !f.HostileTo(ally)) continue;
                if (!FactionRaidRules.CanRaidYet(f)) continue;
                if (!RaidReach.ReachesAny(f, allyTowns)) continue;

                bool declared = !f.IsPermanentEnemy && DiplomacyActions.WarStartTick(f, ally) != null;
                float days = NearestDays(f, allyTowns);
                bool better = best == null
                    || (declared && !bestDeclared)
                    || (declared == bestDeclared && (days < bestDays
                        || (days == bestDays && string.CompareOrdinal(f.loadID, best.loadID) < 0)));
                if (!better) continue;
                best = f;
                bestDeclared = declared;
                bestDays = days;
            }
            declaredWar = bestDeclared;
            return best;
        }

        private static float NearestDays(Faction f, List<CoreSettlement> towns)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < towns.Count; i++)
            {
                if (RaidReach.TryTravelDays(f, towns[i].tile, out float d) && d < best) best = d;
            }
            return best;
        }

        // ---- the tick ----

        /// <summary>Called once per storyteller interval (<see cref="Storyteller.MakeIncidentsForInterval"/>).</summary>
        public void CallTick(int now, CivilizationTarget civ)
        {
            if (civ == null) throw new ArgumentNullException(nameof(civ));
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return;

            ResolveOpenCalls(now, player);
            TickContingents(now);
            SendReliefAfterRaids(now, civ, player);
            TryCall(now, civ, player);
        }

        private void ResolveOpenCalls(int now, Faction player)
        {
            for (int i = calls.Count - 1; i >= 0; i--)
            {
                AllyCall call = calls[i];
                Faction? ally = call.ally;
                if (ally == null || ally.defeated || !Allied(player, ally))
                {
                    Lapse(call, ally == null ? null : ally.name + " no longer asks for our help.");
                    continue;
                }
                Faction? foe = call.foe;
                if (foe == null || foe.defeated || !foe.WarWith(ally))
                {
                    Lapse(call, ally.name + "'s war with " + (foe?.name ?? "its enemy")
                        + " is over before we answered, and the call lapses. The alliance stands.");
                    continue;
                }
                if (now >= call.deadlineTick) Answer(call, AllyCallAnswer.Refuse, silence: true);
            }
        }

        private void Lapse(AllyCall call, string? why)
        {
            calls.Remove(call);
            RemoveLetter(call);
            if (why != null) Find.LetterStack?.ReceiveLetter("Call lapsed: " + (call.ally?.name ?? "an ally"), why, LetterDefOf.NeutralEvent);
        }

        private static void RemoveLetter(AllyCall call)
        {
            LetterStack? stack = Find.LetterStack;
            Letter? letter = stack?.FindByID(call.letterID);
            if (letter != null) stack!.RemoveLetter(letter);
        }

        private void TryCall(int now, CivilizationTarget civ, Faction player)
        {
            if (calls.Count > 0) return;
            if (lastAnyCallTick >= 0 && now - lastAnyCallTick < AnyIntervalTicks) return;
            if (!DifficultyUtility.AllowsBigThreats) return;
            if (civ.Seat == null || RaidingSeason.InLull(civ)) return;
            Storyteller? st = Find.Storyteller;
            if (st != null && (st.raidAftermath.InRespite(now) || st.raidAftermath.Forewarning.AnyOnTheRoad(now))) return;

            Faction? caller = null;
            Faction? callerFoe = null;
            bool callerDeclared = false;
            List<Faction> factions = Find.FactionManager!.AllFactionsListForReading
                .OrderBy(f => f.loadID, StringComparer.Ordinal).ToList();
            for (int i = 0; i < factions.Count; i++)
            {
                Faction ally = factions[i];
                if (ally.defeated || !Allied(player, ally)) continue;
                int? since = AlliedSince(player, ally);
                if (since == null || now - since.Value < GraceAfterSigningTicks) continue;
                AllyStanding? standing = StandingWith(ally);
                if (standing != null && standing.lastCallTick >= 0 && now - standing.lastCallTick < PerAllyIntervalTicks) continue;
                Faction? foe = FoeOf(ally, player, out bool declared);
                if (foe == null) continue;
                if (caller != null && (callerDeclared || !declared)) continue;
                caller = ally;
                callerFoe = foe;
                callerDeclared = declared;
            }
            if (caller == null || callerFoe == null) return;

            float daily = callerDeclared ? DailyChanceDeclaredWar : DailyChanceRaiders;
            if (!Rand.Current.Chance(daily * Storyteller.IncidentCycleLengthTicks / GenDate.TicksPerDay)) return;
            Issue(caller, callerFoe, callerDeclared, civ);
        }

        // ---- the call ----

        /// <summary>
        /// Makes <paramref name="ally"/>'s call to arms against <paramref name="foe"/> now: fixes its terms, sends the
        /// choice letter and holds the call open. Null when there is no seat to call on. Public so a test (or a quest)
        /// can raise the call without waiting on the roll; every gate on <em>whether</em> to call is
        /// <see cref="CallTick"/>'s.
        /// </summary>
        public AllyCall? Issue(Faction ally, Faction foe, bool declaredWar, CivilizationTarget civ)
        {
            if (ally == null) throw new ArgumentNullException(nameof(ally));
            if (foe == null) throw new ArgumentNullException(nameof(foe));
            if (civ == null) throw new ArgumentNullException(nameof(civ));
            Faction? player = Find.FactionManager?.OfPlayer;
            CoreSettlement? seat = civ.Seat;
            if (player == null || seat == null) return null;
            int now = Find.TickManager.TicksGame;

            int able = PunitiveStrike.AbleFighters(seat).Count;
            int fighters = Math.Max(1, Math.Min(MaxLevy, (int)Math.Round(able * LevyShare, MidpointRounding.AwayFromZero)));
            CoreSettlement? allyTown = NearestTown(ally, seat, player, out float march);

            var call = new AllyCall
            {
                ally = ally,
                foe = foe,
                declaredWar = declaredWar,
                issuedTick = now,
                deadlineTick = now + OfferTicks,
                fighters = fighters,
                marchDays = march,
                serviceDays = ServiceDays,
                allyTownName = allyTown?.name ?? "",
            };
            float payable = TributeBurden.PayableValue(seat);
            call.lieuValue = Math.Max(1, (int)Math.Round(Math.Max(fighters * call.DaysAway * SilverPerFighterDay, payable * LieuShareOfPayable), MidpointRounding.AwayFromZero));

            string? noFighters = FightersRefusal(call, seat, player);
            string? noPayment = PaymentRefusal(call, seat);
            if (noFighters == null) call.answers.Add(AllyCallAnswer.SendFighters);
            if (noPayment == null) call.answers.Add(AllyCallAnswer.PayInLieu);
            call.answers.Add(AllyCallAnswer.Refuse);

            var letter = new ChoiceLetter
            {
                def = AllianceDefOf.AllyCall,
                label = "Call to arms: " + ally.name,
                text = OfferText(call, player, noFighters, noPayment, seat),
            };
            for (int i = 0; i < call.answers.Count; i++)
            {
                int index = i;
                letter.choices.Add(new LetterChoice(ChoiceLabel(call, call.answers[i]),
                    () => AnswerFromLetter(letter.letterID, index), LetterChoiceKind.AllyCall));
            }
            letter.SetTimeout(OfferTicks, null);
            Find.LetterStack.ReceiveLetter(letter);
            call.letterID = letter.letterID;

            calls.Add(call);
            StandingFor(ally).lastCallTick = now;
            lastAnyCallTick = now;
            CallsIssued++;
            Find.Storyteller?.RecordChronicle("Call to arms: " + ally.name + " calls on us to fight " + foe.name + ".");
            return call;
        }

        /// <summary>The ally's town nearest our seat by our own road and sea, and the days of march to it. With no town
        /// placed, or no world grid to measure on, <see cref="PunitiveStrike.UnmeasuredMarchDays"/>; infinite when no
        /// route exists.</summary>
        private static CoreSettlement? NearestTown(Faction ally, CoreSettlement seat, Faction player, out float days)
        {
            days = PunitiveStrike.UnmeasuredMarchDays;
            CoreWorld? world = Find.World;
            if (world == null) return null;
            CoreSettlement? best = null;
            float bestDays = float.PositiveInfinity;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (!ReferenceEquals(s.faction, ally) || s.TotalPopulation <= 0) continue;
                if (!RaidReach.TryTravelDaysBetween(seat.tile, s.tile, RaidReach.SeaReachOf(player), out float d))
                {
                    return s; // no grid to measure on: any town, the unmeasured march
                }
                if (best == null || d < bestDays || (d == bestDays && s.tile < best.tile))
                {
                    best = s;
                    bestDays = d;
                }
            }
            if (best != null) days = bestDays;
            return best;
        }

        private static string? FightersRefusal(AllyCall call, CoreSettlement seat, Faction player)
        {
            if (call.foe != null && player.HasNonAggressionPactWith(call.foe))
            {
                return "our pact with " + call.foe.name + " forbids sending fighters against them";
            }
            if (float.IsInfinity(call.marchDays))
            {
                return "there is no road or sea lane our people can take to " + (call.ally?.name ?? "them");
            }
            float reach = RaidReach.MaxTravelDays(player);
            if (call.marchDays > reach)
            {
                return (call.allyTownName.Length > 0 ? call.allyTownName : call.ally?.name ?? "they") + " is "
                    + PunitiveStrike.Days(call.marchDays) + " days' march away, and our fighters march " + PunitiveStrike.Days(reach) + " at most";
            }
            if (PunitiveStrike.AbleFighters(seat).Count == 0)
            {
                return seat.name + " has nobody fit to fight";
            }
            return null;
        }

        private static string? PaymentRefusal(AllyCall call, CoreSettlement seat)
        {
            float payable = TributeBurden.PayableValue(seat);
            if (payable < call.lieuValue)
            {
                return "our stores hold only " + Num((int)payable) + " silver's worth that could be sent";
            }
            return null;
        }

        private static string ChoiceLabel(AllyCall call, AllyCallAnswer answer) => answer switch
        {
            AllyCallAnswer.SendFighters => "Send " + Fighters(call.fighters),
            AllyCallAnswer.PayInLieu => "Pay " + Num(call.lieuValue) + " silver's worth instead",
            _ => "Refuse the call",
        };

        private static string OfferText(AllyCall call, Faction player, string? noFighters, string? noPayment, CoreSettlement seat)
        {
            Faction ally = call.ally!;
            Faction foe = call.foe!;
            var sb = new StringBuilder();
            sb.Append(ally.name).Append(", our ally, ");
            sb.Append(call.declaredWar
                ? "is at war with " + foe.name
                : "is beset by " + foe.name + ", raiders who can reach its towns");
            sb.Append(", and calls on us to keep the alliance. An alliance binds both ways.\n\n");

            string where = call.allyTownName.Length > 0 ? call.allyTownName : ally.name;
            sb.Append("Send fighters: ");
            if (noFighters == null)
            {
                sb.Append(Fighters(call.fighters)).Append(", our best, march to ").Append(where)
                    .Append(" (about ").Append(PunitiveStrike.Days(call.marchDays)).Append(call.marchDays == 1f ? " day" : " days")
                    .Append(" each way) and serve about ").Append(PunitiveStrike.Days(call.serviceDays))
                    .Append(" days: about ").Append(PunitiveStrike.Days(call.DaysAway)).Append(" days away in all, with food for the march from our stores. ")
                    .Append("They will not work or defend the town while they are gone, and some may not come home. ")
                    .Append(ally.name).Append(" will think better of us (+").Append(GoodwillForFighters)
                    .Append(" goodwill) and will owe us help when raiders next cost us lives.\n\n");
            }
            else
            {
                sb.Append("not possible: ").Append(noFighters).Append(".\n\n");
            }

            sb.Append("Pay in their place: ");
            if (noPayment == null)
            {
                // What would go, as the stores stand (backlog 130): coin, or the goods by name, before the answer.
                TributeHandOver plan = TributeBurden.Plan(seat, call.lieuValue);
                string what = plan.Covered
                    ? " (as they stand now, " + plan.Description
                      + (plan.OverpaidForWantOfSmaller ? ", worth " + Num(plan.Total) + ": nothing smaller is in store" : "") + ")"
                    : "";
                sb.Append(Num(call.lieuValue)).Append(" silver's worth from our stores").Append(what).Append(". The alliance holds, and ")
                    .Append(ally.name).Append(" is satisfied (+").Append(GoodwillForPayment).Append(" goodwill) but owes us nothing.\n\n");
            }
            else
            {
                sb.Append("not possible: ").Append(noPayment).Append(", and they ask ").Append(Num(call.lieuValue)).Append(".\n\n");
            }

            sb.Append("Refuse: the alliance ends, and its better prices with it. ").Append(ally.name).Append(" holds it against us (")
                .Append(GoodwillForRefusal).Append(" goodwill), our other allies (").Append(GoodwillOtherAllies)
                .Append(") and every other people that is not our enemy (").Append(GoodwillOthers)
                .Append(") hear of it, and nobody will sign an alliance with us for a year.\n\n");
            sb.Append("If we send no answer within ").Append(OfferTicks / GenDate.TicksPerDay)
                .Append(" days, ").Append(ally.name).Append(" takes our silence as a refusal.");
            return sb.ToString();
        }

        // ---- answers ----

        /// <summary>What the letter's choice at <paramref name="index"/> does: the answer it stands for, on the call it
        /// carries. The action a loaded letter's choice is rebuilt to (<see cref="LetterChoiceKind.AllyCall"/>).</summary>
        public static void AnswerFromLetter(string letterID, int index)
        {
            AllianceObligation? self = Find.Storyteller?.allyCalls;
            AllyCall? call = self?.CallByLetter(letterID);
            if (self == null || call == null || index < 0 || index >= call.answers.Count) return;
            self.Answer(call, call.answers[index]);
        }

        /// <summary>Why the letter's choice at <paramref name="index"/> cannot be carried out now, or null when it
        /// can: <c>GodCommands.ResolveLetterChoice</c> asks before it runs the choice, so it never reports an answer
        /// that did nothing.</summary>
        public static string? LetterAnswerRefusal(string letterID, int index)
        {
            AllyCall? call = Find.Storyteller?.allyCalls.CallByLetter(letterID);
            if (call == null) return "the call it answers is no longer open";
            if (index < 0 || index >= call.answers.Count) return "the call has no such answer";
            return AnswerRefusal(call, call.answers[index]);
        }

        /// <summary>Why <paramref name="answer"/> cannot be given to <paramref name="call"/> now, or null. Only the
        /// impossible: nobody fit to send, a treasury that cannot cover the payment.</summary>
        public static string? AnswerRefusal(AllyCall call, AllyCallAnswer answer)
        {
            if (call == null) throw new ArgumentNullException(nameof(call));
            if (answer == AllyCallAnswer.Refuse) return null;
            Faction? player = Find.FactionManager?.OfPlayer;
            CoreSettlement? seat = Seat();
            if (player == null || seat == null) return "we hold no town to answer from";
            return answer == AllyCallAnswer.SendFighters ? FightersRefusal(call, seat, player) : PaymentRefusal(call, seat);
        }

        /// <summary>Gives <paramref name="answer"/> to <paramref name="call"/>. False, with nothing changed, when
        /// <see cref="AnswerRefusal"/> refuses it. <paramref name="silence"/> marks a refusal by letting the call lapse.</summary>
        public bool Answer(AllyCall call, AllyCallAnswer answer, bool silence = false)
        {
            if (call == null) throw new ArgumentNullException(nameof(call));
            if (!calls.Contains(call)) return false;
            if (AnswerRefusal(call, answer) != null) return false;
            CoreSettlement? seat = Seat();
            Faction? player = Find.FactionManager?.OfPlayer;

            switch (answer)
            {
                case AllyCallAnswer.SendFighters:
                    if (seat == null || player == null || !Muster(call, seat, player)) return false;
                    break;
                case AllyCallAnswer.PayInLieu:
                    if (seat == null || player == null || !Pay(call, seat, player)) return false;
                    break;
                default:
                    if (player == null) return false;
                    BreakFaith(call, player, silence);
                    break;
            }
            calls.Remove(call);
            RemoveLetter(call);
            return true;
        }

        private static CoreSettlement? Seat()
        {
            IReadOnlyList<IIncidentTarget>? targets = Find.Storyteller?.AllIncidentTargets;
            if (targets == null) return null;
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i] is CivilizationTarget c && c.Seat != null) return c.Seat;
            }
            return null;
        }

        private bool Muster(AllyCall call, CoreSettlement seat, Faction player)
        {
            List<Pawn> able = PunitiveStrike.AbleFighters(seat);
            int n = Math.Min(call.fighters, able.Count);
            if (n <= 0) return false;
            int now = Find.TickManager.TicksGame;

            var members = new List<Pawn>(n);
            for (int i = 0; i < n; i++)
            {
                LeaveTown(able[i]);
                members.Add(able[i]);
            }
            float wanted = n * PunitiveStrike.NutritionPerHeadPerDay * call.marchDays * 2f;
            float carried = TakeProvisions(seat, wanted);

            int marchTicks = Math.Max(1, (int)Math.Ceiling(call.marchDays * GenDate.TicksPerDay));
            int serviceTicks = Math.Max(1, (int)Math.Ceiling(call.serviceDays * GenDate.TicksPerDay));
            away.Add(new AllyContingent
            {
                ally = call.ally,
                foe = call.foe,
                homeTile = seat.tile,
                homeName = seat.name,
                allyTownName = call.allyTownName,
                members = members,
                sent = n,
                departTick = now,
                fightTick = now + marchTicks + serviceTicks / 2,
                returnTick = now + marchTicks * 2 + serviceTicks,
                provisioned = wanted <= 0f ? 1f : Math.Min(1f, carried / wanted),
                serviceValue = (int)Math.Round((float)call.lieuValue * n / Math.Max(1, call.fighters), MidpointRounding.AwayFromZero),
            });
            Find.Storyteller?.RecordChronicle("Alliance: " + Fighters(n) + " marched from " + seat.name + " to help "
                + call.ally!.name + " against " + call.foe!.name + ".");
            return true;
        }

        private bool Pay(AllyCall call, CoreSettlement seat, Faction player)
        {
            TributeHandOver paid = TributeBurden.TryHandOver(seat, call.lieuValue);
            if (paid.Total <= 0) return false;
            Faction ally = call.ally!;
            string foeName = call.foe?.name ?? "its enemy";
            ally.TryAffectGoodwillWith(player, GoodwillForPayment, canSendMessage: false, canSendHostilityLetter: false, reason: "paid in place of fighters");
            StandingFor(ally).callsPaid++;
            Find.Storyteller?.RecordChronicle("Alliance: we paid " + ally.name + " " + Num(paid.Total)
                + " silver's worth in place of fighters against " + foeName + ".");
            Find.LetterStack?.ReceiveLetter("Paid our share: " + ally.name,
                "We sent " + ally.name + " " + paid.Description + " (" + Num(paid.Total) + " silver's worth) in place of fighters for its war with "
                + foeName + ". The alliance holds, and " + ally.name + " is satisfied.",
                LetterDefOf.NeutralEvent);
            return true;
        }

        private void BreakFaith(AllyCall call, Faction player, bool silence)
        {
            Faction ally = call.ally!;
            string foeName = call.foe?.name ?? "its enemy";
            int now = Find.TickManager.TicksGame;
            EndAlliance(player, ally, now);

            int before = ally.GoodwillWith(player);
            ally.TryAffectGoodwillWith(player, GoodwillForRefusal, canSendMessage: false, canSendHostilityLetter: false,
                reason: silence ? "left their call to arms unanswered" : "refused their call to arms");
            int lost = before - ally.GoodwillWith(player);

            foreach (Faction f in Find.FactionManager!.AllFactionsListForReading)
            {
                if (ReferenceEquals(f, ally) || ReferenceEquals(f, player) || f.defeated || f.IsPermanentEnemy) continue;
                if (f.HostileTo(player) || f.WarWith(player)) continue;
                int change = Allied(player, f) ? GoodwillOtherAllies : GoodwillOthers;
                f.TryAffectGoodwillWith(player, change, canSendMessage: false, canSendHostilityLetter: false, reason: "heard we broke faith with an ally");
            }

            AllyStanding standing = StandingFor(ally);
            standing.aidOwed = 0;
            standing.aidOwedUntilTick = -1;
            brokenFaithTick = now;
            brokenFaithWith = ally.name;

            Find.Storyteller?.RecordChronicle("Alliance broken: we " + (silence ? "left unanswered" : "refused") + " "
                + ally.name + "'s call to arms against " + foeName + ".");
            Find.LetterStack?.ReceiveLetter("Alliance broken: " + ally.name,
                (silence ? "We sent no answer to " + ally.name + "'s call to arms against " + foeName + ", and it takes our silence as a refusal. "
                    : "We refused " + ally.name + "'s call to arms against " + foeName + ". ")
                + "The alliance is over, and its better prices with it. " + ally.name + " holds it against us ("
                + (lost > 0 ? "-" + Num(lost) : "0") + " goodwill), and word of a faithless ally travels: every other people that is not our enemy "
                + "trusts us less, and nobody will sign an alliance with us for a year.",
                LetterDefOf.NegativeEvent);
        }

        /// <summary>Ends every alliance in force between the two at <paramref name="now"/>, on both sides. The
        /// record stays as the relation's history (<see cref="FactionRelation.treaties"/>).</summary>
        public static void EndAlliance(Faction player, Faction ally, int now)
        {
            EndOn(player.RelationWith(ally, allowNull: true), now);
            EndOn(ally.RelationWith(player, allowNull: true), now);
        }

        private static void EndOn(FactionRelation? rel, int now)
        {
            if (rel == null) return;
            for (int i = 0; i < rel.treaties.Count; i++)
            {
                Treaty t = rel.treaties[i];
                if (ReferenceEquals(t.def, AllianceDefOf.Alliance) && t.IsActive(now)) t.endTick = now;
            }
        }

        // ---- the contingent away ----

        private void TickContingents(int now)
        {
            for (int i = away.Count - 1; i >= 0; i--)
            {
                AllyContingent c = away[i];
                if (!c.fought && now >= c.fightTick) Fight(c);
                if (now >= c.returnTick)
                {
                    away.RemoveAt(i);
                    ComeHome(c, now);
                }
            }
        }

        private static void Fight(AllyContingent c)
        {
            c.fought = true;
            List<Pawn> living = c.members.Where(p => p != null && !p.Dead).ToList();
            if (living.Count == 0) return;

            // Its own stream, seeded from the contingent's own facts, as a strike's fight is: the same fight however
            // the rest of the world drew in between, and nothing else's next draw moved.
            var rand = new RandomStream(MurmurHash.Combine(c.homeTile, c.departTick, c.sent));
            c.hardFight = rand.Chance(HardFightChance);
            float chance = (c.hardFight ? DeathChanceHardFight : DeathChanceSkirmish)
                * (1f + UnfedDeathFactor * (1f - Math.Max(0f, Math.Min(1f, c.provisioned))));

            var byId = new Dictionary<int, Pawn>();
            CoreSettlement? home = HomeTown(c);
            if (home != null)
            {
                IReadOnlyList<Pawn> roster = home.Citizens;
                for (int i = 0; i < roster.Count; i++)
                {
                    if (roster[i] != null && !roster[i].Dead) byId[roster[i].thingIDNumber] = roster[i];
                }
            }

            string allyName = c.ally?.name ?? "our ally";
            string foeName = c.foe?.name ?? "its enemy";
            using (DeathReason.During("fighting beside " + allyName + " against " + foeName))
            {
                for (int i = 0; i < living.Count; i++)
                {
                    if (!rand.Chance(chance)) continue;
                    Pawn victim = living[i];
                    victim.Suspended = false;
                    c.deadNames.Add(victim.Label);
                    Find.FamilyManager.HandleDeath(victim, DeathCause.Injury, byId);
                    c.ourDead++;
                }
            }
            home?.SyncCitizenSpawns();

            List<Pawn> survivors = living.Where(p => !p.Dead).ToList();
            c.wounded = WoundSurvivors(survivors, Math.Min(survivors.Count, c.ourDead * PunitiveStrike.WoundedPerDeath), rand);

            if (c.ourDead > 0 && c.foe != null)
            {
                Find.Storyteller?.raidAftermath.Blood.CreditOurDead(c.foe, c.ourDead, c.deadNames, Find.TickManager.TicksGame);
            }
            Find.Storyteller?.RecordChronicle("Alliance: our " + Fighters(c.sent) + " fought beside " + allyName + " against " + foeName
                + (c.hardFight ? " in a hard fight" : " in skirmishes") + "; " + Num(c.ourDead) + " of ours dead.");
        }

        private void ComeHome(AllyContingent c, int now)
        {
            CoreSettlement? home = HomeTown(c) ?? FallBackTown(c);
            List<Pawn> survivors = c.members.Where(p => p != null && !p.Dead).ToList();
            for (int i = 0; i < survivors.Count; i++)
            {
                Pawn p = survivors[i];
                p.Suspended = false;
                if (home != null && !home.Citizens.Contains(p)) home.AddCitizen(p, SimWorld.World.Arrival.CameHome);
            }
            home?.SyncCitizenSpawns();

            Faction? player = Find.FactionManager?.OfPlayer;
            Faction? ally = c.ally;
            bool stillAllied = player != null && ally != null && !ally.defeated && Allied(player, ally);
            if (stillAllied)
            {
                ally!.TryAffectGoodwillWith(player!, GoodwillForFighters, canSendMessage: false, canSendHostilityLetter: false, reason: "answered their call to arms");
                AllyStanding standing = StandingFor(ally);
                standing.callsAnswered++;
                standing.aidOwed += c.serviceValue;
                standing.aidOwedUntilTick = now + AidOwedTicks;
            }

            string allyName = ally?.name ?? "our ally";
            var sb = new StringBuilder();
            sb.Append("The ").Append(Fighters(c.sent)).Append(" we sent to help ").Append(allyName).Append(" against ")
                .Append(c.foe?.name ?? "its enemy").Append(c.hardFight ? " met them in a hard fight. " : " saw only skirmishes. ");
            if (c.ourDead > 0)
            {
                sb.Append(Names(c.deadNames)).Append(" fell. ");
            }
            sb.Append(survivors.Count == 0
                ? "None of them came home."
                : Num(survivors.Count) + " came home to " + (home?.name ?? c.homeName) + (c.wounded > 0 ? ", " + Num(c.wounded) + " of them wounded." : "."));
            if (stillAllied)
            {
                sb.Append(' ').Append(allyName).Append(" thanks us, and owes us help the next time raiders cost us lives.");
            }
            Find.LetterStack?.ReceiveLetter("Home from the war: " + allyName, sb.ToString(),
                c.ourDead > 0 ? LetterDefOf.NegativeEvent : LetterDefOf.PositiveEvent);
        }

        private static CoreSettlement? HomeTown(AllyContingent c)
        {
            CoreWorld? world = Find.World;
            Faction? player = Find.FactionManager?.OfPlayer;
            if (world == null || player == null) return null;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (s.tile == c.homeTile && ReferenceEquals(s.faction, player)) return s;
            }
            return null;
        }

        /// <summary>The town fell while they were away: they go to our nearest other town, or with none left, scatter.</summary>
        private static CoreSettlement? FallBackTown(AllyContingent c)
        {
            CoreWorld? world = Find.World;
            Faction? player = Find.FactionManager?.OfPlayer;
            if (world == null || player == null) return null;
            CoreSettlement? best = null;
            float bestDays = float.MaxValue;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (!ReferenceEquals(s.faction, player)) continue;
                float d = world.grid != null ? world.grid.ApproxDistanceInTiles(c.homeTile, s.tile) : 0f;
                if (best == null || d < bestDays)
                {
                    best = s;
                    bestDays = d;
                }
            }
            return best;
        }

        // ---- the ally's help in turn ----

        private void SendReliefAfterRaids(int now, CivilizationTarget civ, Faction player)
        {
            DeathLedger? deaths = Find.Storyteller?.deaths;
            if (deaths == null) return;
            int raidDeaths = deaths.AttributedTo(IncidentDefOf.RaidEnemy?.defName);
            if (seenRaidDeaths < 0 || raidDeaths < seenRaidDeaths)
            {
                seenRaidDeaths = raidDeaths;
                return;
            }
            if (raidDeaths == seenRaidDeaths) return;
            int lost = raidDeaths - seenRaidDeaths;
            seenRaidDeaths = raidDeaths;

            CoreSettlement? seat = civ.Seat;
            ThingDef? silver = EconomyThingDefOf.Silver;
            if (seat == null || silver == null) return;

            AllyStanding? owing = null;
            for (int i = 0; i < standings.Count; i++)
            {
                AllyStanding s = standings[i];
                if (s.aidOwed <= 0) continue;
                if (s.aidOwedUntilTick < now || s.ally == null || s.ally.defeated || !Allied(player, s.ally))
                {
                    s.aidOwed = 0;
                    continue;
                }
                if (owing == null || s.aidOwed > owing.aidOwed) owing = s;
            }
            if (owing == null) return;

            int amount = owing.aidOwed;
            seat.AddStore(silver, amount);
            owing.aidOwed = 0;
            owing.aidOwedUntilTick = -1;
            string allyName = owing.ally!.name;
            Find.Storyteller?.RecordChronicle("Alliance: " + allyName + " sent " + Num(amount) + " silver after the raid.");
            Find.LetterStack?.ReceiveLetter("Help from " + allyName,
                allyName + " heard that raiders cost us " + Num(lost) + (lost == 1 ? " life" : " lives")
                + ", remembered the fighters we sent to its own war, and sent " + Num(amount) + " silver to " + seat.name
                + " to help bury the dead and mend the walls. The debt between us is paid.",
                LetterDefOf.PositiveEvent);
        }

        // ---- a faithless ally's name ----

        /// <summary>
        /// Why <paramref name="target"/> will not sign <paramref name="def"/> with <paramref name="proposer"/>: an
        /// alliance with a people that broke faith with its last ally within <see cref="FaithlessTicks"/>. Null
        /// otherwise. Read by <see cref="DiplomaticConsent.TreatyRefusal"/>.
        /// </summary>
        public static string? FaithlessRefusal(Faction proposer, Faction target, TreatyDef def)
        {
            if (proposer == null || target == null || def == null) return null;
            if (!proposer.def.isPlayer || !ReferenceEquals(def, AllianceDefOf.Alliance)) return null;
            AllianceObligation? self = Find.Storyteller?.allyCalls;
            if (self == null || self.brokenFaithTick < 0) return null;
            int now = Find.TickManager.TicksGame;
            int left = self.brokenFaithTick + FaithlessTicks - now;
            if (left <= 0) return null;
            int days = (int)Math.Ceiling(left / (double)GenDate.TicksPerDay);
            return target.name + " will not ally with a people that broke faith with " + self.brokenFaithWith
                + ". The memory fades in about " + days + (days == 1 ? " day." : " days.");
        }

        // ---- helpers ----

        private static void LeaveTown(Pawn p)
        {
            if (p.Spawned)
            {
                p.jobs?.EndCurrentJob(AI.JobCondition.InterruptForced, startNewJob: false);
                if (p.carryTracker?.CarriedThing != null) p.carryTracker.TryDropCarriedThing(p.Position, out _);
                p.Map?.reservationManager.ReleaseAllClaimedBy(p);
                p.DeSpawn();
            }
            p.Suspended = true;
        }

        private static float TakeProvisions(CoreSettlement town, float wanted)
        {
            float carried = 0f;
            int guard = 64;
            while (carried < wanted && guard-- > 0)
            {
                ThingDef? food = SettlementLarder.BestStoredFood(town);
                if (food?.ingestible == null || food.ingestible.nutrition <= 0f) break;
                int have = town.StoreCountOf(food);
                if (have <= 0) break;
                int units = Math.Min(have, (int)Math.Ceiling((wanted - carried) / food.ingestible.nutrition));
                if (units <= 0) break;
                town.AddStore(food, -units);
                carried += units * food.ingestible.nutrition;
            }
            return carried;
        }

        /// <summary>Gives <paramref name="count"/> survivors a field-dressed cut, through the health system's own damage
        /// and tend, as a strike's wounded get (<see cref="StrikeParty"/>).</summary>
        private static int WoundSurvivors(List<Pawn> survivors, int count, RandomStream rand)
        {
            var candidates = new List<Pawn>(survivors);
            int done = 0;
            while (done < count && candidates.Count > 0)
            {
                int index = rand.Range(0, candidates.Count);
                Pawn p = candidates[index];
                candidates.RemoveAt(index);
                BodyPartRecord? torso = p.RaceProps.body?.corePart;
                if (torso == null) continue;
                var cut = new DamageInfo(DamageDefOf.Cut, rand.Range(PunitiveStrike.WoundDamage), hitPart: torso);
                DamageResult hit;
                Rand.PushState(rand.Int);
                try
                {
                    hit = DamageDefOf.Cut.Worker.Apply(cut, p);
                }
                finally
                {
                    Rand.PopState();
                }
                if (p.Dead || hit.totalDamageDealt <= 0f) continue;
                TendUtility.DoTend(p, PunitiveStrike.FieldDressingQuality);
                done++;
            }
            return done;
        }

        private static string Names(List<string> names)
        {
            if (names.Count == 0) return "";
            if (names.Count == 1) return names[0];
            if (names.Count <= 4) return string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
            return string.Join(", ", names.Take(3)) + " and " + Num(names.Count - 3) + " others";
        }

        private static string Fighters(int n) => Num(n) + (n == 1 ? " fighter" : " fighters");

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        public void ExposeData()
        {
            List<AllyCall>? c = calls;
            Scribe_Collections.Look(ref c, "calls", LookMode.Deep);
            calls = c ?? new List<AllyCall>();
            List<AllyContingent>? a = away;
            Scribe_Collections.Look(ref a, "away", LookMode.Deep);
            away = a ?? new List<AllyContingent>();
            List<AllyStanding>? s = standings;
            Scribe_Collections.Look(ref s, "standings", LookMode.Deep);
            standings = s ?? new List<AllyStanding>();
            Scribe_Values.Look(ref lastAnyCallTick, "lastAnyCallTick", -1);
            Scribe_Values.Look(ref brokenFaithTick, "brokenFaithTick", -1);
            Scribe_Values.Look(ref brokenFaithWith, "brokenFaithWith", "");
            Scribe_Values.Look(ref seenRaidDeaths, "seenRaidDeaths", -1);
            int issued = CallsIssued;
            Scribe_Values.Look(ref issued, "callsIssued");
            CallsIssued = issued;
        }
    }
}
