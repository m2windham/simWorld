using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Director;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Thoughts;

namespace SimWorld.Quests
{
    /// <summary>
    /// Adds a <see cref="QuestPart_Omen"/> gated on the current in-signal: the omen Quest_Omen exists to send
    /// (backlog 108). Refuses to run once the town has learned <see cref="SignsDefOf.ScientificMethod"/>: the
    /// chronicles stopped recording omens when learning took them over. Halley's prediction of his comet's return
    /// (1705) is the turn in real life: a comet became a thing to be calculated, not read. The quest's own
    /// rootMaxPoints already keeps it to small, early towns; this makes the end of omens a fact of the town's
    /// learning rather than of its size.
    /// </summary>
    public sealed class QuestNode_Omen : QuestNode
    {
        protected override bool TestRunInt(Slate slate) => !QuestPart_Omen.LearningHasTakenOver();

        protected override void RunInt()
        {
            QuestGen.AddPart(new QuestPart_Omen { inSignal = CurrentInSignal });
        }
    }

    /// <summary>
    /// A real sign, read by the people according to their own fortunes, with a small mood memory for everyone
    /// (backlog 108: "An omen letters say nothing").
    ///
    /// <para/><b>What this replaces.</b> A letter reading "The chronicle records a strange omen." with nothing
    /// behind it: no sign named, no reading, no effect.
    ///
    /// <para/><b>The real-life rule.</b> Omens were real signs (comets, blood moons, white stags, a swarm of bees on
    /// a doorpost, a two-headed snake: Livy's prodigy lists are full of them), and how people read them followed
    /// their fortunes rather than the sign. The comet of 1066 was doom to Harold's England and a promise to
    /// William's Normans. So the sign is drawn, and the reading is the town's: ill if someone died in the last
    /// fortnight (<see cref="GriefDays"/>), if anyone is going hungry, or if spirits are low (the town's mean mood
    /// below its mean break threshold); good otherwise. The memory follows the reading. Once the town knows
    /// <see cref="SignsDefOf.Astronomy"/>, a blood moon is a lunar eclipse and no longer a sign, so it drops out.
    /// </summary>
    public sealed class QuestPart_Omen : QuestPart
    {
        /// <summary>How far back a death colours the reading: a fortnight.</summary>
        public const int GriefDays = 15;

        private const string StreamName = "Omen";

        /// <summary>The sign drawn, by its key in <see cref="Signs"/>; empty until the part wakes.</summary>
        public string sign = "";

        /// <summary>Whether the people read it as ill.</summary>
        public bool ill;

        /// <summary>One real sign and its two readings.</summary>
        public sealed class Sign
        {
            public Sign(string key, string label, string seen, string illReading, string goodReading, bool inTheSky)
            {
                Key = key;
                Label = label;
                Seen = seen;
                IllReading = illReading;
                GoodReading = goodReading;
                InTheSky = inTheSky;
            }

            public string Key { get; }
            public string Label { get; }
            public string Seen { get; }
            public string IllReading { get; }
            public string GoodReading { get; }

            /// <summary>A sign astronomy explains away (an eclipse of the moon).</summary>
            public bool InTheSky { get; }
        }

        /// <summary>The signs, in a fixed order so the draw is stable.</summary>
        public static readonly IReadOnlyList<Sign> Signs = new[]
        {
            new Sign("Comet", "a comet",
                "A comet hung in the evening sky for nine nights, its tail streaming behind it.",
                "a broom sweeping the town's luck away", "a torch carried ahead of the town", false),
            new Sign("BloodMoon", "a blood moon",
                "The full moon rose the colour of blood and stayed so half the night.",
                "the sky bleeding for what is to come", "a price already paid on the town's behalf", true),
            new Sign("WhiteStag", "a white stag",
                "A white stag stood at the edge of the clearing at dawn, watched the camp, and was gone.",
                "a spirit come to count the dead", "the land itself welcoming them", false),
            new Sign("TwoHeadedSnake", "a two-headed snake",
                "A snake with two heads was found by the water, each head trying to go its own way.",
                "a thing at war with itself, as the town will be", "twice the luck, and a strange gift", false),
            new Sign("Bees", "a swarm of bees",
                "A swarm of bees settled on a doorpost in the middle of the town and would not be moved.",
                "a sign that the house will empty", "a sign of plenty and many hands", false),
            new Sign("Lightning", "lightning from a clear sky",
                "Lightning split the tallest tree by the town out of a clear sky, with no rain at all.",
                "the sky's anger aimed at them", "the sky choosing them out of all the land", false),
            new Sign("Ravens", "ravens over the town",
                "Ravens circled the town from first light to dusk and never landed.",
                "carrion birds that know where the dead will be", "messengers keeping watch over them", false),
        };

        /// <summary>Whether the town has learned enough that the chronicle no longer records omens.</summary>
        public static bool LearningHasTakenOver()
        {
            Research.ResearchProjectDef? method = SignsDefOf.ScientificMethod;
            return method != null && Find.ResearchManager != null && Find.ResearchManager.IsFinished(method);
        }

        public override void Enable(Signal signal)
        {
            base.Enable(signal);
            CivilizationTarget? civ = QuestCivilization.Current;
            List<Pawn> people = Townsfolk.Living(civ);
            int now = Find.TickManager.TicksGame;

            RandomStream rand = NamedRand.For(StreamName + "|" + now.ToString(CultureInfo.InvariantCulture));
            List<Sign> pool = SignsNow();
            Sign drawn = pool[rand.Range(0, pool.Count)];
            sign = drawn.Key;

            string? cause = IllFortune(people, now);
            ill = cause != null;
            ThoughtDef memory = ill ? SignsDefOf.OmenIll : SignsDefOf.OmenGood;
            Townsfolk.Grant(people, memory);

            // The chronicle keeps the sign and its reading, not "Quest offered: An omen" (backlog 93).
            Find.Storyteller?.RecordChronicle(ChronicleLine(drawn, ill));
            Find.LetterStack?.ReceiveLetter(
                "An omen: " + drawn.Label,
                Text(drawn, cause, memory),
                ill ? LetterDefOf.NegativeEvent : LetterDefOf.PositiveEvent);
        }

        /// <summary>The signs that still count as signs to this town: all of them, less the sky's that astronomy
        /// has explained.</summary>
        public static List<Sign> SignsNow()
        {
            bool astronomy = IncidentWorker_Eclipse.Foretold();
            return Signs.Where(s => !(astronomy && s.InTheSky)).ToList();
        }

        /// <summary>
        /// Why the town would read a sign as ill, in the letter's words, or null when its fortunes are good: a
        /// death within <see cref="GriefDays"/>, anyone going hungry, or spirits low. First that applies wins.
        /// </summary>
        public static string? IllFortune(IReadOnlyList<Pawn> people, int now)
        {
            int deaths = RecentDeaths(now);
            if (deaths == 1) return "So soon after a death";
            if (deaths > 1) return "With " + deaths.ToString(CultureInfo.InvariantCulture) + " dead in the last fortnight";

            if (people.Any(p => p.needs?.food != null
                    && (p.needs.food.CurCategory == Needs.HungerCategory.Starving
                        || p.needs.food.CurCategory == Needs.HungerCategory.UrgentlyHungry)))
            {
                return "With hunger in the town";
            }

            var moods = people.Where(p => p.needs?.mood != null).ToList();
            if (moods.Count > 0)
            {
                float mood = moods.Average(p => p.needs!.mood!.CurLevel);
                float threshold = moods.Average(p => p.MentalBreakThreshold);
                if (mood < threshold) return "With spirits as low as they are";
            }
            return null;
        }

        private static int RecentDeaths(int now)
        {
            Storyteller? teller = Find.Storyteller;
            if (teller == null) return 0;
            int since = now - GriefDays * GenDate.TicksPerDay;
            int count = 0;
            IReadOnlyList<ChronicleEntry> chronicle = teller.Chronicle;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                if (chronicle[i].tick < since) break;
                if (chronicle[i].incidentDefName == "Death") count++;
            }
            return count;
        }

        /// <summary>The chronicle's line: "Omen: ravens over the town, read as an ill sign."</summary>
        public static string ChronicleLine(Sign drawn, bool ill) =>
            OmenCategory + ": " + drawn.Label + ", read as " + (ill ? "an ill" : "a good") + " sign.";

        /// <summary>The chronicle kind an omen's line is written under; routine for the curator, since omens come every
        /// few weeks and the first one says nothing about the run (<see cref="MomentCurator.RoutineCategories"/>).</summary>
        public const string OmenCategory = "Omen";

        /// <summary>The letter: the sign as seen, how the people read it and why, and what it does to them.</summary>
        public static string Text(Sign drawn, string? illCause, ThoughtDef memory)
        {
            string mood = IncidentWorker_Eclipse.MoodWords(memory);
            if (illCause != null)
            {
                return drawn.Seen + " " + illCause + ", the people read it as " + drawn.IllReading
                    + ", and go about their work under it for a day or two (" + mood + ").";
            }
            return drawn.Seen + " With the town fed and well, the people read it as " + drawn.GoodReading
                + ", and go about their work the lighter for a day or two (" + mood + ").";
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref sign, "sign", "");
            Scribe_Values.Look(ref ill, "ill");
        }
    }
}
