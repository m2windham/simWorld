using System.Collections.Generic;
using System.Linq;
using System.Text;

using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// A disease that strikes several people of one settlement at once, because they shared its source (lane L7,
    /// boredom C4): cholera, which came from the water. One person falling ill of it would be the wrong story;
    /// London's Broad Street outbreak (1854) took hundreds within days of each other, all of whom had drawn from
    /// the same pump. Picks the settlement of one candidate, then strikes about one in
    /// <see cref="PeoplePerVictim"/> of its people who are not already ill with it, at least one and at most
    /// <see cref="MaxVictims"/>, and says so in one letter.
    /// </summary>
    public sealed class IncidentWorker_DiseaseOutbreak : IncidentWorker
    {
        /// <summary>About one in this many drink from the bad source. Not sourced; a town-sized share.</summary>
        public const int PeoplePerVictim = 8;

        public const int MaxVictims = 5;

        protected override bool CanFireNowSub(IncidentParms parms) =>
            def.diseaseIncident != null && Candidates(parms.target).Any();

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            HediffDef? disease = def.diseaseIncident;
            if (disease == null) return false;
            List<Pawn> all = Candidates(parms.target).ToList();
            if (all.Count == 0) return false;
            Pawn first = all[Rand.Range(0, all.Count)];
            World.Settlement? home = SettlementOf(first);
            List<Pawn> pool = home == null ? new List<Pawn> { first }
                : all.Where(p => home.Citizens.Contains(p)).ToList();
            int count = System.Math.Min(MaxVictims, System.Math.Max(1, (home?.Citizens.Count ?? 1) / PeoplePerVictim));
            var struck = new List<Pawn> { first };
            pool.Remove(first);
            while (struck.Count < count && pool.Count > 0)
            {
                Pawn next = pool[Rand.Range(0, pool.Count)];
                pool.Remove(next);
                struck.Add(next);
            }

            foreach (Pawn pawn in struck)
            {
                Hediff hediff = pawn.health.AddHediff(disease);
                hediff.sourceIncident = def.defName;
            }
            SendLetter(struck, disease, home);
            return true;
        }

        private IEnumerable<Pawn> Candidates(IIncidentTarget target)
        {
            HediffDef? disease = def.diseaseIncident;
            if (disease == null) return Enumerable.Empty<Pawn>();
            return target.PlayerPawnsForStoryteller.Where(p => !p.Dead && !p.HasHediff(disease));
        }

        private static World.Settlement? SettlementOf(Pawn pawn)
        {
            World.World? world = Find.World;
            if (world == null) return null;
            foreach (World.WorldObject obj in world.worldObjects)
            {
                if (obj is World.Settlement settlement && settlement.Citizens.Contains(pawn)) return settlement;
            }
            return null;
        }

        /// <summary>The letter: who, where, what it is and what helps.</summary>
        public static string LetterText(IReadOnlyList<Pawn> struck, HediffDef disease, World.Settlement? home)
        {
            var sb = new StringBuilder();
            string names = struck.Count == 1 ? struck[0].Label
                : string.Join(", ", struck.Take(struck.Count - 1).Select(p => p.Label)) + " and " + struck[^1].Label;
            string place = home == null || string.IsNullOrEmpty(home.name) ? "" : " in " + home.name;
            sb.Append(names).Append(struck.Count == 1 ? " has" : " have").Append(" fallen ill with ")
                .Append(disease.label ?? disease.defName).Append(place).Append(", all on the same day.");
            if (!string.IsNullOrEmpty(disease.description)) sb.Append(' ').Append(disease.description);
            return sb.ToString();
        }

        private static void SendLetter(List<Pawn> struck, HediffDef disease, World.Settlement? home)
        {
            string label = "Outbreak: " + (disease.label ?? disease.defName);
            Letter? letter = Find.LetterStack?.ReceiveLetter(label, LetterText(struck, disease, home), LetterDefOf.ThreatBig,
                struck.Select(p => p.GetUniqueLoadID()).ToList());
            if (letter != null && home != null) letter.location = new EventLocation(home.tile);
        }
    }
}
