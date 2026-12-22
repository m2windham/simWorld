using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// An accident at the works, the Industrial age's own danger (round 6 blind review: Boredom, Tension; engagement
    /// blueprint Boredom C4, "each era brings its own incidents").
    ///
    /// <para/><b>What was wrong.</b> A town in the Industrial age met the same weather, flu and caravans as a band in
    /// its first year. The blind reviewers' dullest stretches were the long Industrial ages (170 to 400 days in round
    /// 6), when nothing that happened belonged to the age the town was living in.
    ///
    /// <para/><b>The real-world shape.</b> The mill towns paid for the machines in hands. Boilers burst, driving belts
    /// snapped, loads fell from cranes, and the people at the machines were scalded, cut and crushed; the factory
    /// inspectors' reports of the 1830s and 1840s are full of it, and the worst came late in long shifts when hands
    /// were tired. The Ten Hours Act of 1847 shortened the day, and with it the toll. So once the town is in the
    /// Industrial age (the incident's <c>minEra</c>), an accident now and then hurts one to three grown workers
    /// (<see cref="Victims"/>): a wound from the health system's own damage, dressed on the spot, that heals or
    /// festers like any other. Under the ten-hour day (<see cref="WorksAccidentDefOf.FactoryActs"/>) half of them
    /// (<see cref="NearMissShareUnderTenHourDay"/>) are near misses that hurt nobody, and the letter says why; without
    /// it the letter names the ten-hour day as the lever. The Information age's safety rules end it (the incident's
    /// <c>maxEra</c>), as cholera's end with sanitation.
    ///
    /// <para/>SimWorld's own incident, not RimWorld's. The numbers are judgement (UNSOURCED), pinned by tests on
    /// behaviour. Draws from the ambient stream, as every incident's own rolls do.
    /// </summary>
    public sealed class IncidentWorker_WorksAccident : IncidentWorker
    {
        public const string Label = "Accident at the works";

        public const string NearMissLabel = "A near miss at the works";

        /// <summary>Under the ten-hour day, this share of accidents hurt nobody: rested hands are quick ones.</summary>
        public const float NearMissShareUnderTenHourDay = 0.5f;

        /// <summary>The fewest grown workers a town needs before the works can hurt any of them.</summary>
        public const int MinWorkers = 6;

        /// <summary>The age from which a person works the machines.</summary>
        public const int WorkingAge = 16;

        /// <summary>Wound strength, the same band a posse's riders come home with.</summary>
        public static readonly FloatRange WoundDamage = new FloatRange(6f, 14f);

        /// <summary>The people the most recent firing hurt (empty for a near miss).</summary>
        public List<Pawn> LastHurt { get; } = new List<Pawn>();

        /// <summary>Whether the most recent firing was a near miss.</summary>
        public bool LastNearMiss { get; private set; }

        protected override bool CanFireNowSub(IncidentParms parms) =>
            Workers(parms.target as CivilizationTarget).Count >= MinWorkers;

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (parms == null) throw new ArgumentNullException(nameof(parms));
            var civ = parms.target as CivilizationTarget;
            List<Pawn> workers = Workers(civ);
            if (workers.Count < MinWorkers) return false;
            LastHurt.Clear();
            LastNearMiss = false;
            if (Ablation.IsDisabled(def?.defName)) return true;

            Mishap mishap = Mishaps[Rand.Range(0, Mishaps.Length)];
            string place = RefugeeTerms.PlaceLabel(civ?.Seat);
            bool tenHourDay = TenHourDay();
            if (tenHourDay && Rand.Chance(NearMissShareUnderTenHourDay))
            {
                LastNearMiss = true;
                Find.LetterStack?.ReceiveLetter(NearMissLabel, NearMissText(mishap, place, tenHourDay: true), LetterDefOf.NeutralEvent);
                return true;
            }

            int count = Victims(workers.Count);
            var hurtNames = new List<string>();
            for (int i = 0; i < count && workers.Count > 0; i++)
            {
                int pick = Rand.Range(0, workers.Count);
                Pawn p = workers[pick];
                workers.RemoveAt(pick);
                var stream = new RandomStream(Rand.Int);
                if (AwayFromHome.Wound(p, mishap.Damage, Rand.Range(WoundDamage.min, WoundDamage.max), stream))
                {
                    LastHurt.Add(p);
                    hurtNames.Add(p.Label);
                }
            }
            if (hurtNames.Count == 0)
            {
                // Nothing landed: the hands got clear this time, whatever the hours.
                LastNearMiss = true;
                Find.LetterStack?.ReceiveLetter(NearMissLabel, NearMissText(mishap, place, tenHourDay: false), LetterDefOf.NeutralEvent);
                return true;
            }

            Find.Storyteller?.RecordChronicle(Label + ": " + AwayFromHome.Names(hurtNames) + " " + mishap.Chronicle
                + " at " + place + ".");
            Find.LetterStack?.ReceiveLetter(Label, Text(mishap, place, hurtNames, tenHourDay), LetterDefOf.NegativeEvent);
            return true;
        }

        /// <summary>One worker hurt in a town of up to thirty, two up to sixty, three past that.</summary>
        public static int Victims(int workers) => Math.Max(1, Math.Min(3, 1 + workers / 30));

        /// <summary>Grown, living, on their feet: the people who would be at the machines.</summary>
        public static List<Pawn> Workers(CivilizationTarget? civ)
        {
            var workers = new List<Pawn>();
            foreach (Pawn p in Townsfolk.Living(civ))
            {
                if (p.Downed || p.ageTracker == null || p.ageTracker.AgeBiologicalYears < WorkingAge) continue;
                workers.Add(p);
            }
            return workers;
        }

        /// <summary>Whether the ten-hour day stands.</summary>
        public static bool TenHourDay()
        {
            EdictDef? acts = WorksAccidentDefOf.FactoryActs;
            return acts != null && Find.God != null && Find.God.IsActive(acts);
        }

        /// <summary>What went wrong, and what it does to a person.</summary>
        public readonly struct Mishap
        {
            public Mishap(Func<DamageDef> damage, string what, string hurt, string chronicle)
            {
                damageOf = damage;
                What = what;
                Hurt = hurt;
                Chronicle = chronicle;
            }

            private readonly Func<DamageDef> damageOf;

            public DamageDef Damage => damageOf();

            /// <summary>"A boiler burst".</summary>
            public string What { get; }

            /// <summary>"scalded".</summary>
            public string Hurt { get; }

            /// <summary>"were scalded when a boiler burst".</summary>
            public string Chronicle { get; }
        }

        public static readonly Mishap[] Mishaps =
        {
            new Mishap(() => DamageDefOf.Burn, "A boiler burst", "scalded", "hurt when a boiler burst"),
            new Mishap(() => DamageDefOf.Cut, "A driving belt snapped and threw a worker into the machinery", "badly cut",
                "hurt in the machinery"),
            new Mishap(() => DamageDefOf.Blunt, "A load fell from the crane", "crushed under it", "hurt by a falling load"),
        };

        public static string Text(Mishap mishap, string place, IReadOnlyList<string> hurt, bool tenHourDay)
        {
            string text = mishap.What + " at the works in " + place + ", and " + AwayFromHome.Names(hurt)
                + (hurt.Count == 1 ? " was " : " were ") + mishap.Hurt + ". The wounds were dressed on the spot; "
                + (hurt.Count == 1 ? "it" : "they") + " may heal clean or go bad.";
            if (!tenHourDay)
            {
                text += "\n\nLong shifts at the machines wear hands down until they slip, and the mill towns lost people"
                    + " to it every year. A " + (WorksAccidentDefOf.FactoryActs?.label ?? "ten-hour day")
                    + " by law would mean fewer tired hands at the machines.";
            }
            return text;
        }

        /// <summary>The near miss's letter: under the ten-hour day it says why nobody was hurt; otherwise it was luck.</summary>
        public static string NearMissText(Mishap mishap, string place, bool tenHourDay) =>
            mishap.What.Replace("threw a worker into", "nearly threw a worker into") + " at the works in " + place
            + ", and the hands nearby got clear. "
            + (tenHourDay
                ? "Rested hands are quick ones: under the " + (WorksAccidentDefOf.FactoryActs?.label ?? "ten-hour day") + ", nobody was hurt."
                : "Nobody was hurt this time.");
    }

    /// <summary>The defs the works accident reads. Its own class, per CLAUDE.md ("add a file rather than edit a
    /// shared one").</summary>
    [DefOf]
    public static class WorksAccidentDefOf
    {
        /// <summary>The ten-hour day (Edicts_LateAges.xml).</summary>
        public static EdictDef FactoryActs = null!;

        /// <summary>The accident itself (Incidents_WorksAccident.xml).</summary>
        public static IncidentDef WorksAccident = null!;
    }
}
