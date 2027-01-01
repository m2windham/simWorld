using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Coin kept behind a strongroom's walls (buildings lane B5, <c>Plans_Money.xml</c>): the rule the raid and the
    /// night theft consult before they take the town's silver or gold.
    ///
    /// <para/><b>The rule</b> (Doug, Dec 31: coin kept in a counting house or bank is safe from raiders and night
    /// thieves until they break in). While a finished public building with a strongroom (<c>v</c> cells) stands with
    /// every wall and door whole, the town's coin (<see cref="IsCoin"/>) in the ledger is not taken by a raid
    /// (<c>Director.SettlementRaidResolver</c>'s loot) or by outlaws stealing by night (<c>Director.OutlawNightTheft</c>).
    /// Once a wall or door of it is down, broken in during a raid or burned before it, the coin is open to them until
    /// the builders mend it (<see cref="CivicWorksInitiative"/> plans a missing wall again each day). Only coin: the
    /// grain, goods and livestock are taken as before, because they were kept in barns and yards, not in the vault.
    ///
    /// <para/><b>Real-world reason.</b> A raiding band took what it could carry out of houses and barns in the time it
    /// had. The coin and plate that survived a sack were the ones behind stone and an iron door that the raiders had no
    /// time or tools to break: the treasuries of temples, the strongrooms of the Florentine banking houses, the vaults
    /// of the Victorian banks that made "safe as the Bank" a saying. A vault with a hole in its wall keeps nothing.
    ///
    /// <para/>Read from state the sim already keeps (the building record and the walls standing on the map), so it
    /// needs no saving and draws nothing from <c>Rand</c>. RimWorld has no such rule (recalled): its silver lies on a
    /// stockpile and raiders carry it off like anything else.
    /// </summary>
    public static class Strongroom
    {
        /// <summary>The family of the counting house and the bank.</summary>
        public const string MoneyFamily = "Money";

        /// <summary>The silver a town holds before it wants a counting house: more than almost any caravan carries to
        /// trade with (100 to 1,200 in <c>TraderKindDefs</c>), so the town is holding a merchant's fortune, and a raid's
        /// share of it (<c>RaidResolutionTuning.LootFraction</c>, 10 to 35 per cent) is a loss worth a building. The
        /// port's own figure, pinned by tests as a threshold, not tuned.</summary>
        public const int CoinWorthGuarding = 1000;

        /// <summary>Whether <paramref name="def"/> is coin or bullion a strongroom keeps: silver, the trade currency,
        /// and gold. Plate in the old sense (silver and gold vessels) has no def of its own; gold stands for it.</summary>
        public static bool IsCoin(ThingDef? def) =>
            def != null && (ReferenceEquals(def, EconomyThingDefOf.Silver) || def.defName == "Gold");

        /// <summary>Whether <paramref name="plan"/> holds a strongroom.</summary>
        public static bool HasStrongroom(BuildingPlanDef plan) => plan.Count(PlanPartKind.Strongroom) > 0;

        /// <summary>The finished building with a strongroom whose every wall and door stands whole in
        /// <paramref name="map"/>'s town, or null: none built, none finished, or every one broken into.</summary>
        public static PublicBuilding? Vault(Map.Map? map)
        {
            if (map == null) return null;
            IReadOnlyList<PublicBuilding> all = CivicWorksInitiative.On(map);
            for (int i = 0; i < all.Count; i++)
            {
                PublicBuilding b = all[i];
                if (!b.IsComplete || b.beingDemolished || !HasStrongroom(b.def)) continue;
                if (b.ShellStands(map)) return b;
            }
            return null;
        }

        /// <summary>Whether <paramref name="settlement"/>'s <paramref name="def"/> in its ledger is behind a strongroom's
        /// walls now, out of a raider's or a thief's reach (see the class doc).</summary>
        public static bool Protects(Settlement? settlement, ThingDef? def) =>
            settlement != null && IsCoin(def) && Vault(settlement.InteriorMap) != null;
    }

    /// <summary>
    /// Whether the town wants a counting house or a bank (buildings lane B5): once it holds coin worth guarding,
    /// <see cref="Strongroom.CoinWorthGuarding"/> silver in its store.
    ///
    /// <para/><b>Real-world reason.</b> The counting house was built by people who already had money to count: the
    /// money changers of the fairs, the merchant houses of Florence and Bruges that held other merchants' coin. A town
    /// whose purse is a few coins keeps them in a chest under a bed.
    /// </summary>
    public sealed class PlanWantWorker_Coin : PlanWantWorker
    {
        public override bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def) =>
            settlement.StoreCountOf(EconomyThingDefOf.Silver) >= Strongroom.CoinWorthGuarding;
    }
}
