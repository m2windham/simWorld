using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Farming
{
    /// <summary>
    /// Grows a medicine crop (healroot, <c>CropDemands_Medicine.xml</c>) when the settlement runs low, because
    /// there is no player to drag out a healroot field. The food field picks its crop by nutrition and a
    /// medicine crop feeds nobody, so without this the founding band's starting medicine ran down and nothing
    /// made more (measured on threat-free bands, <c>docs/perf/storyteller-pressure</c>).
    ///
    /// <para/><b>How much.</b> This port's own figures, there being no RimWorld player to port: the settlement
    /// wants <see cref="MedicinePerCitizenWanted"/> doses in hand per living citizen, and the field is one cell
    /// per dose short (<see cref="CropDemandWorker.CellsFor"/>; healroot yields one dose a plant), plus what the
    /// town uses while it grows (below). At or above the figure the field wants nothing, so
    /// <see cref="CropDemandFields"/> stops sowing it.
    ///
    /// <para/><b>And what the town uses while it grows.</b> A dose sown today is a dose in hand only once the crop
    /// is in, and healroot is RimWorld's slowest crop (seven growing days, nearer two calendar weeks with nights
    /// and resowing). Sized to the shortfall alone, the field restocked exactly what was missing on the day it
    /// was sown while the town went on tending through the whole wait, so the harvest was spent before it
    /// landed. On the 2026-11-30 arcs, seed 99 (band 20) in a world with rivals from the start: a field of 20 to
    /// 25 plants made about 1.4 doses a day against about 3 tends a day; half to two thirds of all tending was
    /// done with no medicine, at a tend quality too low to let the body beat an infection, and four people
    /// wounded in one raid died of infected wounds within three days. So the field also carries
    /// <see cref="UsePerCitizenPerCrop"/> doses a citizen for the use expected while it grows
    /// (<see cref="UseWhileGrowing"/>). Still nothing is sown while the town holds its
    /// <see cref="MedicinePerCitizenWanted"/>, so a quiet town that tends little stops sowing as soon as it is
    /// stocked, and one at war keeps its field.
    ///
    /// <para/><b>Food first.</b> While the settlement is short of food (<see cref="HuntingInitiative.ShortOfFood"/>,
    /// both books against the larder it wants) nothing is wanted, so <see cref="CropDemandFields"/> stops sowing the
    /// field and every sower's hands go to the food field; what already stands is still harvested. A village that is
    /// going hungry plants grain, not comfrey, and gathers what herbs grow wild.
    /// From main's #98, where the herb garden waited on the food field the same way (backlog item 55).
    ///
    /// <para/><b>Who.</b> Nothing is wanted until a pawn on the map can sow the crop: healroot needs Plants
    /// <see cref="PlantProperties.sowMinSkill"/>, RimWorld's own gate, and a field nobody may sow is a field
    /// nobody works.
    /// </summary>
    public class CropDemandWorker_Medicine : CropDemandWorker
    {
        /// <summary>Doses of medicine wanted in hand per citizen. This port's own; a founding band starts with
        /// about one each (<c>Scenarios.xml</c>), so "fewer than we started with" is when it sows.</summary>
        public const float MedicinePerCitizenWanted = 1f;

        /// <summary>Doses a citizen uses while one healroot crop grows, which the field sows on top of the shortfall.
        /// This port's own, measured rather than sourced: a town of about twenty under raids tended about three
        /// times a day, two doses a citizen over a crop's two calendar weeks, and about a third of that in a quiet
        /// town. One sits between them. Pinned by tests as behaviour (the field outgrows the shortfall), not as the
        /// literal.</summary>
        public const float UsePerCitizenPerCrop = 1f;

        public override int CellsWanted(Map.Map map, Settlement? settlement)
        {
            if (settlement == null) return 0;
            if (HuntingInitiative.ShortOfFood(settlement, map)) return 0;
            int missing = MedicineWanted(settlement) - MedicineInHand(settlement, map);
            if (missing <= 0 || !AnyoneCanSow(map, def.crop)) return 0;
            return CellsFor(missing + UseWhileGrowing(settlement));
        }

        /// <summary>Doses the settlement is expected to use while one crop of the medicine grows:
        /// <see cref="UsePerCitizenPerCrop"/> for each living citizen.</summary>
        public static int UseWhileGrowing(Settlement settlement) =>
            (int)Math.Ceiling(LivingCitizens(settlement) * UsePerCitizenPerCrop);

        /// <summary>Doses this settlement wants in hand.</summary>
        public static int MedicineWanted(Settlement settlement) =>
            (int)Math.Ceiling(LivingCitizens(settlement) * MedicinePerCitizenWanted);

        private static int LivingCitizens(Settlement settlement)
        {
            int living = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (!citizens[i].Dead) living++;
            }
            return living;
        }

        /// <summary>Medicine the settlement holds: what is on its map plus what is in its ledger.</summary>
        public static int MedicineInHand(Settlement settlement, Map.Map map)
        {
            int count = 0;
            IReadOnlyList<Thing> items = map.listerThings.ThingsInGroup(ThingRequestGroup.Item);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].def.IsMedicine) count += items[i].stackCount;
            }
            foreach (KeyValuePair<ThingDef, int> stored in settlement.Stores)
            {
                if (stored.Key.IsMedicine) count += stored.Value;
            }
            return count;
        }

        private static bool AnyoneCanSow(Map.Map map, ThingDef crop)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead || !p.RaceProps.Humanlike) continue;
                if (WorkGiver_GrowerSow.CanSow(p, crop)) return true;
            }
            return false;
        }
    }
}
