using SimWorld.Defs;
using SimWorld.Letters;

namespace SimWorld.Factions
{
    /// <summary>
    /// The defs <see cref="PeaceOffers"/> binds to. Its own class rather than lines in a shared DefOf (CLAUDE.md, "add a
    /// file rather than edit a shared one"): <c>DefOfHelper</c> binds every <c>[DefOf]</c> type.
    /// </summary>
    [DefOf]
    public static class PeaceOfferDefOf
    {
        /// <summary>The choice letter a rival's envoys arrive as (<c>Letters_PeaceOffer.xml</c>).</summary>
        public static LetterDef PeaceOffer = null!;
    }
}
