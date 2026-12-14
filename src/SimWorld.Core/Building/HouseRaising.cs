using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// <b>A house raising: more houses at once when the hands and the stuff are there</b> (backlog 115; translation:
    /// citizen-initiated construction). Serves every age with households still waiting on a house: the first age's
    /// "half the people under their own roof" above all, which a band of thirty with two houses going up and
    /// everybody else lying idle met months late, and the Classical age's three-quarters for a town that has grown.
    ///
    /// <para/><b>What the cap guards.</b> <see cref="DwellingTuning.MaxUnderway"/> (2) keeps a band from spreading its
    /// first timber over a dozen half-raised rings and closing none of them. That stays the floor: two houses may
    /// always go up. A third and more go up only when both things the cap stood in for are there:
    /// <list type="number">
    /// <item><b>Hands.</b> At most one house going up for every <see cref="BuildersPerHouse"/> builders
    /// (<see cref="Builders"/>), so labour is not spread thinner than a crew per house.</item>
    /// <item><b>Stuff.</b> What every house already going up still needs (<see cref="DwellingMaterials.StillNeeded"/>)
    /// and what the new one will cost (<see cref="DwellingMaterials.CostOf"/>) are all within what the town can get
    /// (<see cref="DwellingMaterials.Obtainable"/>): the new house never takes the logs an older one is waiting on.</item>
    /// </list>
    /// So on a treeless map whose houses wait on wood nothing changes, and a band whose pit houses' banks cost only
    /// digging, with thirty idle hands, raises seven at once rather than two.
    ///
    /// <para/><b>Real-life analogue.</b> Shared labour raised dwellings several at a time where the hands were free:
    /// the barn and house raisings of rural North America, the sod-house building bees of the Great Plains
    /// homesteaders, the Finnish <i>talkoot</i> and the Irish <i>meitheal</i>. A family and a few neighbours made a crew
    /// for a sod house; the crew size here is not sourced, and the tests pin the relation (more builders, more houses;
    /// short stuff, no more) rather than the number.
    ///
    /// <para/>RimWorld has no such cap: its player places as many blueprints as they like and the colonists work
    /// through them (recalled). The settlement is the player here. Nothing here draws from <see cref="Rand"/>.
    /// </summary>
    public static class HouseRaising
    {
        /// <summary>Builders for every house going up past <see cref="DwellingTuning.MaxUnderway"/>. Not sourced: a
        /// sod house or a pit house was raised by a household and a few neighbours.</summary>
        public const int BuildersPerHouse = 4;

        /// <summary>The settlement's citizens on <paramref name="map"/> who can build now: spawned there, alive, not
        /// downed, grown, and neither unable to do Construction nor told never to.</summary>
        public static int Builders(World.Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            int n = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (!ReferenceEquals(p.Map, map) || p.Dead || p.Downed) continue;
                LifeStageDef? stage = p.ageTracker?.CurLifeStage;
                if (stage != null && stage.developmentalStage != DevelopmentalStage.Adult) continue;
                if (p.WorkTypeIsDisabled(WorkTypeDefOf.Construction)) continue;
                if (p.workSettings != null && p.workSettings.IsExplicitlyNever(WorkTypeDefOf.Construction)) continue;
                n++;
            }
            return n;
        }

        /// <summary>The most houses that may go up at once with <paramref name="builders"/> builders, before the
        /// materials are asked: never fewer than <see cref="DwellingTuning.MaxUnderway"/>.</summary>
        public static int MaxUnderway(int builders) => Math.Max(DwellingTuning.MaxUnderway, builders / BuildersPerHouse);

        /// <summary>Whether another house of <paramref name="def"/> may be started on <paramref name="map"/>: always
        /// under <see cref="DwellingTuning.MaxUnderway"/>; past it, only with the hands (<see cref="MaxUnderway(int)"/>)
        /// and with the stuff for it and every house already going up (<see cref="MaterialsInReach"/>).</summary>
        public static bool MayStartAnother(World.Settlement settlement, Map.Map map, DwellingDef def)
        {
            int underway = DwellingUtility.CountUnderway(map);
            if (underway < DwellingTuning.MaxUnderway) return true;
            if (underway >= MaxUnderway(Builders(settlement, map))) return false;
            return MaterialsInReach(map, def);
        }

        /// <summary>What every house going up still needs, and a new <paramref name="def"/>, are each within what the
        /// town can get (<see cref="DwellingMaterials.Obtainable"/>).</summary>
        internal static bool MaterialsInReach(Map.Map map, DwellingDef def)
        {
            Dictionary<ThingDef, int> need = DwellingMaterials.CostOf(map, def);
            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                Dwelling d = dwellings[i];
                if (d.beingDemolished || d.completedTick != Building.UnknownBuiltTick || d.IsComplete(map)) continue;
                foreach (KeyValuePair<ThingDef, int> kv in DwellingMaterials.StillNeeded(map, d))
                {
                    need[kv.Key] = (need.TryGetValue(kv.Key, out int n) ? n : 0) + kv.Value;
                }
            }
            var materials = new List<ThingDef>(need.Keys);
            materials.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
            for (int i = 0; i < materials.Count; i++)
            {
                if (need[materials[i]] > DwellingMaterials.Obtainable(map, materials[i])) return false;
            }
            return true;
        }
    }
}
