using System.Collections.Generic;
using SimWorld.Combat;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.MindState;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>The job a fire-setting frenzy runs on. Its own <c>[DefOf]</c> class in its own file, per CLAUDE.md.</summary>
    [DefOf]
    public static class ViolentBreakJobDefOf
    {
        /// <summary>Walk up to something built and set it alight (RimWorld: <c>JobDefOf.Ignite</c>).</summary>
        public static JobDef Ignite = null!;

        /// <summary>Lay into a neighbour with bare hands (RimWorld's social fight, without the other's consent).</summary>
        public static JobDef Brawl = null!;
    }

    /// <summary>
    /// A blood frenzy's attacks (RimWorld: <c>JobGiver_Berserk</c>): the nearest person standing, within
    /// <see cref="CombatAITuning.TargetAcquireRadius"/>, hit with whatever is to hand in melee. RimWorld's berserker
    /// never shoots, and nor does this one: the job is always <see cref="CombatAIDefOf.AttackMelee"/>, whose driver
    /// takes a melee weapon if one is carried and fists otherwise. Contributes nothing to any other state, so the
    /// mental-state tier falls through to its wander.
    /// </summary>
    public sealed class JobGiver_Berserk : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (!(pawn.mindState.mentalStateHandler.CurState is MentalState_Berserk)) return null;
            if (!CombatPostureUtility.CanFight(pawn)) return null;
            Pawn? target = NearestPerson(pawn, CombatAITuning.TargetAcquireRadius);
            if (target == null) return null;
            return new Job(ViolentBreakJobDefOf.Brawl, target) { expiryInterval = CombatAITuning.AttackJobExpiryTicks };
        }

        /// <summary>The nearest other person on the map, standing and reachable, within <paramref name="radius"/>
        /// cells; ties to the lower thing id, so two scans at one instant agree.</summary>
        public static Pawn? NearestPerson(Pawn pawn, float radius)
        {
            Map.Map? map = pawn.Map;
            if (map == null) return null;
            float best = radius * radius;
            Pawn? found = null;
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn other = all[i];
                if (ReferenceEquals(other, pawn) || !other.RaceProps.Humanlike) continue;
                if (AttackTargetsUtility.ThreatDisabled(other) || TurnOut.IsChild(other)) continue;
                float d = (other.Position - pawn.Position).LengthHorizontalSquared;
                if (d > best || (found != null && d == best && other.thingIDNumber > found.thingIDNumber)) continue;
                if (!Reachability.CanReach(pawn, other, PathEndMode.Touch)) continue;
                best = d;
                found = other;
            }
            return found;
        }
    }

    /// <summary>
    /// A killing grudge's or a cruel streak's attacks (RimWorld: <c>JobGiver_MurderousRage</c>): the one neighbour
    /// the grudge names (<see cref="MentalState_Grudge.target"/>), hit in melee until one of them is down. Nothing
    /// once that neighbour is down, gone or out of reach, so the person wanders until the state passes.
    /// </summary>
    public sealed class JobGiver_Grudge : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (!(pawn.mindState.mentalStateHandler.CurState is MentalState_Grudge grudge)) return null;
            Pawn? target = grudge.target;
            if (target == null || AttackTargetsUtility.ThreatDisabled(target)) return null;
            if (!ReferenceEquals(target.Map, pawn.Map) || !CombatPostureUtility.CanFight(pawn)) return null;
            if (!Reachability.CanReach(pawn, target, PathEndMode.Touch)) return null;
            return new Job(ViolentBreakJobDefOf.Brawl, target) { expiryInterval = CombatAITuning.AttackJobExpiryTicks };
        }
    }

    /// <summary>
    /// A fire-setting frenzy's fires (RimWorld: <c>JobGiver_FireStartingSpree</c>): when the frenzy is ready for
    /// another (<see cref="MentalState_FireStartingSpree.ReadyToSetFire"/>), one built thing that can burn and is
    /// not burning yet, chosen at random among those within <see cref="SearchRadius"/> cells, gets an
    /// <see cref="ViolentBreakJobDefOf.Ignite"/> job. RimWorld picks a random cell near the pawn; picking among
    /// buildings is this port's narrowing, because a fire on open ground in a town of stone and earth goes out
    /// before it is news.
    /// </summary>
    public sealed class JobGiver_FireStartingSpree : ThinkNode_JobGiver
    {
        /// <summary>How far a fire-setter looks for something to burn, in cells. Unsourced.</summary>
        public const float SearchRadius = 20f;

        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (!(pawn.mindState.mentalStateHandler.CurState is MentalState_FireStartingSpree spree)) return null;
            if (!spree.ReadyToSetFire(Find.TickManager.TicksGame)) return null;
            Map.Map? map = pawn.Map;
            if (map == null) return null;
            var candidates = new List<Thing>();
            float maxSq = SearchRadius * SearchRadius;
            IReadOnlyList<Thing> built = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < built.Count; i++)
            {
                Thing t = built[i];
                if (!t.Spawned || !t.FlammableNow() || t.IsBurning()) continue;
                // Out of doors only: a fence, a shed wall, a stack in the yard. A fire set under a roof where people
                // sleep is a massacre, not a riot (round 5 blind review, militarist seed 99: burns were 10 of the 101
                // deaths once these breaks first acted).
                if (map.roofGrid.Roofed(t.Position)) continue;
                if ((t.Position - pawn.Position).LengthHorizontalSquared > maxSq) continue;
                candidates.Add(t);
            }
            while (candidates.Count > 0)
            {
                int pick = Rand.Range(0, candidates.Count);
                Thing t = candidates[pick];
                if (Reachability.CanReach(pawn, t, PathEndMode.Touch)) return new Job(ViolentBreakJobDefOf.Ignite, t);
                candidates.RemoveAt(pick);
            }
            return null;
        }
    }

    /// <summary>
    /// Walk up to a thing and set a fire on its cell (RimWorld: <c>JobDriver_Ignite</c>). The fire starts small
    /// (<see cref="StartingFireSize"/>, unsourced) and grows or is beaten out like any other. The frenzy's clock
    /// for its next fire starts when this one is set, whether or not it took.
    /// </summary>
    public sealed class JobDriver_Ignite : JobDriver
    {
        /// <summary>How long the fire takes to set, in ticks (about two seconds). Unsourced.</summary>
        public const int IgniteTicks = 120;

        /// <summary>Size of the fire a fire-setter starts. Unsourced; small enough to beat out if caught early.</summary>
        public const float StartingFireSize = 0.3f;

        private bool Gone()
        {
            Thing? t = job.GetTarget(TargetIndex.A).Thing;
            return t == null || t.Destroyed || !t.Spawned || !(pawn.mindState.mentalStateHandler.CurState is MentalState_FireStartingSpree);
        }

        public override IEnumerable<Toil> MakeNewToils()
        {
            Toil go = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            go.FailOn(Gone);
            yield return go;
            Toil wait = Toils_General.Wait(IgniteTicks);
            wait.FailOn(Gone);
            yield return wait;
            yield return Toils_General.Do(() =>
            {
                Thing t = job.GetTarget(TargetIndex.A).Thing!;
                if (pawn.mindState.mentalStateHandler.CurState is MentalState_FireStartingSpree spree)
                {
                    spree.Notify_FireSet(Find.TickManager.TicksGame);
                }
                if (t.Spawned && pawn.Map != null) FireUtility.TryStartFireIn(t.Position, pawn.Map, StartingFireSize);
            });
        }
    }

    /// <summary>
    /// A frenzied or aggrieved neighbour's blows (the attack half of RimWorld's <c>JobDriver_SocialFight</c>): fists,
    /// never the knife or bow the person carries, until the target is down or the state has passed. A town restrains a
    /// neighbour gone wild; nobody draws on them, and they do not draw on anybody (round 5 blind review, militarist seed
    /// 99: with weapons on both sides, 101 people died in a spiral of breaks).
    /// </summary>
    public sealed class JobDriver_Brawl : JobDriver
    {
        public override IEnumerable<Toil> MakeNewToils()
        {
            Toil attack = Toils_Combat.AttackTarget(TargetIndex.A, () => Fists(pawn));
            attack.FailOn(() => !StillViolent(pawn));
            yield return attack;
        }

        private static bool StillViolent(Pawn pawn) =>
            pawn.mindState.mentalStateHandler.CurState is MentalState_Berserk
            || pawn.mindState.mentalStateHandler.CurState is MentalState_Grudge;

        private static Verb? Fists(Pawn pawn)
        {
            Tool? fists = AttackVerbUtility.NaturalWeaponFor(pawn);
            return fists == null ? null : MeleeVerbUtility.MakeVerb(pawn, fists);
        }
    }
}
