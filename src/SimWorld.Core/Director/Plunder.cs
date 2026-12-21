using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// What a war party that burns a camp carries home (<see cref="StrikeParty"/>).
    ///
    /// <para/><b>What was missing.</b> A party that carried the fight burned the camp and came home with nothing. So a
    /// town at war with the very people who sold it copper and tin had no way to the metal its age asked for: on seed 99
    /// a militarist town that went to war with Red Tribe on day 30, whose caravans had brought it copper ore and tin,
    /// burned Red Tribe's camp twice and still sat in the Bronze age for six hundred days with "no caravan comes to
    /// sell it".
    ///
    /// <para/><b>The history it follows.</b> No war party ever burned a camp and left the goods in it. Booty was the
    /// point of half the wars of the Bronze and Iron ages: Egyptian and Assyrian lists of spoil count copper, tin and
    /// bronze vessels beside cattle and captives, and the Homeric raid ends with the bronze and the women shared out at
    /// the ships. A people that trades in ore keeps ore in its camps, so the spoil of its camp is the goods its own
    /// caravans carry (<see cref="FactionDef.caravanTraderKinds"/>), the most valuable first, because men on foot take
    /// what is worth carrying and leave the logs. How much is bounded twice: by what the camp held, which grows with how
    /// many people lived there (<see cref="HeldUnitsPerCampMember"/>), and by what the survivors can carry home on their
    /// backs over the march (<see cref="CarryUnitsPerFighter"/>). Silver takes no room and is taken up to what the camp
    /// held of it (<see cref="SilverPerCampMember"/>).
    ///
    /// <para/>Our own rule (translation): RimWorld's caravans loot a settlement they defeat on its own map, which this
    /// port does not fight off-screen. Every number here is this port's own, pinned by behaviour in tests (a burned camp
    /// of an ore-trading people yields ore, a beaten party yields nothing, fewer carriers bring home less), not by its
    /// value.
    /// </summary>
    public static class Plunder
    {
        /// <summary>Units of goods, silver aside, one fighter carries home besides his arms. A unit is about the bulk of
        /// a unit of ore or a log (<see cref="CaravanOreTrade"/>'s own reading); a man on foot carries about a tenth of
        /// what a pack train of the ore caravan's size does.</summary>
        public const int CarryUnitsPerFighter = 10;

        /// <summary>Units of goods, silver aside, a camp holds for each of its people before the fight: its people's own
        /// goods and the trade it keeps by it. A camp of ten holds about a third of an ore caravan's load.</summary>
        public const int HeldUnitsPerCampMember = 6;

        /// <summary>Silver a camp holds for each of its people.</summary>
        public const int SilverPerCampMember = 10;

        /// <summary>
        /// The spoil of a camp of <paramref name="campPeople"/> of <paramref name="band"/>'s people, carried home by
        /// <paramref name="carriers"/>: the goods its caravans trade (orbital kinds aside), drawn with
        /// <paramref name="rand"/>, the most valuable per unit first, until the camp's holdings or the carriers' backs
        /// are full. Silver comes on top. Empty when the people trade in nothing.
        /// </summary>
        public static List<(ThingDef Def, int Count)> Take(FactionDef? band, int campPeople, int carriers, RandomStream rand)
        {
            if (rand == null) throw new ArgumentNullException(nameof(rand));
            var spoil = new List<(ThingDef Def, int Count)>();
            if (band?.caravanTraderKinds == null || campPeople <= 0 || carriers <= 0) return spoil;

            var pool = new Dictionary<ThingDef, int>();
            foreach (TraderKindDef kind in band.caravanTraderKinds)
            {
                if (kind == null || kind.orbital || kind.stockGenerators == null) continue;
                foreach (StockGenerator gen in kind.stockGenerators)
                {
                    foreach ((ThingDef def, int count) in gen.Generate(rand))
                    {
                        if (def == null || count <= 0) continue;
                        pool[def] = pool.TryGetValue(def, out int had) ? had + count : count;
                    }
                }
            }

            ThingDef silver = EconomyThingDefOf.Silver;
            if (pool.TryGetValue(silver, out int silverHeld))
            {
                pool.Remove(silver);
                int coins = Math.Min(silverHeld, campPeople * SilverPerCampMember);
                if (coins > 0) spoil.Add((silver, coins));
            }

            int room = Math.Min(campPeople * HeldUnitsPerCampMember, carriers * CarryUnitsPerFighter);
            foreach (KeyValuePair<ThingDef, int> entry in pool
                .OrderByDescending(e => TradeUtility.BaseMarketValue(e.Key))
                .ThenBy(e => e.Key.defName, StringComparer.Ordinal))
            {
                if (room <= 0) break;
                int take = Math.Min(entry.Value, room);
                spoil.Add((entry.Key, take));
                room -= take;
            }
            return spoil;
        }

        /// <summary>Whether <paramref name="band"/>'s caravans (orbital kinds aside) ever carry <paramref name="thing"/>, so
        /// its camps hold some.</summary>
        public static bool Trades(FactionDef? band, ThingDef thing)
        {
            if (band?.caravanTraderKinds == null || thing == null) return false;
            foreach (TraderKindDef kind in band.caravanTraderKinds)
            {
                if (kind == null || kind.orbital || kind.stockGenerators == null) continue;
                foreach (StockGenerator gen in kind.stockGenerators)
                {
                    if (gen is StockGenerator_SingleDef single && single.thingDef == thing) return true;
                    if (gen is StockGenerator_MultiDef multi && multi.thingDefs != null
                        && multi.thingDefs.Any(e => e.def == thing && e.count.max > 0)) return true;
                }
            }
            return false;
        }

        /// <summary>The spoil in words, for a letter: "40 copper ore, 18 tin and 60 silver".</summary>
        public static string Describe(IReadOnlyList<(ThingDef Def, int Count)> spoil)
        {
            var parts = spoil.Where(s => s.Count > 0)
                .Select(s => s.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + (s.Def.label ?? s.Def.defName))
                .ToList();
            if (parts.Count == 0) return "";
            if (parts.Count == 1) return parts[0];
            return string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }
    }
}
