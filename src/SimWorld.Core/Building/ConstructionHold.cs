using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>What is keeping a building site from going up — see <see cref="ConstructionHold"/>.</summary>
    public enum ConstructionHoldKind
    {
        /// <summary>Nothing is holding it: somebody is on it now, or a builder will take it up in turn.</summary>
        None,

        /// <summary>The thing asked about is not a building site (a blueprint or a frame) on this map.</summary>
        NotASite,

        /// <summary>A person is standing where it goes, and builders wait for them to move.</summary>
        SomeoneInTheWay,

        /// <summary>It needs material the settlement does not have, on the map or in its stores.</summary>
        MaterialsMissing,

        /// <summary>The material is on the map but no builder can get to it.</summary>
        MaterialsOutOfReach,

        /// <summary>Nobody on the map is set to do building work, or nobody can.</summary>
        NobodyBuilds,

        /// <summary>Builders exist but none of them can get to the site.</summary>
        SiteOutOfReach,
    }

    /// <summary>
    /// Why a blueprint or a frame is not going up, as the simulation itself would answer it, in one plain
    /// sentence.
    ///
    /// <para/><b>Why this exists.</b> A player who places a wall and sees nothing happen has no way to tell
    /// "nobody is allowed to build", "there is no wood" and "the wood is behind the river" apart: the site just
    /// sits there. The work givers (<see cref="WorkGiver_ConstructDeliverResources"/>,
    /// <see cref="WorkGiver_ConstructFinishFrame"/>) answer exactly these questions every time they scan, and
    /// throw the answer away as a bare <c>false</c>. This asks the same questions, in the order a builder meets
    /// them, and keeps the first one that fails.
    ///
    /// <para/><b>Read-only and draw-free.</b> It reserves nothing, starts nothing and touches no random stream, so
    /// a host can ask it on a click without changing what happens next.
    /// </summary>
    public readonly struct ConstructionHold
    {
        public ConstructionHold(ConstructionHoldKind kind, string text)
        {
            Kind = kind;
            Text = text;
        }

        public ConstructionHoldKind Kind { get; }

        /// <summary>The plain sentence: what is holding it, or, for <see cref="ConstructionHoldKind.None"/>,
        /// what is happening instead.</summary>
        public string Text { get; }

        /// <summary>Whether something is actually holding it back.</summary>
        public bool IsHeld => Kind != ConstructionHoldKind.None;

        /// <summary>The hold on <paramref name="site"/>, a <see cref="Blueprint"/> or <see cref="Frame"/>.</summary>
        public static ConstructionHold For(Thing site)
        {
            if (site == null) throw new ArgumentNullException(nameof(site));
            Map.Map? map = site.Map;
            if (!site.Spawned || map == null || !(site is Blueprint || site is Frame))
            {
                return new ConstructionHold(ConstructionHoldKind.NotASite, "That is not something waiting to be built.");
            }

            ThingDef built = site is Frame f ? f.EntityToBuild : ((Blueprint)site).EntityToBuild;
            string what = built.label ?? built.defName;

            // Somebody already on it says the most, and is true whatever else is short.
            string? underWay = WhoIsOnIt(site, map);
            if (underWay != null) return new ConstructionHold(ConstructionHoldKind.None, underWay);

            if (site is Blueprint blueprint && GenConstruct.FirstBlockingPawn(blueprint, null) is Pawn blocker)
            {
                return new ConstructionHold(ConstructionHoldKind.SomeoneInTheWay,
                    "Waiting for " + blocker.Label + " to step off the spot where the " + what + " goes.");
            }

            List<Pawn> builders = Builders(map, out string? nobodyWhy);
            if (builders.Count == 0)
            {
                return new ConstructionHold(ConstructionHoldKind.NobodyBuilds, nobodyWhy!);
            }

            bool reachable = false;
            for (int i = 0; i < builders.Count && !reachable; i++)
            {
                if (Reachability.CanReach(builders[i], site, PathEndMode.Touch)) reachable = true;
            }
            if (!reachable)
            {
                return new ConstructionHold(ConstructionHoldKind.SiteOutOfReach,
                    "No builder can get to the " + what + ".");
            }

            ConstructionHold? materials = MaterialHold(site, map, builders, what);
            if (materials != null) return materials.Value;

            return site is Frame
                ? new ConstructionHold(ConstructionHoldKind.None, "Everything is here; a builder will finish it in turn.")
                : new ConstructionHold(ConstructionHoldKind.None, "Nothing is holding it; builders will bring the material in turn.");
        }

        /// <summary>"Kel is building it." / "Kel is bringing wood for it.", or null when nobody has a job on
        /// it right now.</summary>
        private static string? WhoIsOnIt(Thing site, Map.Map map)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                Job? job = p.jobs?.curJob;
                if (job == null) continue;
                if (job.def == JobDefOf.ConstructFinishFrame && job.targetA.Thing == site) return p.Label + " is building it.";
                if (job.def == JobDefOf.HaulToBuildingSite && job.targetB.Thing == site)
                {
                    Thing? carried = job.targetA.Thing;
                    string stuff = carried?.def?.label ?? "material";
                    return p.Label + " is bringing " + stuff + " for it.";
                }
            }
            return null;
        }

        /// <summary>The settlement's people on this map who would build: alive, up, not in a break, with
        /// building work on and able to do it. <paramref name="whyNone"/> says why the list is empty.</summary>
        internal static List<Pawn> Builders(Map.Map map, out string? whyNone)
        {
            var builders = new List<Pawn>();
            int people = 0;
            int switchedOff = 0;
            int laidUp = 0;
            WorkTypeDef construction = WorkTypeDefOf.Construction;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead || !PawnUtility.IsColonist(p) || !p.RaceProps.Humanlike) continue;
                people++;
                if (p.workSettings == null || !p.workSettings.EverWork || p.WorkTypeIsDisabled(construction)) continue;
                if (!p.workSettings.WorkIsActive(construction))
                {
                    switchedOff++;
                    continue;
                }
                if (p.Downed || p.InMentalState)
                {
                    laidUp++;
                    continue;
                }
                builders.Add(p);
            }

            if (builders.Count > 0) whyNone = null;
            else if (people == 0) whyNone = "Nobody from the settlement is here to build it.";
            else if (switchedOff > 0) whyNone = "Nobody here has building work switched on.";
            else if (laidUp > 0) whyNone = "Everyone who builds is hurt or not in their right mind just now.";
            else whyNone = "Nobody here is able to do building work.";
            return builders;
        }

        /// <summary>The first material the site still waits for and cannot get, or null when every material it
        /// still needs is somewhere a builder can fetch it from (or will be issued from the stores).</summary>
        private static ConstructionHold? MaterialHold(Thing site, Map.Map map, List<Pawn> builders, string what)
        {
            List<ThingDefCountClass> cost = site is Frame frame ? frame.TotalMaterialCost() : ((Blueprint)site).TotalMaterialCost();
            Settlement? settlement = HuntingInitiative.SettlementFor(map);
            for (int i = 0; i < cost.Count; i++)
            {
                ThingDef material = cost[i].thingDef;
                int stillNeeded = site is Frame fr ? fr.MaterialStillNeeded(material) : cost[i].count;
                if (stillNeeded <= 0) continue;

                int onMap = 0;
                int reachable = 0;
                IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(material);
                for (int s = 0; s < stacks.Count; s++)
                {
                    Thing stack = stacks[s];
                    if (!stack.Spawned || stack.stackCount <= 0) continue;
                    onMap += stack.stackCount;
                    for (int b = 0; b < builders.Count; b++)
                    {
                        if (Reachability.CanReach(builders[b], stack, PathEndMode.ClosestTouch))
                        {
                            reachable += stack.stackCount;
                            break;
                        }
                    }
                }

                int stored = 0;
                if (settlement != null && settlement.Stores.TryGetValue(material, out int n)) stored = n;

                string name = material.label ?? material.defName;
                int usable = reachable + stored;
                if (usable >= stillNeeded) continue;

                if (usable == 0 && onMap > 0)
                {
                    return new ConstructionHold(ConstructionHoldKind.MaterialsOutOfReach,
                        "The " + name + " it needs is here, but no builder can get to it.");
                }
                string need = stillNeeded.ToString(CultureInfo.InvariantCulture) + " " + name;
                return new ConstructionHold(ConstructionHoldKind.MaterialsMissing, usable == 0
                    ? "Waiting for " + need + ", and the settlement has none."
                    : "Waiting for " + need + ", and the settlement has only "
                        + usable.ToString(CultureInfo.InvariantCulture) + ".");
            }
            return null;
        }
    }
}
