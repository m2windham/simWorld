using System.Collections.Generic;
using System.Globalization;

using SimWorld.God.View;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// A stand-in player who reads the age's own conditions and sets the research they name
    /// (<c>--suite arc --research follow</c>). By design the town does not chase its own era's asks by itself
    /// (<see cref="ResearchAgenda.AsksOfTheAge"/>, engagement design call P2): the condition card and the stall
    /// letter name the research, and putting the scholars on it is the player's call. An arc run with nobody at
    /// the controls therefore measures a town whose player never reads that card. In the 900-day arc of
    /// 2026-12-18 that cost the slow seeds most of a century: one Classical town waited 150 days for Iron while
    /// its age asked for iron, and every town reached Electricity, which its age's grid waits on, only after a
    /// dozen cheaper projects. This answers the one question that leaves open: does a player who does only
    /// what the card says get through the ages in time?
    ///
    /// <para/>Every <see cref="Every"/> days, when the project under way is not one the age waits on and one
    /// that is can start now, it sets the cheapest such project through the god's own command
    /// (<see cref="GodCommands.SetResearchProject"/>), exactly as a player tapping the named research would.
    /// It decides nothing else, issues no edict and seats no extra scholar.
    /// </summary>
    internal sealed class ResearchStandIn
    {
        public const int Every = 5;

        private readonly List<string> log = new List<string>();
        private int printedThrough;

        public void DayTick(int day)
        {
            if (day % Every != 0) return;
            HashSet<ResearchProjectDef> asks = ResearchAgenda.AsksOfTheAge();
            if (asks.Count == 0) return;
            ResearchManager manager = Find.ResearchManager;
            ResearchProjectDef? current = manager.CurrentProj;
            if (current != null && asks.Contains(current)) return;

            ResearchProjectDef? best = null;
            foreach (ResearchProjectDef p in asks)
            {
                if (!p.CanStartNow) continue;
                if (best == null || Priced(p) < Priced(best)
                    || (Priced(p) == Priced(best) && string.CompareOrdinal(p.defName, best.defName) < 0))
                {
                    best = p;
                }
            }
            if (best == null) return;
            GodCommandResult result = GodCommands.SetResearchProject(best.defName);
            if (result.Outcome == GodCommandOutcome.Done)
            {
                log.Add("d" + day.ToString(CultureInfo.InvariantCulture) + " research " + best.defName
                    + " (the age waits on it; was " + (current?.defName ?? "nothing") + ")");
            }
        }

        private static float Priced(ResearchProjectDef p) => p.baseCost * EraPacing.CostFactorFor(p);

        /// <summary>The changes since the last sample, for the sample block.</summary>
        public string Line()
        {
            string text = "research stand-in: " + (log.Count == printedThrough ? "no change" : string.Join("; ", log.GetRange(printedThrough, log.Count - printedThrough)));
            printedThrough = log.Count;
            return text;
        }

        public string Summary() => "Research stand-in, every change:\n" + (log.Count == 0 ? "  none" : "  " + string.Join("\n  ", log));
    }
}
