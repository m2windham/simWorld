using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// <b>Where a sample's tick time went, and what has piled up</b> (backlog 120: a run gets slower per game day as it
    /// ages while its population stays flat). Printed by <c>--suite arc --profile true</c> after every sample. Two
    /// parts: the <see cref="TickProfiler"/> table, in milliseconds per game day over the interval (every figure is
    /// inclusive of the sections nested under it, see the key's path), and a count of the accumulators a long run
    /// could be paying for every tick — things on the map by category, designations, chronicle, letters, memories
    /// and relations. Read-only: a profiled run is the same run as an unprofiled one apart from these lines.
    /// </summary>
    internal static class ProfileReading
    {
        /// <summary>The post-tick hooks by position, as <c>Sim.Game.WireTickHooks</c> registers them.</summary>
        private static readonly string[] PostNames =
        {
            "TickMaps", "SyncCivilizationTarget", "Storyteller", "Social", "God", "CitizenTickRegistry",
            "SettlementStockInitiative", "SettlementSubsistence", "SettlementLarder", "GuildInitiative", "GuildManager",
            "SettlementConstructionInitiative", "AbstractSettlementConstruction", "StonecutterInitiative",
            "ApothecaryInitiative", "SettlementWorksInitiative", "GraveyardInitiative", "WellWorks", "FoldWorks",
            "OfficeManager", "FactionManager", "LetterStack", "QuestManager", "GameEnder", "RunStory", "GreatWork",
            "Autosave",
        };

        private const int Rows = 45;

        public static void Print(int days, Game game, SimWorld.World.Settlement settlement)
        {
            double perDay = Math.Max(1, days);
            List<(string Key, double Ms, long Calls, long Items)> rows = TickProfiler.Snapshot();
            rows.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            Console.WriteLine("  profile (ms per game day over the last " + days + " days; inclusive; calls and items per day):");
            int shown = 0;
            foreach ((string key, double ms, long calls, long items) in rows)
            {
                if (shown++ >= Rows) break;
                var line = new StringBuilder("    ");
                line.Append((ms / perDay).ToString("0.0", CultureInfo.InvariantCulture).PadLeft(9)).Append("  ");
                line.Append(Label(key).PadRight(58));
                line.Append(" calls ").Append((calls / perDay).ToString("0", CultureInfo.InvariantCulture));
                if (items > 0)
                {
                    line.Append(" items ").Append((items / perDay).ToString("0", CultureInfo.InvariantCulture));
                    line.Append(" (").Append((items / (double)Math.Max(1, calls)).ToString("0.0", CultureInfo.InvariantCulture)).Append("/call)");
                }
                Console.WriteLine(line.ToString());
            }
            TickProfiler.Reset();
            Console.WriteLine("  " + CountsLine(game, settlement));
        }

        private static string Label(string key)
        {
            const string post = "tick/post/";
            if (key.StartsWith(post, StringComparison.Ordinal)
                && int.TryParse(key.Substring(post.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)
                && i < PostNames.Length)
            {
                return key + " " + PostNames[i];
            }
            return key;
        }

        private static string CountsLine(Game game, SimWorld.World.Settlement settlement)
        {
            var parts = new List<string>();
            Map.Map? map = settlement.InteriorMap;
            if (map != null)
            {
                IReadOnlyList<Thing> all = map.listerThings.AllThings;
                parts.Add("things " + all.Count);
                foreach (IGrouping<ThingCategory, Thing> g in all.GroupBy(t => t.def.category).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal))
                {
                    parts.Add(g.Key + " " + g.Count());
                }
                parts.Add("designations " + map.designationManager.AllDesignations.Count);
                parts.Add("haulables " + map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver).Count);
                int memories = 0, relations = 0;
                foreach (Pawns.Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    memories += p.needs?.mood?.thoughts?.memories?.Memories.Count ?? 0;
                    relations += p.relations?.directRelations.Count ?? 0;
                }
                parts.Add("memories " + memories);
                parts.Add("relations " + relations);
                parts.Add("pawnsSpawned " + map.mapPawns.AllPawnsSpawned.Count);
            }
            parts.Add("chronicle " + game.Storyteller.Chronicle.Count);
            parts.Add("moments " + game.Storyteller.Moments.Count);
            parts.Add("letters " + game.LetterStack.LettersListForReading.Count);
            return "counts: " + string.Join(", ", parts);
        }
    }
}
