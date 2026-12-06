using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Thoughts;

namespace SimWorld.Pawns
{
    /// <summary>
    /// What can go wrong at a birth (backlog 20): the child born dead, or the mother lost. Rolled once per birth
    /// by <see cref="FamilyManager.ProcessBirths"/>, after the birth itself has been rolled, so it changes nothing
    /// about how often a couple has children and only what comes of it.
    ///
    /// <para/><b>Why this exists.</b> Before it, the Bronze-age <c>Midwifery</c> research promised to turn "a
    /// dangerous moment into a survivable one" and there was no danger for it to lower: every birth in every era
    /// was safe. For most of history it was not. Childbirth was among the commonest ways a young woman died, and
    /// what brought it down is a clean three-step story that maps onto this port's eras.
    ///
    /// <para/><b>The record the numbers follow</b> (deaths per 100,000 births):
    /// <list type="bullet">
    /// <item><description>About 900-1,000 before trained midwives: Sweden in 1750 (Högberg, <i>Am J Public
    /// Health</i> 2004) and England in the seventeenth and eighteenth centuries (Loudon, <i>Death in
    /// Childbirth</i>, 1992). Read here as 1% of births, <see cref="PreModernMaternalDeathChance"/>.</description></item>
    /// <item><description>Trained midwives roughly halved it before antisepsis was known (Sweden's licensed
    /// midwives, nineteenth century). <c>Midwifery</c>, x0.5.</description></item>
    /// <item><description>Childbed fever was about half of what was left, and clean hands cut it: Semmelweis's
    /// clinic in Vienna fell from about 10% to under 2% in 1847, and antiseptic obstetrics took Sweden to about
    /// 230 by 1900. <c>Antiseptics</c>, x0.5.</description></item>
    /// <item><description>Sulfonamides (1937), penicillin, blood transfusion and a safe caesarean took England
    /// and Wales from about 400 in the mid-1930s to under 100 by 1950 (Loudon). <c>Biochemistry</c>, x0.25.
    /// </description></item>
    /// </list>
    /// So 1% in the Stone Age, 0.5% once midwifery is known, 0.25% with antisepsis, about 0.06% with modern
    /// obstetrics, never zero. Stillbirth follows the same steps more gently, from about 4% of births
    /// (<see cref="PreModernStillbirthChance"/>; England and Wales still stood near 4% in the 1920s) down to
    /// about 1.5%. Each factor is this port's own reading of that record, not a measured number, and
    /// <c>ChildbirthRiskTests</c> pins the shape (each step safer, never safe) rather than these literals.
    ///
    /// <para/><b>Not ported from RimWorld.</b> Biotech's childbirth is a ritual whose quality comes from the
    /// doctor's skill and the room; this port has no labour, no ritual and no pregnancy, only a birth rolled once
    /// a year. The lever kept is the one the arc needs: what the civilization knows. A town that researches
    /// Midwifery early buys its mothers safer births, and the player feels the ages change.
    /// </summary>
    public static class ChildbirthRisk
    {
        /// <summary>The chance a mother dies giving birth in a civilization that knows nothing of midwifery:
        /// 1%, about 1,000 per 100,000 births. See the class doc.</summary>
        public const float PreModernMaternalDeathChance = 0.01f;

        /// <summary>The chance a child is born dead with no midwifery known: 4%. See the class doc.</summary>
        public const float PreModernStillbirthChance = 0.04f;

        /// <summary>The chance, given what the civilization knows now, that the mother is lost.</summary>
        public static float MaternalDeathChance() => PreModernMaternalDeathChance * MedicalPractice.MaternalDeathFactor();

        /// <summary>The chance, given what the civilization knows now, that the child is born dead.</summary>
        public static float StillbirthChance() => PreModernStillbirthChance * MedicalPractice.StillbirthFactor();

        /// <summary>Which of a couple bore the child: the woman, or null if neither is one (never, since this
        /// port's marriages pair opposite genders, but a birth is not refused for it).</summary>
        public static Pawn? MotherOf(Pawn a, Pawn b)
        {
            if (a.gender == Gender.Female) return a;
            if (b.gender == Gender.Female) return b;
            return null;
        }
    }

    /// <summary>The parents' grief for a stillborn child. Its own <c>[DefOf]</c> class, per <c>CLAUDE.md</c>.</summary>
    [DefOf]
    public static class ChildbirthThoughtDefOf
    {
        /// <summary>A child of ours was born dead (<see cref="FamilyManager.ProcessBirths"/>).</summary>
        public static ThoughtDef Stillbirth = null!;
    }
}
