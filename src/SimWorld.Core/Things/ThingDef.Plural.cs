using System.Globalization;

namespace SimWorld.Defs
{
    public partial class ThingDef
    {
        /// <summary>
        /// The label for more than one, where English does not take the regular ending or the good is counted
        /// although it stacks ("eggs", "chunks of granite"). RimWorld keeps the same field on its kinds
        /// (<c>PawnKindDef.labelPlural</c>) and pluralises a thing's label by rule when it counts one.
        /// </summary>
        public string? labelPlural;

        /// <summary>
        /// The label for exactly one, where <see cref="Def.label"/> is itself plural ("granite blocks" names the
        /// stack; one of them is "a granite block"). No RimWorld counterpart: its English worker writes
        /// "granite blocks x1". A letter read "paid ... 1 granite blocks".
        /// </summary>
        public string? labelSingular;

        /// <summary>
        /// The label for <paramref name="count"/> of this good, as a trader or a clerk would say it: "1 knife",
        /// "4 great bows", "1 granite block", "40 granite blocks", but "40 cloth", "84 bronze", "332 silver".
        /// A good that comes one to a stack (weapons, clothes) is counted and takes the regular plural; a good
        /// that stacks is measured, a mass noun, and keeps its label, unless content gives it a plural of its own.
        /// </summary>
        public string LabelFor(int count)
        {
            string name = label ?? defName;
            if (count == 1) return labelSingular ?? name;
            if (labelPlural != null) return labelPlural;
            return stackLimit <= 1 && labelSingular == null ? LabelPlural.Of(name) : name;
        }

        /// <summary>"4 great bows", "1 granite block", "40 cloth": the count and <see cref="LabelFor"/>.</summary>
        public string CountedLabel(int count) => count.ToString(CultureInfo.InvariantCulture) + " " + LabelFor(count);
    }
}
