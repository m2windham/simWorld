using System;
using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.AI.Group;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>
    /// What a raid came for, chosen by the odds when the band reaches the edge of the town's map (backlog 82, tension
    /// blueprint C3; SimWorld's own, RimWorld picks a tactic but every one of its tactics is an attack on the colony).
    /// <para/>
    /// <b>Why.</b> Every raid on the Dec 11 runs had the same shape: 154 raid letters read "The raiders head straight
    /// for the civilization", every band walked into a town several times its size, and 141 of the 154 broke and ran
    /// the same day. Four raiders came against a town of twenty-one, two fell, the rest ran. Livestock was driven off
    /// zero times in eleven runs.
    /// <para/>
    /// <b>The real-world shape.</b> A small band did not storm a town five times its number. Raiders picked soft
    /// targets: border reivers and the Irish cattle raids came at night for the herd; Viking and steppe raiders fell on
    /// people working away from the walls; the chevauchées burned standing crops and stores. Only a band strong enough
    /// assaulted, and only an army sat down before a town.
    /// <para/>
    /// <b>The rule.</b> Weigh the band against the town's able defenders (<see cref="AbleDefenders"/>):
    /// <list type="bullet">
    /// <item>At <see cref="AssaultRatio"/> or more, the band is strong enough: it assaults, with the tactic it was
    /// raised for.</item>
    /// <item>Below <see cref="ReckonRatio"/>, it is plainly outnumbered and goes for a soft target the town offers
    /// (<see cref="RaidStrategyWorker_Shape.HasTarget"/>), drawn by <see cref="RaidStrategyDef.selectionWeight"/>.</item>
    /// <item>In between, a band might back itself: the chance it assaults rises from nothing at
    /// <see cref="ReckonRatio"/> to certainty at <see cref="AssaultRatio"/>. Bands misjudged the odds; that is how a
    /// small war band ended up dead under a town's walls.</item>
    /// <item>A town that offers no soft target (no herd, nobody's crops standing, no home area to be outside of) is
    /// assaulted whatever the odds, as before: the band came a long way.</item>
    /// </list>
    /// Draws: none when the band assaults outright or has one soft target only; otherwise one or two from the seeded
    /// stream, before the band is placed, which moves every draw after it. That is expected.
    /// </summary>
    public static class RaidShapes
    {
        /// <summary>A band this many times the town's able defenders, or more, assaults. Three to four: a band that
        /// nearly matches the town's fighting strength can hope to take it. SimWorld's own, pinned by tests.</summary>
        public const float AssaultRatio = 0.75f;

        /// <summary>Below this many times the town's able defenders, a band never assaults while there is a soft target.
        /// SimWorld's own, pinned by tests.</summary>
        public const float ReckonRatio = 0.5f;

        /// <summary>A herd of fewer head is not worth a night's raid.</summary>
        public const int MinHerd = 2;

        /// <summary>Fewer standing crop plants than this is a garden, not a harvest worth burning.</summary>
        public const int MinCropsToBurn = 8;

        /// <summary>
        /// The town's people who can stand against a raid now: grown, on their feet, on the town's own map. Children
        /// and the downed do not fight at range (<see cref="TurnOut"/>), and the band can see who is about.
        /// </summary>
        public static int AbleDefenders(CoreSettlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            int able = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (p == null || p.Dead || !p.Spawned || !ReferenceEquals(p.Map, map) || !p.RaceProps.Humanlike) continue;
                if (p.Downed || TurnOut.IsChild(p)) continue;
                able++;
            }
            return able;
        }

        /// <summary>
        /// The tactic the band runs on <paramref name="map"/>: <paramref name="raisedFor"/> (the assault tactic it was
        /// raised for) when it is strong enough or there is nothing soft to go for, otherwise a raid shape. See the
        /// class doc for the rule.
        /// </summary>
        public static RaidStrategyDef Choose(RaidStrategyDef raisedFor, Faction faction, IReadOnlyList<Pawn> band,
            CoreSettlement? settlement, Map.Map map, RandomStream rand)
        {
            if (raisedFor == null) throw new ArgumentNullException(nameof(raisedFor));
            if (settlement == null || map == null || band == null || band.Count == 0) return raisedFor;
            int defenders = AbleDefenders(settlement, map);
            if (defenders <= 0) return raisedFor;
            float ratio = band.Count / (float)defenders;
            if (ratio >= AssaultRatio) return raisedFor;

            List<RaidStrategyDef> soft = SoftTargets(faction, settlement, map);
            if (soft.Count == 0) return raisedFor;

            // Between the two ratios a band may back itself: the nearer the odds, the likelier.
            if (ratio >= ReckonRatio && rand.Value < (ratio - ReckonRatio) / (AssaultRatio - ReckonRatio)) return raisedFor;
            if (soft.Count == 1) return soft[0];
            return GenCollection.TryRandomElementByWeight((IReadOnlyList<RaidStrategyDef>)soft, s => s.selectionWeight, rand, out RaidStrategyDef picked)
                ? picked
                : soft[0];
        }

        /// <summary>The raid shapes this town offers a target for, in content order.</summary>
        public static List<RaidStrategyDef> SoftTargets(Faction faction, CoreSettlement settlement, Map.Map map)
        {
            var soft = new List<RaidStrategyDef>();
            IReadOnlyList<RaidStrategyDef> all = DefDatabase<RaidStrategyDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (!(all[i].Worker is RaidStrategyWorker_Shape shape)) continue;
                if (!shape.CanUseWith(faction)) continue;
                if (shape.HasTarget(faction, settlement, map)) soft.Add(all[i]);
            }
            return soft;
        }

        /// <summary>Whether <paramref name="thing"/> is a crop standing in one of the town's fields: a sown, harvestable
        /// plant in a growing zone.</summary>
        public static bool IsStandingCrop(Thing thing, Map.Map map) =>
            thing is Building.Plant plant && plant.Spawned && !plant.Destroyed
            && plant.def.plant?.harvestedThingDef != null
            && map.zoneManager.ZoneAt(plant.Position) is Building.Zone_Growing;

        /// <summary>The standing crops on <paramref name="map"/>; with <paramref name="unburntOnly"/>, those not yet alight.</summary>
        public static List<Building.Plant> StandingCrops(Map.Map map, bool unburntOnly = false)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var crops = new List<Building.Plant>();
            IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = 0; i < plants.Count; i++)
            {
                if (!IsStandingCrop(plants[i], map)) continue;
                if (unburntOnly && FireUtility.StaticFireIn(plants[i].Position, map) != null) continue;
                crops.Add((Building.Plant)plants[i]);
            }
            return crops;
        }

        /// <summary>How many crops stand on <paramref name="map"/>; see <see cref="StandingCrops"/>.</summary>
        public static int StandingCropCount(Map.Map map, bool unburntOnly = false) => StandingCrops(map, unburntOnly).Count;
    }

    /// <summary>
    /// A raid shape (<see cref="RaidShapes"/>): a tactic chosen by the odds on arrival rather than drawn up front, with
    /// a lord job of its own and a target the town must offer.
    /// </summary>
    public abstract class RaidStrategyWorker_Shape : RaidStrategyWorker
    {
        public override bool ChosenByOdds => true;

        /// <summary>Whether <paramref name="settlement"/>, on <paramref name="map"/>, offers what this shape comes for.</summary>
        public abstract bool HasTarget(Faction raiders, CoreSettlement settlement, Map.Map map);
    }

    /// <summary>Come by night for the herd and drive it off (<see cref="LordJob_CattleRaid"/>).</summary>
    public sealed class RaidStrategyWorker_CattleRaid : RaidStrategyWorker_Shape
    {
        public override bool HasTarget(Faction raiders, CoreSettlement settlement, Map.Map map) =>
            RaidSpoils.HerdWithinReach(map, settlement.faction, raiders).Count >= RaidShapes.MinHerd;

        public override LordJob MakeLordJob(Faction faction, Map.Map map, CoreSettlement? settlement) =>
            new LordJob_CattleRaid(faction, settlement?.faction);
    }

    /// <summary>Fall on whoever works away from the houses, then withdraw (<see cref="LordJob_Ambush"/>).</summary>
    public sealed class RaidStrategyWorker_Ambush : RaidStrategyWorker_Shape
    {
        /// <summary>A town that has built a home area has an outside to be caught in; its people go out to cut wood,
        /// forage, hunt and herd every day, so the band lies in wait for them.</summary>
        public override bool HasTarget(Faction raiders, CoreSettlement settlement, Map.Map map) =>
            map.areaManager.Home.TrueCount > 0;

        public override LordJob MakeLordJob(Faction faction, Map.Map map, CoreSettlement? settlement) =>
            new LordJob_Ambush(faction, settlement?.faction, map);
    }

    /// <summary>
    /// Torch the standing crops and run (<see cref="LordJob_BurnFields"/>).
    /// <para/>
    /// Never outlaws (<see cref="OutlawBand"/>). Burning a harvest is war: the chevauchées and the border reprisals
    /// burned crops to hurt an enemy people and its lord, and a raiding people with a quarrel does the same here.
    /// Brigands live off what they can carry away, and a burnt field gives them nothing to take, so an outlaw band
    /// outnumbered at the town goes for the herd or for anyone working out alone (<see cref="RaidStrategyWorker_CattleRaid"/>,
    /// <see cref="RaidStrategyWorker_Ambush"/>), or comes at the town when it offers neither.
    /// </summary>
    public sealed class RaidStrategyWorker_BurnFields : RaidStrategyWorker_Shape
    {
        public override bool CanUseWith(Faction faction) => base.CanUseWith(faction) && !OutlawBand.Is(faction);

        public override bool HasTarget(Faction raiders, CoreSettlement settlement, Map.Map map) =>
            RaidShapes.StandingCropCount(map, unburntOnly: true) >= RaidShapes.MinCropsToBurn;

        public override LordJob MakeLordJob(Faction faction, Map.Map map, CoreSettlement? settlement) =>
            new LordJob_BurnFields(faction, settlement?.faction, map);
    }
}
