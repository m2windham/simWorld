using System.Collections.Generic;
using SimWorld.AI.Group;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// The tiers of the raid shapes' duties (<c>DutyDefs/Duties_RaidShapes.xml</c>, backlog 82). Each is the
    /// "go to what we came for" half of a duty; fighting is the tier above every duty, as for an assault
    /// (<see cref="CombatPostureUtility"/>), so a raider stalking a woodcutter still fights whoever comes at him.
    /// </summary>
    internal static class RaidShapeTargeting
    {
        /// <summary>The people whose town this raider's band came to, or null when it has no raid-shape lord.</summary>
        internal static SimWorld.Factions.Faction? TownOf(Pawn pawn) => (pawn.GetLord()?.LordJob as LordJob_RaidShape)?.Town;

        /// <summary>The nearest of <paramref name="candidates"/> this pawn can reach, looking at the few nearest only.</summary>
        internal static T? NearestReachable<T>(Pawn pawn, List<T> candidates) where T : Thing
        {
            if (candidates.Count == 0) return null;
            IntVec3 from = pawn.Position;
            candidates.Sort((a, b) =>
            {
                int byDistance = (a.Position - from).LengthHorizontalSquared.CompareTo((b.Position - from).LengthHorizontalSquared);
                return byDistance != 0 ? byDistance : a.thingIDNumber.CompareTo(b.thingIDNumber);
            });
            for (int i = 0; i < candidates.Count && i < MaxReachTests; i++)
            {
                if (Reachability.CanReach(pawn, candidates[i], PathEndMode.Touch)) return candidates[i];
            }
            return null;
        }

        /// <summary>How many of the nearest candidates are tested for reachability before the tier gives up for now.</summary>
        private const int MaxReachTests = 6;

        /// <summary>How long a march at a moving or burning target runs before the raider re-aims: a game hour, as for
        /// an assault's approach (<see cref="JobGiver_AIGotoNearestHostile.ApproachJobExpiryTicks"/>).</summary>
        internal const int ApproachExpiryTicks = JobGiver_AIGotoNearestHostile.ApproachJobExpiryTicks;
    }

    /// <summary>Wait where you stand, hidden (<see cref="JobDriver_RaidLurk"/>).</summary>
    public sealed class JobGiver_RaidLurk : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn) =>
            pawn.Map == null ? null : new Job(RaidShapeJobDefOf.RaidLurk) { expiryInterval = JobDriver_RaidLurk.LurkTicks };
    }

    /// <summary>Walk to the nearest beast of the town's herd, until among it (<see cref="LordJob_CattleRaid"/>).</summary>
    public sealed class JobGiver_GoToHerd : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            SimWorld.Factions.Faction? town = RaidShapeTargeting.TownOf(pawn);
            if (map == null || town == null) return null;
            List<Pawn> herd = Director.RaidSpoils.HerdWithinReach(map, town, pawn.Faction);
            Pawn? beast = RaidShapeTargeting.NearestReachable(pawn, herd);
            if (beast == null) return null;
            // Among the herd already: nothing to walk to; the tier below holds them there.
            if ((beast.Position - pawn.Position).LengthHorizontal <= LordJob_CattleRaid.AmongHerdCells) return null;
            return new Job(DutyJobDefOf.Goto, beast.Position) { expiryInterval = RaidShapeTargeting.ApproachExpiryTicks };
        }
    }

    /// <summary>
    /// Stalk the nearest of the town who is outside its home area, the part of the map the town has built on
    /// (<see cref="Building.AreaManager.Home"/>): the woodcutter, the forager, the herder (<see cref="LordJob_Ambush"/>).
    /// Close enough, the fight tier above takes over.
    /// </summary>
    public sealed class JobGiver_StalkStraggler : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            SimWorld.Factions.Faction? town = RaidShapeTargeting.TownOf(pawn);
            if (map == null || town == null) return null;
            var outside = new List<Pawn>();
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead || p.Downed || !p.RaceProps.Humanlike || !ReferenceEquals(p.Faction, town)) continue;
                if (map.areaManager.Home[p.Position]) continue;
                outside.Add(p);
            }
            Pawn? mark = RaidShapeTargeting.NearestReachable(pawn, outside);
            if (mark == null) return null;
            if ((mark.Position - pawn.Position).LengthHorizontal <= CombatPostureUtility.TargetAcquireRadiusFor(pawn)) return null;
            return new Job(DutyJobDefOf.Goto, mark.Position) { expiryInterval = RaidShapeTargeting.ApproachExpiryTicks };
        }
    }

    /// <summary>Walk to the nearest standing crop not yet alight and put a torch to it (<see cref="LordJob_BurnFields"/>).</summary>
    public sealed class JobGiver_TorchCrop : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) return null;
            List<Building.Plant> crops = Director.RaidShapes.StandingCrops(map, unburntOnly: true);
            Building.Plant? crop = RaidShapeTargeting.NearestReachable(pawn, crops);
            if (crop == null) return null;
            return new Job(RaidShapeJobDefOf.TorchCrop, crop) { expiryInterval = RaidShapeTargeting.ApproachExpiryTicks };
        }
    }

    /// <summary>Stand still a short while (RimWorld: <c>JobDriver_Wait</c>); re-issued while the duty lasts.</summary>
    public sealed class JobDriver_RaidLurk : JobDriver
    {
        /// <summary>A quarter of an hour: short enough that a band's next order reaches it soon after it is given.</summary>
        public const int LurkTicks = Sim.GenDate.TicksPerHour / 4;

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_General.Wait(LurkTicks);
        }
    }

    /// <summary>
    /// Walk up to a standing crop and set it alight through the ordinary fire code
    /// (<see cref="FireUtility.TryStartFireIn"/>), so it spreads, smokes and can be beaten out like any other fire.
    /// </summary>
    public sealed class JobDriver_TorchCrop : JobDriver
    {
        /// <summary>A torch thrown into dry stalks: a small fire, which the crop around it feeds. SimWorld's own.</summary>
        public const float TorchFireSize = 0.5f;

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Do(() =>
            {
                Thing? crop = job.GetTarget(TargetIndex.A).Thing;
                Map.Map? map = pawn.Map;
                if (crop == null || !crop.Spawned || map == null) return;
                if (FireUtility.TryStartFireIn(crop.Position, map, TorchFireSize))
                    (pawn.GetLord()?.LordJob as LordJob_BurnFields)?.Notify_Torched();
            });
        }
    }

    /// <summary>The raid shapes' jobs (<c>JobDefs/JobDefs_RaidShapes.xml</c>). Its own class (CLAUDE.md).</summary>
    [DefOf]
    public static class RaidShapeJobDefOf
    {
        public static JobDef RaidLurk = null!;

        public static JobDef TorchCrop = null!;
    }
}
