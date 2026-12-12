using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>
    /// How the land quarrels between the player's people and one close neighbour stand (<see cref="BorderFriction"/>).
    /// Kept on the player's side of the <see cref="FactionRelation"/> and saved with it; values only.
    /// </summary>
    public sealed class BorderFrictionRecord : IExposable
    {
        /// <summary>Goodwill the quarrels have worn away that has not yet come to a whole point.</summary>
        public float carry;

        /// <summary>How far the player has been warned on the present slide: 0 not at all, 1 the first warning,
        /// 2 the last one (<see cref="BorderFriction.WarnGoodwill"/>, <see cref="BorderFriction.LastWarnGoodwill"/>),
        /// 3 (<see cref="BorderFriction.EnmityNoted"/>) once it reached open enmity.
        /// Falls back once relations recover past a warning by <see cref="BorderFriction.RewarnMargin"/>, so a later
        /// slide is warned again but a relation hovering on a line is not.</summary>
        public int warned;

        /// <summary>When an offer to pay for the harm was last made, or -1. One a month at most.</summary>
        public int lastOfferTick = -1;

        public void ExposeData()
        {
            Scribe_Values.Look(ref carry, "carry");
            Scribe_Values.Look(ref warned, "warned");
            Scribe_Values.Look(ref lastOfferTick, "lastOfferTick", -1);
        }

        public override string ToString() => "carry " + carry + ", warned " + warned + ", offer at " + lastOfferTick;
    }
}
