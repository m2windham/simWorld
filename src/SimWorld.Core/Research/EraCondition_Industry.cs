using System.Collections.Generic;

using SimWorld.Defs;

namespace SimWorld.Research
{
    /// <summary>
    /// The town has made <see cref="count"/> of <see cref="things"/> at its own benches since its founding
    /// (<see cref="IndustryRecord.MadeCount"/>). The material milestone of an age: bronze cast for the bronze
    /// age, iron smelted for the age of iron, steel for the industrial one. Knowledge doesn't make an age,
    /// industry does (<c>docs/design/era-progression.md</c> §2, "Industry, not knowledge").
    ///
    /// <para/>Counts what was made, not what is held: steel goes into walls and guns as fast as it is smelted, and
    /// the age is the furnace, not the pile. Metal bought from a caravan does not count.
    /// </summary>
    public sealed class EraCondition_Made : EraCondition
    {
        public List<ThingDef> things = new List<ThingDef>();
        public int count = 50;

        /// <summary>How the thing was made, for the label ("smelted", "cast"). Content writes it.</summary>
        public string verb = "made";

        /// <summary>The material's name in the label ("steel"); defaults to the first thing's label.</summary>
        public string? label;

        public override EraConditionUnit Unit => EraConditionUnit.Made;

        public override float Target => count;

        public override float Current(EraConditionContext context)
        {
            int total = 0;
            for (int i = 0; i < things.Count; i++) total += context.Industry.MadeCount(things[i]);
            return total;
        }

        public override string Label =>
            count + " " + (label ?? (things.Count > 0 ? things[0].label ?? things[0].defName : "goods")) + " " + verb;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (things.Count == 0) yield return "EraCondition_Made: things is empty.";
        }
    }

    /// <summary>
    /// The town's grid has carried power for <see cref="days"/> days since its founding: a net that made power
    /// while something drew on it (<see cref="IndustryRecord.PoweredDays"/>). The first engine to turn is the
    /// industrial age's proof; a grid kept running for a season is the information age's foundation, since
    /// nothing electronic runs on a generator lit once.
    /// </summary>
    public sealed class EraCondition_PoweredDays : EraCondition
    {
        public float days = 15f;

        public override EraConditionUnit Unit => EraConditionUnit.PoweredDays;

        public override float Target => days;

        public override float Current(EraConditionContext context) => context.Industry.PoweredDays;

        public override string Label => "Power on the grid for " + days + " days";
    }
}
