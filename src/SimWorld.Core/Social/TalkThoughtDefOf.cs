using SimWorld.Defs;
using SimWorld.Thoughts;

namespace SimWorld.Social
{
    /// <summary>The mood a good conversation leaves behind (backlog 23), bound apart from
    /// <see cref="SocialThoughtDefOf"/> because it is a plain mood memory, not a social one: it names nobody.</summary>
    [DefOf]
    public static class TalkThoughtDefOf
    {
        public static ThoughtDef HadGoodTalk = null!;
    }
}
