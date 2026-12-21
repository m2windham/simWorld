using System.Collections.Generic;
using SimWorld.Conditions;
using SimWorld.Director;
using SimWorld.Sim;

namespace SimWorld.Quests
{
    /// <summary>
    /// Why the refugees at the gate left home, read off what has actually happened (round 5 blind review: the same
    /// "Refugees driven from their homes" offer came ten to fourteen times a run on seed 99, with nothing in the world
    /// behind it, and reviewers called it the most repetitive letter in the game).
    ///
    /// <para/><b>The real-world shape.</b> People flee something: the Irish of 1847 fled a famine, the Palatines of 1709
    /// a war and a killing winter, the people of a sacked town the men who sacked it, and the remnant of a broken band
    /// threw in with whoever would feed them. So the offer names the nearest cause the world holds, newest and gravest
    /// first: a drought that is on now, a band's camp that broke up after its losses, a town that was overrun, a raid on
    /// this town's own outlying farms, outlaws on the roads. A world with none of these keeps the plain line.
    ///
    /// <para/>Words only: reads the chronicle and the conditions, draws nothing, so a run's outcomes are the same with
    /// it as without. The windows are this port's own, pinned by tests on behaviour.
    /// </summary>
    public static class RefugeeCause
    {
        /// <summary>How long after a camp breaks up or a town falls its people are still on the road, in days.</summary>
        public const int DisplacedForDays = 60;

        /// <summary>How long after a raid or a robbery near the town its victims come asking, in days.</summary>
        public const int RaidedForDays = 30;

        /// <summary>The offer's opening line when the world gives no cause.</summary>
        public const string Plain = "Refugees driven from their homes stand at the gate and ask to be taken in.";

        private const string Tail = " stand at the gate and ask to be taken in.";

        /// <summary>The offer's opening line, as the world stands now.</summary>
        public static string Describe()
        {
            if (DroughtOn()) return "Families from the dry country, where the drought has burned the crops in the field," + Tail;

            int now = Find.TickManager?.TicksGame ?? 0;
            IReadOnlyList<ChronicleEntry>? chronicle = Find.Storyteller?.Chronicle;
            if (chronicle == null) return Plain;

            string? abandoned = Newest(chronicle, "Camp abandoned: ", now, DisplacedForDays);
            if (abandoned != null)
            {
                // "Camp abandoned: Grey Keep left Ashford, too few to hold it after their losses."
                string who = Between(abandoned, "Camp abandoned: ", " left ");
                string where = Between(abandoned, " left ", ",");
                if (who.Length > 0 && where.Length > 0)
                    return "What is left of " + who + "'s camp at " + where + ", which broke up after its losses," + Tail;
            }

            string? overrun = Newest(chronicle, "Raid: ", now, DisplacedForDays, mustContain: " overran ");
            if (overrun != null)
            {
                // "Raid: Red Tribe overran Ashford; 4 people lost defending it."
                string who = Between(overrun, "Raid: ", " overran ");
                string where = Between(overrun, " overran ", ";");
                if (where.Length == 0) where = Between(overrun, " overran ", ".");
                if (who.Length > 0 && where.Length > 0)
                    return "Families driven out of " + where + " when " + who + " overran it" + Tail;
            }

            string? raided = Newest(chronicle, "Raid ended: ", now, RaidedForDays);
            if (raided != null)
            {
                // "Raid ended: Grey Keep at Bramblemarsh, 5 came, 3 fell; we lost 0."
                string who = Between(raided, "Raid ended: ", " at ");
                if (who.Length > 0 && who != "outlaws")
                    return "Families from the outlying farms, burned out by the same " + who + " raiders who came here," + Tail;
            }

            // Not once a posse has broken the band: the roads are clear, and travellers "robbed by the outlaws on the
            // roads" twenty days after the posse came home read as the posse having done nothing (round 6 review,
            // trader seed 101, days 91 and 383).
            if (!OutlawRoads.Cleared(now) && Newest(chronicle, OutlawRoads.ChroniclePrefix, now, RaidedForDays) != null)
                return "Travellers robbed of everything they carried by the outlaws on the roads" + Tail;

            return Plain;
        }

        private static bool DroughtOn()
        {
            Conditions.GameConditionManager? scope = Find.World?.gameConditionManager;
            if (scope == null) return false;
            IReadOnlyList<GameCondition> active = scope.ActiveConditions;
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i].def?.defName == "Drought") return true;
            }
            return false;
        }

        /// <summary>The newest chronicle line starting with <paramref name="prefix"/> within <paramref name="days"/>
        /// of <paramref name="now"/>, or null.</summary>
        private static string? Newest(IReadOnlyList<ChronicleEntry> chronicle, string prefix, int now, int days, string? mustContain = null)
        {
            int since = now - days * GenDate.TicksPerDay;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                ChronicleEntry e = chronicle[i];
                if (e.tick < since) break;
                string text = e.incidentDefName ?? "";
                if (!text.StartsWith(prefix, System.StringComparison.Ordinal)) continue;
                if (mustContain != null && !text.Contains(mustContain)) continue;
                return text;
            }
            return null;
        }

        private static string Between(string text, string start, string end)
        {
            int a = text.IndexOf(start, System.StringComparison.Ordinal);
            if (a < 0) return "";
            a += start.Length;
            int b = text.IndexOf(end, a, System.StringComparison.Ordinal);
            if (b <= a) return "";
            return text.Substring(a, b - a).Trim();
        }
    }
}
