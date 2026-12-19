using System.Collections.Generic;
using SimWorld.Defs;

namespace SimWorld.Pawns
{
    /// <summary>
    /// A named recipe for generating pawns of one race (RimWorld: <c>RimWorld.PawnKindDef</c>): which backstory
    /// pools to draw from, age/trait overrides, and a combat-power number other systems can use to balance
    /// encounters. <see cref="Generation.PawnGenerator"/> consumes this.
    /// </summary>
    public partial class PawnKindDef : Def
    {
        public ThingDef? race;

        /// <summary>Backstory <see cref="BackstoryDef.spawnCategories"/> pools this kind draws childhood/adulthood from.</summary>
        public List<string>? backstoryCategories;

        /// <summary>-1 (the default) means "use the race's own <see cref="RaceProperties.ageGenerationCurve"/> unclamped".</summary>
        public float minGenerationAge = -1f;
        public float maxGenerationAge = -1f;

        public float combatPower;

        /// <summary>Whether this kind belongs in a war band (RimWorld: <c>PawnKindDef.isFighter</c>). Read by
        /// <c>Factions.PawnGroupMaker</c>, which filters a Combat group's roster to fighters and reports a
        /// non-combatant in one as a config error — see that class for the measurement behind it.</summary>
        public bool isFighter;

        /// <summary>Traits every pawn of this kind is given outright, before the random roll (RimWorld:
        /// <c>PawnKindDef.forcedTraits</c>). Contradictions with <see cref="disallowedTraits"/> are a config
        /// error rather than a silently skipped trait — see <see cref="BackstoryTraitValidation"/>.</summary>
        public List<BackstoryTrait>? forcedTraits;

        /// <summary>Traits a pawn of this kind never rolls (RimWorld: <c>PawnKindDef.disallowedTraits</c>),
        /// and which a backstory of that pawn cannot force on it either.</summary>
        public List<TraitDef>? disallowedTraits;

        // ---- gear (RimWorld: PawnKindDef's weapon/apparel loadout fields) ----

        /// <summary>Weapon tags <see cref="Generation.PawnWeaponGenerator"/> matches against
        /// <see cref="ThingDef.weaponTags"/> to pick this kind's weapon (RimWorld: <c>PawnKindDef.weaponTags</c>).
        /// Null/empty means this kind is never armed.</summary>
        public List<string>? weaponTags;

        /// <summary>Market-value band a generated weapon's price must fall in (RimWorld: <c>PawnKindDef.weaponMoneyRange</c>).</summary>
        public FloatRange weaponMoneyRange = FloatRange.Zero;

        /// <summary>
        /// Apparel tags <see cref="Generation.PawnApparelGenerator"/> matches against
        /// <see cref="ThingDef.apparel"/>'s own tags to pick this kind's clothing (RimWorld:
        /// <c>PawnKindDef.apparelTags</c>). Null/empty means this kind is never dressed.
        /// </summary>
        public List<string>? apparelTags;

        /// <summary>Market-value band each generated apparel piece's price must fall in (RimWorld: <c>PawnKindDef.apparelMoneyRange</c>), checked per candidate the same way <see cref="weaponMoneyRange"/> gates the one weapon.</summary>
        public FloatRange apparelMoneyRange = FloatRange.Zero;

        /// <summary>
        /// What this kind's stuff-made weapons and armour are made of, first that fits (SimWorld's own field;
        /// RimWorld draws a stuff by commonality). Null or no fit leaves the piece's stuff unset, as before. Set on
        /// the era raiders so each era's raider carries that era's metal: a bronze age spearman's spear is bronze,
        /// a legionary's iron, a man-at-arms' steel (<see cref="Generation.GearStuff"/>).
        /// </summary>
        public List<ThingDef>? gearStuff;

        public RaceProperties RaceProps => race!.race!;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (race == null) yield return "kind has no race.";
            else if (race.race == null) yield return "kind's race ThingDef '" + race.defName + "' has no RaceProperties.";
            if (weaponMoneyRange.min > weaponMoneyRange.max) yield return "weaponMoneyRange min must not exceed max.";
            if (apparelMoneyRange.min > apparelMoneyRange.max) yield return "apparelMoneyRange min must not exceed max.";
            foreach (string error in BackstoryTraitValidation.Errors(forcedTraits, disallowedTraits)) yield return error;
        }
    }
}
