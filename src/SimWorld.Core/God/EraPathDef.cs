using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Thoughts;

namespace SimWorld.God
{
    /// <summary>
    /// One of the two or three civic paths an era offers when the civilization enters it (host ux-plan 2.5, core
    /// request C2): palace or warrior aristocracy in the Bronze age, law, letters or legions in the Classical. The
    /// town takes one for the whole era; the next era asks again. <see cref="EraPaths"/> holds which one stands.
    ///
    /// <para/><b>The RimWorld mechanic, and how the arc reshapes it.</b> The nearest relatives are an ideoligion's
    /// precepts, a standing rule the whole colony lives under that folds <c>statFactors</c> into every believer's
    /// stats, and the storyteller's choice letters, a question with a lapse. RimWorld asks its precept question
    /// once, when the ideoligion is founded. A settlement rising through eight eras meets a different question in
    /// each, so the question is asked again at every turn and what it is about changes with the age: how the
    /// first village feeds itself, who holds power in the Bronze age, what a classical state is for, who keeps a
    /// medieval town, what drives an industrial one.
    ///
    /// <para/><b>Only real levers.</b> Every field is read live by machinery the simulation already runs, never
    /// written into state: stats through <see cref="Stats.StatWorker"/> (<see cref="EdictStatUtility"/>), the
    /// edict slot count (<see cref="GodManager.EdictSlots"/>), the field the settlement sows
    /// (<see cref="Building.FarmingInitiative.FieldCellsWantedFor"/>), the quiet a beaten-off raid buys
    /// (<see cref="Director.RaidReputation"/>), research prices (<see cref="EraPacing.CostFactorFor"/>), what a
    /// caravan pays for ore (<see cref="Economy.MetalImport"/>) and a situational mood thought
    /// (<see cref="ThoughtWorker_UnderEraPath"/>). When the era turns the next path replaces it and nothing is
    /// left behind.
    /// </summary>
    public class EraPathDef : Def
    {
        /// <summary>The era that offers this path.</summary>
        public EraDef? era;

        /// <summary>The path the town takes when the player does not choose (<see cref="EraPaths"/>). Exactly one
        /// per era that offers paths; the content test checks it.</summary>
        public bool isDefault;

        /// <summary>Multipliers on the stats of every one of the civilization's people while the path stands, as
        /// <see cref="EdictDef.statFactors"/> (an ideoligion precept's <c>statFactors</c>). Only stats something
        /// reads belong here.</summary>
        public List<StatModifier> statFactors = new List<StatModifier>();

        /// <summary>Offsets on the same people's stats, as <see cref="EdictDef.statOffsets"/>.</summary>
        public List<StatModifier> statOffsets = new List<StatModifier>();

        /// <summary>A situational thought every citizen has while the path stands; its worker must be
        /// <see cref="ThoughtWorker_UnderEraPath"/>.</summary>
        public ThoughtDef? moodThought;

        /// <summary>Edicts that can be issued at once, added to the era's own count (<see cref="GodManager.EdictSlots"/>).</summary>
        public int edictSlotOffset;

        /// <summary>Multiplies the field the settlement keeps under the plough
        /// (<see cref="Building.FarmingInitiative.FieldCellsWantedFor"/>). 1 leaves it alone.</summary>
        public float fieldSizeFactor = 1f;

        /// <summary>Multiplies the quiet a beaten-off raid buys (<see cref="Director.RaidReputation"/>): a people
        /// known for its warriors is let alone longer. 1 leaves it alone.</summary>
        public float raidDeterrenceFactor = 1f;

        /// <summary>Multiplies the price of every research project (<see cref="EraPacing.CostFactorFor"/>).
        /// 1 leaves it alone.</summary>
        public float researchCostFactor = 1f;

        /// <summary>Multiplies what a caravan pays for a load of ore (<see cref="Economy.MetalImport"/>).
        /// 1 leaves it alone.</summary>
        public float importCostFactor = 1f;

        /// <summary>Whether this path changes any stat, so the stat pass can skip it cheaply.</summary>
        public bool ChangesStats => statFactors.Count > 0 || statOffsets.Count > 0;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (era == null) yield return "era is required: a path belongs to the era that offers it.";
            if (moodThought != null && !moodThought.IsSituational)
            {
                yield return "moodThought must be a situational thought (ThoughtWorker_UnderEraPath).";
            }
            if (fieldSizeFactor <= 0f) yield return "fieldSizeFactor must be > 0.";
            if (raidDeterrenceFactor < 0f) yield return "raidDeterrenceFactor must be >= 0.";
            if (researchCostFactor <= 0f) yield return "researchCostFactor must be > 0.";
            if (importCostFactor <= 0f) yield return "importCostFactor must be > 0.";
            for (int i = 0; i < statFactors.Count; i++)
            {
                StatDef? stat = statFactors[i].stat;
                if (stat == null) yield return "statFactors names no stat.";
                else if (statFactors[i].value <= 0f) yield return "statFactors on " + stat.defName + " must be > 0.";
            }
            for (int i = 0; i < statOffsets.Count; i++)
            {
                if (statOffsets[i].stat == null) yield return "statOffsets names no stat.";
            }
        }

        /// <summary>The paths <paramref name="era"/> offers, in content order; empty when it offers none.</summary>
        public static List<EraPathDef> PathsFor(EraDef? era)
        {
            var found = new List<EraPathDef>();
            if (era == null) return found;
            IReadOnlyList<EraPathDef> all = DefDatabase<EraPathDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].era == era) found.Add(all[i]);
            }
            return found;
        }

        /// <summary>The path <paramref name="era"/>'s town takes unprompted: the one marked
        /// <see cref="isDefault"/>, else the first it offers; null when it offers none.</summary>
        public static EraPathDef? DefaultFor(EraDef? era)
        {
            List<EraPathDef> paths = PathsFor(era);
            for (int i = 0; i < paths.Count; i++)
            {
                if (paths[i].isDefault) return paths[i];
            }
            return paths.Count > 0 ? paths[0] : null;
        }
    }
}
