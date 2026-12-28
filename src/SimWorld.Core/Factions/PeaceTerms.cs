using System;
using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>
    /// What a peace leaves behind beyond the end of the war itself: a season in which neither side raids or goes
    /// back to war, and relations lifted clear of open enmity. Applied by <see cref="DiplomacyActions.MakePeace"/>
    /// to every peace, the player's and the world's alike.
    ///
    /// <para/><b>Why.</b> <see cref="Faction.MakePeace"/> ends the war and adds
    /// <see cref="Faction.PeaceGoodwillChange"/> (20). A war usually stands near -100, so the peace left the two
    /// sides at about -80, still past the hostile line (-75): the border friction recorded "turned to open enmity"
    /// the next morning, and the same people raided two days after signing. Round 4 review, chaotic seed 101,
    /// four times in two runs: "Peace is negotiated and the very next day 'Feud: ... turned to open enmity'", and
    /// "Peace is made with Red Kin on d180, and a Red Kin war party is sighted on d182". A peace the player had to
    /// sue for bought nothing, so it was not a decision.
    ///
    /// <para/><b>Real-life analogue.</b> A peace treaty is followed by a period when both sides stand down and
    /// nobody expects a raid; relations stay cold, and old quarrels can sour them again, but over weeks, not
    /// overnight. Here the quarrels still run (<see cref="BorderFriction"/>), slowed by the truce the way a pact
    /// slows them, and they bring their own warnings before relations reach the line again.
    /// RimWorld has no war state and so no equivalent; both numbers are this port's own, unsourced.
    /// </summary>
    public static class PeaceTerms
    {
        /// <summary>How long a peace binds both sides not to raid or declare war, in days (one season).</summary>
        public const int TruceDays = 15;

        /// <summary>How far above the hostile line a peace leaves relations, at least.</summary>
        public const int MarginAboveHostile = 20;

        /// <summary>The goodwill a peace leaves relations at, at least.</summary>
        public const int MinGoodwillAfterPeace = BorderFriction.HostileGoodwill + MarginAboveHostile;

        /// <summary>Grants the truce, lifts goodwill to <see cref="MinGoodwillAfterPeace"/> where it is lower, and ends
        /// open enmity.</summary>
        public static void Apply(Faction a, Faction b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));
            a.GrantTruce(b, TruceDays * GenDate.TicksPerDay);
            int lift = MinGoodwillAfterPeace - a.GoodwillWith(b);
            if (lift > 0)
            {
                a.TryAffectGoodwillWith(b, lift, canSendMessage: false, canSendHostilityLetter: false, reason: "PeaceTerms");
            }
            // A Hostile relation stays Hostile until goodwill is back to 0 (Faction.KindAfterGoodwillChange); a peace
            // ends the enmity by its own meaning, so it says so rather than leaving relations cold but still at feud.
            a.EndHostilityWith(b, "PeaceTerms");
        }
    }
}
