using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Social;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Life at home, printed once per <see cref="ArcSuite"/> sample: the quarrels since the last sample and in all
    /// (backlog item 24: insults, slights and the fights they start, from <see cref="SocialTally"/>), the air in the
    /// houses people were in, sampled every game hour (backlog item 27: a home is kept at 18 to 21 C, not run up to a
    /// campfire's 28), and where the beds stand (backlog item 10: the founders' dormitory against the houses).
    /// </summary>
    internal sealed class HomeLifeReading
    {
        public const int Every = 2500;

        private readonly long insults0, slights0, fights0, breaks0;
        private long insultsSeen, slightsSeen, fightsSeen, breaksSeen;
        private readonly List<float> homeAir = new List<float>();

        public HomeLifeReading()
        {
            insultsSeen = insults0 = SocialTally.Insults;
            slightsSeen = slights0 = SocialTally.Slights;
            fightsSeen = fights0 = SocialTally.FightsStarted;
            breaksSeen = breaks0 = SimWorld.MindState.BreakTally.MoodBreaks;
        }

        /// <summary>The air of every finished house with somebody of its household inside, this hour.</summary>
        public void Sample(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            foreach (Dwelling d in DwellingUtility.DwellingsOn(map))
            {
                if (!d.IsComplete(map)) continue;
                bool someoneHome = false;
                foreach (Pawn p in settlement.Citizens)
                {
                    if (!p.Dead && p.Spawned && p.Map == map && p.relations.familyId == d.householdId && d.InteriorContains(p.Position))
                    {
                        someoneHome = true;
                        break;
                    }
                }
                if (!someoneHome) continue;
                Room? room = map.roomTracker.RoomAt(d.Interior.First());
                if (room != null && !room.Group.UsesOutdoorTemperature) homeAir.Add(room.Group.Temperature);
            }
        }

        /// <summary>Insults, slights and fights started since this reading was made (<c>arc-result</c>).</summary>
        public (long Insults, long Slights, long Fights) SocialTotals =>
            (SocialTally.Insults - insults0, SocialTally.Slights - slights0, SocialTally.FightsStarted - fights0);

        public string Line(SimWorld.World.Settlement settlement)
        {
            long insults = SocialTally.Insults, slights = SocialTally.Slights, fights = SocialTally.FightsStarted;
            long breaks = SimWorld.MindState.BreakTally.MoodBreaks;
            string social = "social: insults +" + (insults - insultsSeen) + " (total " + (insults - insults0) + "), slights +"
                + (slights - slightsSeen) + " (total " + (slights - slights0) + "), fights +" + (fights - fightsSeen)
                + " (total " + (fights - fights0) + "), mood breaks +" + (breaks - breaksSeen) + " (total " + (breaks - breaks0) + ")";
            breaksSeen = breaks;
            insultsSeen = insults;
            slightsSeen = slights;
            fightsSeen = fights;

            string air;
            if (homeAir.Count == 0) air = "home air: -";
            else
            {
                List<float> sorted = homeAir.OrderBy(t => t).ToList();
                air = "home air (occupied house-hours " + sorted.Count + "): mean " + Report.Num(sorted.Average(), 1)
                    + " C, median " + Report.Num(sorted[sorted.Count / 2], 1) + ", p95 " + Report.Num(sorted[(int)(sorted.Count * 0.95)], 1)
                    + ", max " + Report.Num(sorted[sorted.Count - 1], 1) + "; above 24 C " + Report.Num(100.0 * sorted.Count(t => t > 24f) / sorted.Count, 1)
                    + "%, below 16 C " + Report.Num(100.0 * sorted.Count(t => t < 16f) / sorted.Count, 1) + "%";
            }
            homeAir.Clear();

            return social + "\n  " + air + "\n  " + BedsLine(settlement);
        }

        private static string BedsLine(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return "beds: -";
            int dormitory = 0, marked = 0, houses = 0;
            foreach (Thing bed in map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed))
            {
                if (DwellingUtility.DwellingAt(map, bed.Position) != null) houses++;
                else
                {
                    dormitory++;
                    if (map.designationManager.DesignationOn(bed, PlayerDesignationDefOf.Deconstruct) != null) marked++;
                }
            }
            int citizens = settlement.Citizens.Count(p => !p.Dead);
            int housed = DwellingUtility.HousedCitizens(settlement, map);
            return "beds: houses " + houses + ", dormitory " + dormitory + " (" + marked + " to come down); citizens " + citizens
                + ", unhoused " + (citizens - housed);
        }
    }
}
