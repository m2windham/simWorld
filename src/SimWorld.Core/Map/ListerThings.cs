using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Things;

namespace SimWorld.Map
{
    /// <summary>Broad category a caller can ask <see cref="ListerThings.ThingsInGroup"/> for (RimWorld: <c>Verse.ThingRequestGroup</c>).</summary>
    public enum ThingRequestGroup
    {
        Undefined,
        Everything,
        Pawn,
        Building,
        Item,
        Plant,
        HaulableEver,
        BuildingArtificial,
        Filth,

        /// <summary>Blueprints awaiting materials (system 16: Building).</summary>
        Blueprint,

        /// <summary>Frames under construction (system 16: Building).</summary>
        BuildingFrame,

        /// <summary>Buildings whose def carries a <see cref="CompBillGiver"/> or is named by any recipe's
        /// <c>recipeUsers</c> (RimWorld: <c>ThingRequestGroup.PotentialBillGiver</c>), so a bench search touches
        /// benches and not every wall and storage hut on the map. Membership is read off the def alone, and the
        /// list keeps spawn order, so it is always an order-preserving subsequence of <see cref="Building"/>.</summary>
        PotentialBillGiver,

        /// <summary>Plants whose def yields something when harvested or felled, and every tree: what the harvest,
        /// forage and felling scans look for, without the scrub and grass that make up most of a map's plants (perf,
        /// tick-cost lane; RimWorld's own scans walk designations and growing zones instead of every plant).
        /// Membership is read off the def alone, so like <see cref="PotentialBillGiver"/> it is always an
        /// order-preserving subsequence of <see cref="Plant"/>.</summary>
        HarvestablePlant,

        /// <summary>A body (RimWorld: <c>ThingRequestGroup.Corpse</c>, every def whose class is <c>Corpse</c>).
        /// The hauler of the dead and the settlement's gravedigger ask for this instead of walking every item
        /// on the map to find the few that are bodies. An order-preserving subsequence of <see cref="Item"/>.</summary>
        Corpse,

        /// <summary>A building that is a place to haul to other than a stockpile cell: a grave (RimWorld keeps
        /// these in <c>HaulDestinationManager</c>; this port asks the lister, which already indexes by group).</summary>
        HaulDestination,
    }

    /// <summary>Every spawned Thing on the map, indexed by def and by broad category (RimWorld: <c>Verse.ListerThings</c>).</summary>
    public sealed class ListerThings
    {
        private readonly List<Thing> allThings = new List<Thing>();
        private readonly Dictionary<ThingDef, List<Thing>> byDef = new Dictionary<ThingDef, List<Thing>>();
        private readonly Dictionary<ThingRequestGroup, List<Thing>> byGroup = new Dictionary<ThingRequestGroup, List<Thing>>();

        /// <summary>Bumped on every add to or removal from a group, by group (<see cref="ThingRequestGroup.Everything"/>:
        /// any thing at all), so a cache built from one group's list can tell whether that list has changed since.</summary>
        private readonly int[] groupVersions = new int[(int)ThingRequestGroup.HaulDestination + 1];

        public IReadOnlyList<Thing> AllThings => allThings;

        /// <summary>Every def <see cref="ThingsOfDef"/> has ever held a thing of on this map, now present or not: a
        /// scan that wants to know which kinds of a thing stand here, without walking them (perf, tick-cost lane).</summary>
        public Dictionary<ThingDef, List<Thing>>.KeyCollection DefsEverListed => byDef.Keys;

        /// <summary>Changes whenever <see cref="ThingsInGroup"/> of <paramref name="group"/> gains or loses a thing.</summary>
        public int GroupVersion(ThingRequestGroup group) => groupVersions[(int)group];

        public IReadOnlyList<Thing> ThingsOfDef(ThingDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            return byDef.TryGetValue(def, out List<Thing>? list) ? list : Array.Empty<Thing>();
        }

        public IReadOnlyList<Thing> ThingsInGroup(ThingRequestGroup group)
        {
            if (group == ThingRequestGroup.Everything) return allThings;
            return byGroup.TryGetValue(group, out List<Thing>? list) ? list : Array.Empty<Thing>();
        }

        public void Add(Thing thing)
        {
            if (thing == null) throw new ArgumentNullException(nameof(thing));
            allThings.Add(thing);
            groupVersions[(int)ThingRequestGroup.Everything]++;
            DefList(thing.def).Add(thing);
            int n = GroupsFor(thing, groupBuffer);
            for (int i = 0; i < n; i++)
            {
                GroupList(groupBuffer[i]).Add(thing);
                groupVersions[(int)groupBuffer[i]]++;
            }
        }

        public void Remove(Thing thing)
        {
            if (thing == null) throw new ArgumentNullException(nameof(thing));
            RemoveFirst(allThings, thing);
            groupVersions[(int)ThingRequestGroup.Everything]++;
            if (byDef.TryGetValue(thing.def, out List<Thing>? defList)) RemoveFirst(defList, thing);
            int n = GroupsFor(thing, groupBuffer);
            for (int i = 0; i < n; i++)
            {
                if (byGroup.TryGetValue(groupBuffer[i], out List<Thing>? groupList)) RemoveFirst(groupList, thing);
                groupVersions[(int)groupBuffer[i]]++;
            }
        }

        /// <summary>
        /// <see cref="List{T}.Remove"/> by reference: the first entry that is <paramref name="thing"/> goes, and the
        /// rest keep their order, exactly as before (<see cref="Thing"/> does not override <c>Equals</c>, so the two
        /// find the same entry). List.Remove goes through the default equality comparer, a virtual <c>Equals</c> per
        /// entry it passes, and on a map of twenty thousand things every despawn walks most of the list: a pile of
        /// filth scrubbed away cost that walk (perf, tick-cost lane). A plain reference comparison removes about twice
        /// as fast under .NET 8 (measured on a 28,000-entry list).
        /// </summary>
        private static void RemoveFirst(List<Thing> list, Thing thing)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], thing))
                {
                    list.RemoveAt(i);
                    return;
                }
            }
        }

        /// <summary>The most groups one thing joins: a building, artificial, a bill giver, a haul destination and
        /// haulable.</summary>
        private const int MaxGroupsPerThing = 5;

        /// <summary>Reused by <see cref="Add"/> and <see cref="Remove"/>, which call nothing that comes back here.</summary>
        private readonly ThingRequestGroup[] groupBuffer = new ThingRequestGroup[MaxGroupsPerThing];

        /// <summary>The groups <paramref name="thing"/> belongs to, in a fixed order, written to
        /// <paramref name="groups"/>; returns how many. Written out rather than yielded, so a spawn or a despawn
        /// allocates no iterator.</summary>
        private static int GroupsFor(Thing thing, ThingRequestGroup[] groups)
        {
            int n = 0;
            switch (thing.def.category)
            {
                case ThingCategory.Pawn:
                    groups[n++] = ThingRequestGroup.Pawn;
                    break;
                case ThingCategory.Building:
                    groups[n++] = ThingRequestGroup.Building;
                    if (thing.def.mineable == false) groups[n++] = ThingRequestGroup.BuildingArtificial;
                    if (thing.def.HasComp(typeof(CompBillGiver)) || thing.def.AllRecipes.Count > 0) groups[n++] = ThingRequestGroup.PotentialBillGiver;
                    // RimWorld: any def whose Thing is an IHaulDestination (a building with storage of its own).
                    if (thing is global::SimWorld.Building.IHaulDestination) groups[n++] = ThingRequestGroup.HaulDestination;
                    break;
                case ThingCategory.Item:
                    groups[n++] = ThingRequestGroup.Item;
                    if (CorpseDefGenerator.IsCorpseDef(thing.def)) groups[n++] = ThingRequestGroup.Corpse;
                    break;
                case ThingCategory.Plant:
                    groups[n++] = ThingRequestGroup.Plant;
                    if (thing.def.plant != null && (thing.def.plant.harvestedThingDef != null || thing.def.plant.IsTree)) groups[n++] = ThingRequestGroup.HarvestablePlant;
                    break;
                case ThingCategory.Filth:
                    groups[n++] = ThingRequestGroup.Filth;
                    break;
                case ThingCategory.Blueprint:
                    groups[n++] = ThingRequestGroup.Blueprint;
                    break;
                case ThingCategory.Frame:
                    groups[n++] = ThingRequestGroup.BuildingFrame;
                    break;
            }
            if (thing.def.EverHaulable) groups[n++] = ThingRequestGroup.HaulableEver;
            return n;
        }

        private List<Thing> DefList(ThingDef def)
        {
            if (!byDef.TryGetValue(def, out List<Thing>? list))
            {
                list = new List<Thing>();
                byDef[def] = list;
            }
            return list;
        }

        private List<Thing> GroupList(ThingRequestGroup group)
        {
            if (!byGroup.TryGetValue(group, out List<Thing>? list))
            {
                list = new List<Thing>();
                byGroup[group] = list;
            }
            return list;
        }
    }
}
