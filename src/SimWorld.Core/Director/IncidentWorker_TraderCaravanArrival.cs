using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Director
{
    /// <summary>
    /// Real trader generation <b>and a real arrival</b> (RimWorld:
    /// <c>RimWorld.IncidentWorker_TraderCaravanArrival</c>), replacing <see cref="IncidentWorker_Placeholder"/>
    /// for <c>TraderCaravanArrival</c>. Picks a faction not hostile to (nor at war with) the player that actually has something
    /// to sell — <see cref="FactionDef.caravanTraderKinds"/> non-empty — then a <see cref="TraderKindDef"/>
    /// from that faction's list (<see cref="FactionDef.RandomTraderKind"/>, weighted by
    /// <see cref="TraderKindDef.commonality"/>), generates real stock for it through
    /// <see cref="TraderKindDef.GenerateStock"/>, and <b>lands it on a real settlement's tile for a real
    /// period</b> (<see cref="Economy.TraderArrival.Land"/>).
    ///
    /// <para/><b>What changed, and why it mattered.</b> This worker's previous doc named its own stopping
    /// point honestly: "actually walking a caravan onto the world map and opening a session at a specific
    /// settlement is Caravans/World's to build on top of this". Nothing built it, and the consequence was the
    /// exact shape <c>docs/design/player-first.md</c> §9 warns about — a finished mechanism with no caller.
    /// <see cref="Economy.SettlementTradeUtility.OpenSession"/> had none anywhere in <c>src/</c>: a caravan
    /// arrived, carrying priced goods, and there was no way to buy or sell any of it. The trader now goes
    /// somewhere and stays a while (<see cref="Economy.TraderCaravan"/>), which is what a session needs in
    /// order to be openable against anything.
    ///
    /// <para/><b>Where it lands.</b> <see cref="CivilizationTarget.ChooseTargetSettlement"/> — the mechanism
    /// this codebase already uses to decide where an incident that has to happen somewhere happens, weighted
    /// by population so a caravan is likelier to call at the capital than at a hamlet. No second, competing
    /// rule for the same question.
    ///
    /// <para/><b>What still only generates.</b> A firing against a target that is not a
    /// <see cref="CivilizationTarget"/>, or against one with no settlements, or with no world running, still
    /// succeeds and still produces a real priced trader on <see cref="LastTrader"/> — there is simply nowhere
    /// for it to stand, and <see cref="LastArrival"/> is null to say so. That is the state a bare test pose
    /// puts the director in, not one a running game reaches; a civilization with no settlements is not a
    /// civilization a caravan could visit. The incident is not failed for it, because failing would make the
    /// director retry an incident whose only problem is that there is no world yet.
    /// </summary>
    public sealed class IncidentWorker_TraderCaravanArrival : IncidentWorker
    {
        /// <summary>Test/inspection hook (mirrors <see cref="IncidentWorker_RaidEnemy.LastRaidFaction"/>'s own pattern): the faction the most recent successful firing generated a trader for.</summary>
        public Faction? LastTraderFaction { get; private set; }

        /// <summary>The trader kind the most recent successful firing picked.</summary>
        public TraderKindDef? LastTraderKind { get; private set; }

        /// <summary>The trader — with real, priced stock — the most recent successful firing generated. The
        /// same object as <see cref="LastArrival"/> whenever one actually landed, so a caller never has to
        /// reconcile two views of one trader.</summary>
        public ITrader? LastTrader { get; private set; }

        /// <summary>The caravan the most recent successful firing actually put on the map, or null when there
        /// was nowhere to put one — see the class doc's last paragraph.</summary>
        public TraderCaravan? LastArrival { get; private set; }

        protected override bool CanFireNowSub(IncidentParms parms) => CandidateFactions().Any();

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Faction? faction = ResolveFaction(parms);
            if (faction == null) return false;

            TraderKindDef? kind = faction.def.RandomTraderKind(Rand.Current);
            if (kind == null) return false;

            // Rolled once, whichever branch below takes it: the stock a caravan carries must not depend on
            // whether there happened to be somewhere for it to stand, or two identically-seeded games would
            // diverge on the first firing against a world that had not been built yet.
            // Capped at what the faction's own raiders could carry (FactionAdvancement.TechLevelOf), and its goods at
            // the age its people live in (FactionAdvancement.EraOf): no caravan sells arms or goods from an age its
            // people have not reached.
            List<(ThingDef def, int count)> stock = kind.GenerateStock(Rand.Current, FactionAdvancement.TechLevelOf(faction),
                FactionAdvancement.EraOf(faction));

            parms.faction = faction;
            LastTraderFaction = faction;
            LastTraderKind = kind;

            LastArrival = TryLand(parms, faction, kind, stock);
            if (LastArrival != null)
            {
                LastTrader = LastArrival;
                SendArrivalLetter(LastArrival, faction, kind);
            }
            else
            {
                var trader = new SettlementTrader(kind, faction);
                trader.goods.AddRange(stock);
                LastTrader = trader;
            }
            return true;
        }

        /// <summary>How many kinds of goods the arrival letter names.</summary>
        public const int GoodsNamed = 3;

        /// <summary>
        /// Tells the player a caravan has come: who, to which settlement, what it mainly carries (its three
        /// largest holdings by value), how much silver it has to buy with, and how long it stays. Trade is a
        /// lever with a deadline, so the letter goes out at once: the Dec 11 playtest had 139 caravans arrive
        /// in silence. Real-life analogue: fairs and market days were proclaimed, with what was for sale.
        /// </summary>
        private static void SendArrivalLetter(TraderCaravan caravan, Faction faction, TraderKindDef kind)
        {
            Settlement? host = Find.World?.worldObjects.OfType<Settlement>().FirstOrDefault(s => s.tile == caravan.tile);
            Find.LetterStack?.ReceiveLetter(
                "Caravan: " + (string.IsNullOrEmpty(faction.name) ? kind.LabelCap : faction.name),
                ArrivalText(caravan, faction, kind, host?.name),
                Letters.CalendarLetterDefOf.CaravanArrival);
        }

        /// <summary>The arrival letter's text; see <see cref="SendArrivalLetter"/>.</summary>
        public static string ArrivalText(TraderCaravan caravan, Faction faction, TraderKindDef kind, string? hostName)
        {
            string who = kind.label ?? kind.defName;
            string article = who.Length > 0 && "aeiouAEIOU".IndexOf(who[0]) >= 0 ? "An " : "A ";
            string from = string.IsNullOrEmpty(faction.name) ? "" : " from " + faction.name;
            string where = string.IsNullOrEmpty(hostName) ? "" : " to " + hostName;
            float days = caravan.TicksUntilDeparture / (float)GenDate.TicksPerDay;
            string stay = days.ToString(days < 10f ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture);

            int silver = 0;
            var goods = new List<(string label, float value)>();
            foreach ((ThingDef def, int count) in caravan.Goods)
            {
                if (def == EconomyThingDefOf.Silver) { silver += count; continue; }
                goods.Add((def.label ?? def.defName, TradeUtility.BaseMarketValue(def) * count));
            }
            List<string> top = goods.OrderByDescending(g => g.value).ThenBy(g => g.label, System.StringComparer.Ordinal)
                .Select(g => g.label).Distinct().Take(GoodsNamed).ToList();

            string text = article + who + from + " has come" + where + " and will stay about " + stay + (stay == "1" ? " day." : " days.");
            text += top.Count > 0 ? " It carries mostly " + Letters.SeasonDispatch.ListOf(top, GoodsNamed) + "," : " It carries little to sell,";
            text += silver > 0
                ? " and has " + silver.ToString(System.Globalization.CultureInfo.InvariantCulture) + " silver to buy from us."
                : " and no silver to buy anything from us.";
            return text;
        }

        /// <summary>Puts the caravan on the settlement the director picks, or returns null when this firing
        /// has no civilization with settlements behind it (see the class doc).</summary>
        private static TraderCaravan? TryLand(
            IncidentParms parms, Faction faction, TraderKindDef kind, List<(ThingDef def, int count)> stock)
        {
            if (!(parms.target is CivilizationTarget civilization)) return null;

            Settlement? host = civilization.ChooseTargetSettlement(Rand.Current);
            if (host == null) return null;

            return TraderArrival.Land(host, kind, faction, stock, Rand.Current);
        }

        /// <summary>
        /// One uniform draw over <see cref="CandidateFactions"/>, in which each faction appears as many times as
        /// its trust tier's <see cref="TradeTrustTierRow.ArrivalWeight"/> — so a trusted partner's caravans come
        /// more often (simWorld's own; RimWorld draws every eligible faction equally). While no candidate is
        /// trusted every weight is 1 and the list, and so the draw, is exactly RimWorld's uniform one.
        /// <para/>This shifts <i>whose</i> caravan arrives, not how many arrive: the arrival rate is the
        /// storyteller's, and a caravan drawn for a trusted faction is one not drawn for somebody else.
        /// </summary>
        private static Faction? ResolveFaction(IncidentParms parms)
        {
            if (parms.faction != null) return parms.faction;
            List<Faction> candidates = CandidateFactions().ToList();
            return candidates.Count == 0 ? null : Rand.Element((IReadOnlyList<Faction>)candidates);
        }

        /// <summary>Not hostile to the player and actually has a trader kind to arrive as (RimWorld's own <c>RandomNonHostileFaction</c> pick has no "and can trade" half — this port's own tightening, since a fired incident that immediately fails to produce a trader is worse than not firing at all). "Not hostile" is <see cref="TradeTrust.TierBetween"/>'s <see cref="TradeTrustTier.Hostile"/>, which is RimWorld's Hostile plus simWorld's own war state. Yields each faction once per <see cref="TradeTrustTierRow.ArrivalWeight"/> — see <see cref="ResolveFaction"/>.</summary>
        private static IEnumerable<Faction> CandidateFactions()
        {
            Faction? player = Find.FactionManager.OfPlayer;
            if (player == null) yield break;
            foreach (Faction f in Find.FactionManager.GetFactions())
            {
                if (ReferenceEquals(f, player)) continue;
                if (f.def.caravanTraderKinds == null || f.def.caravanTraderKinds.Count == 0) continue;
                int weight = TradeTrust.Row(TradeTrust.TierBetween(player, f)).ArrivalWeight;
                for (int i = 0; i < weight; i++) yield return f;
            }
        }
    }
}
