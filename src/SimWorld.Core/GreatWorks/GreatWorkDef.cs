using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Thoughts;

namespace SimWorld.GreatWorks
{
    /// <summary>
    /// A great work a town may raise once it reaches <see cref="minEra"/>: a wonder built in
    /// <see cref="stages"/>, each needing its own materials and its own builder-days, over many seasons.
    ///
    /// <para/><b>The RimWorld mechanic.</b> RimWorld's ship is the colony's one optional, very long project:
    /// research, then a set of expensive parts, then launch, which ends the story and shows it. The problem it
    /// solves is a goal for a colony that has stopped being in danger: something to spend the late game on.
    ///
    /// <para/><b>Across the eras.</b> One settlement rising through eight ages has its own answer, older than
    /// any ship: the cathedral, the pyramid, the great temple. Real ones took generations (cathedrals 50 to 200
    /// years), went up in stages (foundations, walls, the roof or spire), stopped in famine, frost and war, and
    /// were paid for by the town's own stores and the hands it could spare. So this is not a building a
    /// builder finishes in an afternoon: it is a project the town feeds from its stores and its idle hands for a
    /// large share of the remaining arc, and finishing it is one way the town's story may end well.
    /// </summary>
    public class GreatWorkDef : Def
    {
        /// <summary>The first age in which the town may start it.</summary>
        public EraDef? minEra;

        /// <summary>What stands on the site before the first stage is done: staked ground.</summary>
        public ThingDef? siteDef;

        /// <summary>The site's footprint in cells.</summary>
        public int width = 5;

        public int height = 5;

        /// <summary>The stages, in building order. The last one's building is the finished work.</summary>
        public List<GreatWorkStage> stages = new List<GreatWorkStage>();

        /// <summary>The memory everyone in town gains when it is finished.</summary>
        public ThoughtDef? finishedThought;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (minEra == null) yield return "great work has no minEra";
            if (siteDef == null) yield return "great work has no siteDef";
            if (stages.Count == 0) yield return "great work has no stages";
            for (int i = 0; i < stages.Count; i++)
            {
                GreatWorkStage s = stages[i];
                if (s.building == null) yield return "stage " + i + " has no building";
                if (s.builderDays <= 0f) yield return "stage " + i + " needs no work";
                for (int m = 0; m < s.materials.Count; m++)
                {
                    if (s.materials[m].things.Count == 0 || s.materials[m].count <= 0) yield return "stage " + i + " material " + m + " is empty";
                }
            }
        }
    }

    /// <summary>One stage of a great work: what it is called, what stands when it is done, and its cost.</summary>
    public class GreatWorkStage
    {
        /// <summary>Plain name for the player: "foundations", "walls", "crown".</summary>
        public string label = "";

        /// <summary>What stands on the site once this stage is done.</summary>
        public ThingDef? building;

        /// <summary>What the town must hand over before work on the stage can start.</summary>
        public List<GreatWorkMaterial> materials = new List<GreatWorkMaterial>();

        /// <summary>Builder-days of work (<see cref="GreatWorkTuning.HoursPerBuilderDay"/> hours each, at an
        /// ordinary builder's pace).</summary>
        public float builderDays;
    }

    /// <summary>One material a stage needs: any of <see cref="things"/>, <see cref="count"/> in all. A rough
    /// stone in <see cref="rough"/> counts as <see cref="GreatWorkTuning.BlocksPerChunk"/> cut ones.</summary>
    public class GreatWorkMaterial
    {
        /// <summary>Plain name for the player: "stone", "wood".</summary>
        public string label = "";

        public List<ThingDef> things = new List<ThingDef>();

        /// <summary>Rough stone that a mason dresses on site; each counts as several cut blocks.</summary>
        public List<ThingDef> rough = new List<ThingDef>();

        public int count;
    }
}
