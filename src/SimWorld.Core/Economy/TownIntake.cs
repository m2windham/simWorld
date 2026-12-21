using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// <b>Whether a town can feed one more</b> (backlog 123): the food a town has put by, read once for every way a
    /// stranger joins it. A wanderer reads it to decide whether to settle (<c>Director.IncidentWorker_WandererJoin</c>),
    /// and a refugee offer reads it to say what taking them in costs (<c>Quests.RefugeeTerms</c>).
    ///
    /// <para/><b>The problem it solves.</b> Builder seed 99 sat in the Agrarian age from day 260 to day 505, held by
    /// "Food in store for 10 days", while it grew from 54 to 74 people on births, wanderers and accepted refugees, with
    /// 26 unhoused and 49 "stores nearly empty" letters: every newcomer ate the surplus the age was waiting on. In
    /// RimWorld a wanderer joins whatever the larder holds, which is right for a colony of a dozen whose only threat is
    /// the next raid; across the eras a town has to put food by before it can free hands for a smith or a scribe, and
    /// a town that takes in everyone who knocks never does.
    ///
    /// <para/><b>Real-life analogue.</b> England's Settlement Act of 1662 let a parish send a newcomer back to his own
    /// parish within forty days if he looked likely to fall on the poor rate, unless he could rent a tenement worth
    /// ten pounds a year, while the same Act let labourers travel for the harvest with a certificate from home.
    /// Medieval towns shut their gates to the country's hungry in dearth years, and welcomed hands in good ones. So a
    /// stranger settles readily where food is put by, rarely where it is not, and a little more readily while a crop
    /// stands in the fields and its harvest needs hands.
    ///
    /// <para/><b>Counted the way the Agrarian gate counts it</b> (<c>Research.EraCondition_FoodStores</c>): food on the
    /// map and in the ledger, over what the town's people eat in a day at their own hunger rates. A town nobody has
    /// opened has no map and is read off its ledger alone. No roll, no state: a reading.
    /// </summary>
    public static class TownIntake
    {
        /// <summary>Days of food put by at which a town welcomes every newcomer: the larder a town wants in hand
        /// (<see cref="HuntingTuning.DaysOfFoodWanted"/>), the food economy's one statement of "enough for now".</summary>
        public const float WelcomeDays = HuntingTuning.DaysOfFoodWanted;

        /// <summary>The chance a wanderer still settles in a town with nothing put by and no crop standing: someone's
        /// cousin, or a stranger who will not be moved on. Not sourced; tests pin that it is well under a third and
        /// above nothing.</summary>
        public const float BareStayChance = 0.1f;

        /// <summary>The chance a wanderer settles in a town with nothing put by while a food crop stands in its fields:
        /// the harvest will want hands. Not sourced; tests pin it between <see cref="BareStayChance"/> and certainty.</summary>
        public const float FieldsStayChance = 0.35f;

        /// <summary>Days the food <paramref name="town"/> has put by would feed its people and
        /// <paramref name="extraAdults"/> newcomers more, each at an adult's day. Infinite with nobody to feed.</summary>
        public static float DaysPutBy(Settlement town, int extraAdults = 0)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            Map.Map? map = town.InteriorMap;
            float stock = map != null ? HuntingInitiative.NutritionAvailable(town, map) : LedgerNutrition(town);
            float burn = HuntingInitiative.NutritionEatenPerDay(town, map)
                + Math.Max(0, extraAdults) * HuntingTuning.NutritionPerEaterPerDay;
            return burn > 0f ? stock / burn : float.PositiveInfinity;
        }

        /// <summary>Whether a food crop stands sown in one of <paramref name="town"/>'s growing zones: a harvest is
        /// coming that will want hands. False for a town with no map, which has no fields to look at.</summary>
        public static bool CropStanding(Settlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            Map.Map? map = town.InteriorMap;
            if (map == null) return false;
            IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(Map.ThingRequestGroup.Plant);
            for (int i = 0; i < plants.Count; i++)
            {
                if (!(plants[i] is Plant plant) || !plant.Spawned) continue;
                PlantProperties? props = plant.def.plant;
                if (props == null || !props.SowableInGround || props.harvestedThingDef == null) continue;
                if (!props.harvestedThingDef.IsNutritionGivingIngestible) continue;
                if (map.zoneManager.ZoneAt(plant.Position) is Zone_Growing) return true;
            }
            return false;
        }

        /// <summary>
        /// The chance a wanderer settles in <paramref name="town"/>: certain with <see cref="WelcomeDays"/> of food put
        /// by, falling in proportion below it, and never under <see cref="FieldsStayChance"/> while a crop stands or
        /// <see cref="BareStayChance"/> when none does; none at all while its people are starving (<see cref="Starving"/>),
        /// in any age. A town that has farmed all its land (<see cref="LandRoom"/>) keeps fewer of them, in the ages a
        /// newcomer came for land.
        /// </summary>
        public static float WandererStayChance(Settlement town) =>
            Starving(town) ? 0f : ForagersShare() ? 1f : StayChance(DaysPutBy(town), CropStanding(town)) * LandRoom.SettleFactor(town);

        /// <summary>
        /// Whether enough of <paramref name="town"/>'s living people are starving now (<c>Need_Food.Starving</c>): a town
        /// in famine, whatever stands in its fields and whatever age it is in. Nobody settles in one
        /// (<see cref="WandererStayChance"/>).
        /// <para/>
        /// <b>Real-life analogue.</b> Famine sent people away, never toward: the Irish and Finnish famines of the
        /// 1840s and 1860s emptied the hungry parishes onto the roads and the ports, and a stranger who found a
        /// village eating its seed corn did not ask to stay. A foraging band shares with kin and strangers alike
        /// (<see cref="ForagersShare"/>), but a band that is itself going without has nothing to share, and the
        /// newcomer can see it. Measured on builder seed 99: four wanderers settled into the town through a
        /// hundred and fifty days in which some of its people starved every day (days 175 to 294), each on the
        /// floor <see cref="FieldsStayChance"/> gives a town with a crop standing.
        /// <para/>
        /// <b>A hungry town, not one hungry person.</b> Famine is what the stranger sees in the streets, so it takes
        /// at least <see cref="StarvingShare"/> of the living going without (and always at least one). A single
        /// person off their food in a town of sixty, a breakdown or a sickbed with the granary full, is not a hungry
        /// town: round 6 review, rusher seed 101, day 537, "Nobody settles in a hungry town" with 2,327 meals put by.
        /// In a band of five, one starving is a fifth of them, and the band is hungry.
        /// </summary>
        public static bool Starving(Settlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            IReadOnlyList<Pawns.Pawn> people = town.Citizens;
            int living = 0;
            int starving = 0;
            for (int i = 0; i < people.Count; i++)
            {
                if (people[i].Dead) continue;
                living++;
                if (people[i].needs?.food?.Starving == true) starving++;
            }
            return starving > 0 && starving >= Math.Ceiling(living * StarvingShare);
        }

        /// <summary>The least share of a town's living people who must be starving for a stranger to see a hungry
        /// town (<see cref="Starving"/>): one in ten. This port's own reading, not a measured figure.</summary>
        public const float StarvingShare = 0.1f;

        /// <summary>
        /// True while the town is still a foraging band (the first age, era order 0): it takes in whoever comes, as
        /// it always did, and the stores rule starts with farming. Foragers share what the day brings and put little
        /// by, so an empty larder says nothing about whether one more can eat; the !Kung and the Hadza took kin and
        /// strangers into camp on the same footing. The stores rule is a farming town's rule, where food is a year's
        /// harvest held against the next. Without this a new game's first wanderer, at tick 2000 against a fifth of a
        /// day put by, walked on nine times in ten.
        /// </summary>
        public static bool ForagersShare()
        {
            Research.EraDef? era = Find.ResearchManager.CurrentEra;
            return era == null || era.order < 1;
        }

        /// <summary><see cref="WandererStayChance"/> from its two readings, for tests and for a caller that already
        /// has them.</summary>
        public static float StayChance(float daysPutBy, bool cropStanding)
        {
            float floor = cropStanding ? FieldsStayChance : BareStayChance;
            if (float.IsNaN(daysPutBy)) return floor;
            float share = daysPutBy / WelcomeDays;
            return Math.Clamp(share, floor, 1f);
        }

        private static float LedgerNutrition(Settlement town)
        {
            float held = 0f;
            foreach (KeyValuePair<ThingDef, int> entry in town.Stores)
            {
                if (entry.Value <= 0 || !entry.Key.IsNutritionGivingIngestible) continue;
                held += entry.Key.ingestible!.nutrition * entry.Value;
            }
            return held;
        }
    }
}
