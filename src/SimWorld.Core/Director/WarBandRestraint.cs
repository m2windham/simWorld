using System;
using System.Collections.Generic;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// A people too bled to take a town that fights back keeps its men at home (round 4 engagement review).
    ///
    /// <para/><b>What was wrong.</b> A raid is mustered at the size taking the town would want (RaidStrategy points,
    /// sized by the people who can fight back since backlog 136) and then held to what the raiding people can field
    /// (<see cref="WarBand.HoldToBand"/>). Nothing asked whether what was left was worth sending. On round 4's
    /// hands-off seed 99 Red Tribe raided Bramblemarsh seventeen times in 300 days, losing three to six men each time,
    /// and its war parties shrank from eleven to three against a town of thirty: "3 came, seen coming. Every one of
    /// them fell. We lost nobody." Raid after raid that weighed nothing, which the blind reviewers scored as the
    /// game's dullest stretch.
    ///
    /// <para/><b>The real-world shape.</b> Raiders wanted plunder and came home; a war band did not march on a
    /// village that had just broken its last two bands with a third of the men it would take. A bled people kept to
    /// its own grazing until its boys were grown, raided someone weaker, or came to terms. So when a people can field
    /// less than <see cref="MinShareOfMuster"/> of the war party the storyteller mustered, an ordinary raid stays home,
    /// and the town is told once, the first time, that the people it beat has too few men left to come against it
    /// (the payoff for having beaten them, Doug's "better at defending themselves", Nov 30). The word is said again
    /// only after that people has sent a whole war party again. A reprisal, a war campaign or a party already seen
    /// on the road still comes: those are vows and marches, not a raid looking for easy plunder. Outlaws are a robber
    /// band, held to their own cap (<see cref="OutlawBand"/>), and are not asked.
    ///
    /// <para/>SimWorld's own rule, not RimWorld's, whose raiders have no home to run short of men. The share is
    /// judgement, pinned by tests on behaviour. No draw.
    /// </summary>
    public sealed class WarBandRestraint : IExposable
    {
        /// <summary>A raiding people stays home when it can field less than this share of the party it mustered.</summary>
        public const float MinShareOfMuster = 0.5f;

        /// <summary>The peoples the town has been told are too few to come, by <c>GetUniqueLoadID</c>.</summary>
        private List<string> told = new List<string>();

        /// <summary>Whether a people that mustered <paramref name="mustered"/> and can send <paramref name="fielded"/>
        /// of them is too few to come.</summary>
        public static bool TooFew(int mustered, int fielded) => mustered > 0 && fielded < MinShareOfMuster * mustered;

        /// <summary>Whether the town has been told that <paramref name="faction"/> is too few to come, and has not
        /// seen a whole war party from it since.</summary>
        public bool Told(Faction faction) => faction != null && told.Contains(faction.GetUniqueLoadID());

        /// <summary><paramref name="faction"/> kept its men home: tells the town once (a chronicle line and a letter)
        /// until that people fields a whole war party again. Returns whether it told.</summary>
        public bool Notify_KeptHome(Faction faction, int fielded, int mustered)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            string id = faction.GetUniqueLoadID();
            if (told.Contains(id)) return false;
            told.Add(id);
            string text = faction.name + " can send about " + fielded + " fighting men, and taking a town like ours"
                + " would want " + mustered + " or more. They will not raid us for plunder until their numbers have grown;"
                + " a vow of revenge or a war can still bring them, and they may still snatch someone on the roads.";
            Find.Storyteller?.RecordChronicle("Too few to come: " + faction.name + " has too few fighting men left to raid us.");
            Find.LetterStack?.ReceiveLetter("Too few to come: " + faction.name, text, LetterDefOf.PositiveEvent);
            return true;
        }

        /// <summary><paramref name="faction"/> sent a whole war party: the next time it runs short, the town is told again.</summary>
        public void Notify_Fielded(Faction faction)
        {
            if (faction == null) return;
            told.Remove(faction.GetUniqueLoadID());
        }

        public void ExposeData()
        {
            List<string>? list = told;
            Scribe_Collections.Look(ref list, "told", LookMode.Value);
            told = list ?? new List<string>();
        }
    }
}
