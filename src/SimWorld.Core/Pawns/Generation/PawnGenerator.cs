using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Pawns.Genes;
using SimWorld.Sim;
using SimWorld.Work;

namespace SimWorld.Pawns.Generation
{
    /// <summary>
    /// Builds a fully-populated <see cref="Pawn"/> from a <see cref="PawnGenerationRequest"/> (RimWorld:
    /// <c>PawnGenerator.GeneratePawn</c>). Order mirrors RimWorld: race/gender/age, then (humanlike only)
    /// backstories and traits, then skills, then a name and a light appearance roll.
    /// </summary>
    public static class PawnGenerator
    {
        private const int MaxGenerationTries = 20;
        private const float MinAdulthoodChronologicalAge = 20f;

        /// <summary>Raw skill points before backstory/trait gains and the age/final-adjustment curves (RimWorld's tuning).</summary>
        private static readonly SimpleCurve LevelRandomCurve = new SimpleCurve(new[]
        {
            new CurvePoint(0f, 0f),
            new CurvePoint(0.5f, 150f),
            new CurvePoint(4f, 150f),
            new CurvePoint(5f, 25f),
            new CurvePoint(10f, 5f),
            new CurvePoint(15f, 0f),
        });

        /// <summary>Compresses the raw (unbounded) skill total into the 0..20 range before the age factor applies.</summary>
        private static readonly SimpleCurve LevelFinalAdjustmentCurve = new SimpleCurve(new[]
        {
            new CurvePoint(0f, 0f),
            new CurvePoint(10f, 10f),
            new CurvePoint(20f, 16f),
            new CurvePoint(27f, 20f),
        });

        /// <summary>Young pawns cap out lower; pawns past their prime cap out higher (RimWorld's veterancy curve).</summary>
        private static readonly SimpleCurve AgeSkillMaxFactorCurve = new SimpleCurve(new[]
        {
            new CurvePoint(0f, 0f),
            new CurvePoint(10f, 0.7f),
            new CurvePoint(35f, 1f),
            new CurvePoint(60f, 1.6f),
        });

        /// <summary>Generates one pawn, regenerating from scratch up to <see cref="MaxGenerationTries"/> times
        /// when <see cref="PawnGenerationRequest.MustBeCapableOfViolence"/> keeps failing.</summary>
        public static Pawn GeneratePawn(PawnGenerationRequest request)
        {
            for (int attempt = 0; attempt < MaxGenerationTries; attempt++)
            {
                Pawn pawn = GenerateInternal(request);
                if (!request.MustBeCapableOfViolence || !pawn.WorkTagIsDisabled(WorkTags.Violent))
                {
                    return pawn;
                }
            }
            throw new InvalidOperationException(
                "Could not generate a violence-capable pawn of kind " + request.KindDef.defName + " after " + MaxGenerationTries + " tries.");
        }

        /// <summary>
        /// A freshly-born pawn: age 0, no backstories, no traits, name only, with a "Born" life event.
        /// <para/>
        /// <paramref name="faction"/> is the civilization the baby is born into — RimWorld passes the mother's
        /// faction on the same request (<c>Hediff_Pregnant.DoBirthSpawn</c>), and a child born in a settlement
        /// belongs to that settlement's people from its first tick rather than waiting for a roster sweep to
        /// notice it. Costs no <see cref="Sim.RandomStream"/> draw either way: a newborn request skips weapon
        /// and apparel generation entirely, which are the only two steps that read the request's faction.
        /// </summary>
        public static Pawn GenerateNewborn(PawnKindDef kindDef, Gender? gender = null, Factions.Faction? faction = null)
        {
            var request = new PawnGenerationRequest(kindDef, fixedGender: gender, newborn: true, faction: faction);
            return GeneratePawn(request);
        }

        private static Pawn GenerateInternal(PawnGenerationRequest request)
        {
            PawnKindDef kind = request.KindDef;
            ThingDef raceDef = kind.race ?? throw new InvalidOperationException("PawnKindDef " + kind.defName + " has no race.");
            RaceProperties race = raceDef.race ?? throw new InvalidOperationException("ThingDef " + raceDef.defName + " has no RaceProperties.");

            var pawn = new Pawn(raceDef);
            pawn.kindDef = kind;
            pawn.faction = request.Faction;

            GenerateGender(pawn, request);
            GenerateAge(pawn, request, race, kind);

            // Genes before backstories and traits, as RimWorld orders it: a gene that bars work
            // (GeneDef.disabledWorkTags) has to be on the pawn before anything asks what work it can still do,
            // or the backstory filter (BackstoryDef.requiredWorkTags) and the trait filter
            // (TraitDef.requiredWorkTags) both read a pawn whose germline has not arrived yet and hand a
            // pacifist a bloodlust trait. Assigning a named xenotype is a deterministic lookup costing zero
            // Rand calls (see PawnGenerationRequest.Xenotype), so moving it earlier shifts no stream — for a
            // request that names no xenotype, the overwhelming common case, it still touches nothing at all.
            // The one gene effect that cannot move with it is the lifespan bonus, which needs the budget
            // RollLifespanBudget has not created yet; that stays below, where it was.
            if (request.Xenotype != null)
            {
                pawn.genes.SetXenotype(request.Xenotype);
            }

            bool humanlike = race.Humanlike;
            if (humanlike && !request.Newborn)
            {
                GenerateBackstories(pawn, kind);
                GenerateTraits(pawn, kind);
                pawn.Notify_TraitsChanged();
            }

            GenerateSkills(pawn);
            GenerateAppearance(pawn);

            pawn.Name = humanlike ? PawnBioAndNameGenerator.GeneratePawnName(pawn, request.Newborn) : PawnBioAndNameGenerator.GenerateName(pawn);

            if (request.Newborn)
            {
                pawn.story.RecordLifeEvent("Born", pawn.Label + " was born.");
            }
            else if (humanlike)
            {
                // A newborn never carries a weapon (matches the "no backstories/traits either" gate above);
                // runs after identity/appearance are settled so a retried generation (MustBeCapableOfViolence)
                // discards a consistent whole pawn rather than a half-armed one.
                PawnWeaponGenerator.TryGenerateWeaponFor(pawn, request);
            }

            // Rolled once here, for every humanlike pawn this generator produces (newborn or not) — see
            // Pawn_AgeTracker's "Hidden lifespan budget" section for why it stays hidden. Comes right after
            // the weapon roll (the RNG-sensitive step every pre-existing test already accounts for) and before
            // apparel and genes, so its draw sits where every test that pins a lifespan or age outcome already
            // expects it.
            if (humanlike)
            {
                pawn.ageTracker.RollLifespanBudget(race);
            }

            if (humanlike && !request.Newborn)
            {
                // Apparel goes after every RNG-sensitive step above rather than between weapon generation and
                // the lifespan roll, which would have shifted that roll's draw for every humanlike pawn and,
                // with it, every test that pins a lifespan or age outcome.
                PawnApparelGenerator.TryGenerateApparelFor(pawn, request);
            }

            // The lifespan half of the gene step. It stays here, after the lifespan roll above, because a
            // gene's own lifespanBonusYears needs a budget to already exist (AdjustLifespan is a no-op
            // otherwise); the germline itself is assigned much earlier, before backstories and traits — see
            // there for why, and see PawnGenerationRequest.Xenotype's own doc. Neither half costs a Rand call,
            // and a request that names no xenotype (the common case) still touches nothing at all, so no
            // existing fixed-seed test needs re-pinning on account of where this sits.
            if (request.Xenotype != null)
            {
                foreach (Gene gene in pawn.genes.Endogenes)
                {
                    if (gene.def.lifespanBonusYears != 0f)
                    {
                        pawn.ageTracker.AdjustLifespan(gene.def.lifespanBonusYears * GenDate.DaysPerYear, "gene:" + gene.def.defName);
                    }
                }
            }

            return pawn;
        }

        private static void GenerateGender(Pawn pawn, PawnGenerationRequest request)
        {
            pawn.gender = request.FixedGender ?? (Rand.Bool ? Gender.Male : Gender.Female);
        }

        private static void GenerateAge(Pawn pawn, PawnGenerationRequest request, RaceProperties race, PawnKindDef kind)
        {
            float bioAge;
            if (request.Newborn)
            {
                bioAge = 0f;
            }
            else if (request.FixedBiologicalAge.HasValue)
            {
                bioAge = request.FixedBiologicalAge.Value;
            }
            else if (race.ageGenerationCurve != null)
            {
                bioAge = Rand.ByCurve(race.ageGenerationCurve);
                if (kind.minGenerationAge >= 0f) bioAge = Math.Max(bioAge, kind.minGenerationAge);
                if (kind.maxGenerationAge >= 0f) bioAge = Math.Min(bioAge, kind.maxGenerationAge);
            }
            else
            {
                // No curve (animals, or a humanlike race that never defined one): uniform within (0, 0.8 * lifeExpectancy).
                float max = Math.Max(race.lifeExpectancy * 0.8f, 0.1f);
                bioAge = Rand.Range(0f, max);
            }

            float chronoAge = request.Newborn ? 0f : (request.FixedChronologicalAge ?? bioAge);

            pawn.ageTracker.ageBiologicalTicks = (long)(bioAge * GenDate.TicksPerYear);
            pawn.ageTracker.ageChronologicalTicks = (long)(chronoAge * GenDate.TicksPerYear);
        }

        private static void GenerateBackstories(Pawn pawn, PawnKindDef kind)
        {
            List<string> categories = kind.backstoryCategories ?? new List<string>();

            BackstoryDef? childhood = PickBackstory(pawn, BackstorySlot.Childhood, categories, null);
            if (childhood != null) pawn.story.childhood = childhood;

            if (pawn.ageTracker.AgeChronologicalYears >= MinAdulthoodChronologicalAge)
            {
                BackstoryDef? adulthood = PickBackstory(pawn, BackstorySlot.Adulthood, categories, childhood);
                if (adulthood != null) pawn.story.adulthood = adulthood;
            }
        }

        private static BackstoryDef? PickBackstory(Pawn pawn, BackstorySlot slot, List<string> categories, BackstoryDef? exclude)
        {
            // requiredWorkTags is checked against what the pawn can still do at this moment, which is why the
            // order of the two slots matters: a childhood that bars Violent rules out the hunter and warrior
            // adulthoods picked after it, and a germline that bars it (GeneDef.disabledWorkTags, applied before
            // this runs) rules them out for both slots. RimWorld filters backstories the same way; this port
            // shipped the field on two tribal adulthoods and then read it nowhere, so a pacifist could be a
            // tribal hunter and nothing anywhere noticed.
            WorkTags disabled = pawn.CombinedDisabledWorkTags;
            List<BackstoryDef> candidates = DefDatabase<BackstoryDef>.AllDefsListForReading
                .Where(b => b.slot == slot && b.shuffleable && !ReferenceEquals(b, exclude) &&
                            (b.requiredWorkTags == WorkTags.None || (disabled & b.requiredWorkTags) == WorkTags.None) &&
                            (b.spawnCategories == null || b.spawnCategories.Count == 0 || b.spawnCategories.Any(categories.Contains)))
                .ToList();
            return GenCollection.TryRandomElementByWeight(candidates, b => SelectionWeightFactorFromWorkTagsDisabled(b.workDisables), Rand.Current, out BackstoryDef picked)
                ? picked
                : null;
        }

        /// <summary>
        /// RimWorld's <c>PawnBioAndNameGenerator.SelectionWeightFactorFromWorkTagsDisabled</c>: a backstory that
        /// bars work is drawn less often than one that bars none, so incapable pawns are the exception they are
        /// in RimWorld rather than an even share. It was a uniform draw here, and the tribal pool is four
        /// adulthoods, so a quarter of every band was a tribal elder who will not hunt. The factors are
        /// recalled from the decompiled source, not read from it (unreachable from here); what is pinned, in
        /// <c>BackstoryWeightTests</c>, is that a backstory barring work is drawn less often, not these numbers.
        /// </summary>
        internal static float SelectionWeightFactorFromWorkTagsDisabled(WorkTags wt)
        {
            float factor = 1f;
            if ((wt & WorkTags.ManualDumb) != 0) factor *= 0.5f;
            if ((wt & WorkTags.Violent) != 0) factor *= 0.6f;
            if ((wt & WorkTags.Caring) != 0) factor *= 0.9f;
            if ((wt & WorkTags.Social) != 0) factor *= 0.7f;
            if ((wt & WorkTags.Intellectual) != 0) factor *= 0.4f;
            if ((wt & WorkTags.Firefighting) != 0) factor *= 0.8f;
            return factor;
        }

        private static void GenerateTraits(Pawn pawn, PawnKindDef kind)
        {
            var disallowed = new HashSet<TraitDef>();
            AddAll(disallowed, kind.disallowedTraits);
            foreach (BackstoryDef backstory in pawn.story.AllBackstories) AddAll(disallowed, backstory.disallowedTraits);

            foreach (BackstoryDef backstory in pawn.story.AllBackstories)
            {
                if (backstory.forcedTraits == null) continue;
                foreach (BackstoryTrait bt in backstory.forcedTraits) TryForceTrait(pawn, bt.def, bt.degree, disallowed);
            }
            if (kind.forcedTraits != null)
            {
                foreach (BackstoryTrait bt in kind.forcedTraits) TryForceTrait(pawn, bt.def, bt.degree, disallowed);
            }

            int target = Rand.RangeInclusive(2, 3);
            bool female = pawn.gender == Gender.Female;
            IReadOnlyList<TraitDef> allTraitDefs = DefDatabase<TraitDef>.AllDefsListForReading;

            int safety = 0;
            while (pawn.story.traits.allTraits.Count < target && safety < 200)
            {
                safety++;
                List<TraitDef> candidates = allTraitDefs.Where(td =>
                        !disallowed.Contains(td) &&
                        !pawn.story.traits.HasTrait(td) &&
                        !ConflictsWithExisting(pawn, td) &&
                        !RequiredTagsBlocked(pawn, td))
                    .ToList();
                if (candidates.Count == 0) break;

                if (!GenCollection.TryRandomElementByWeight(candidates, td => TraitCommonality(td, female), Rand.Current, out TraitDef picked))
                {
                    break;
                }
                pawn.story.traits.GainTrait(new Trait(picked, PickDegree(picked, female)));
            }
        }

        /// <summary>
        /// Grants a trait a <see cref="PawnKindDef"/> or a <see cref="BackstoryDef"/> asks for, unless the pawn
        /// is already carrying it, it is disallowed, it conflicts with something already rolled, or the pawn
        /// cannot meet its <see cref="TraitDef.requiredWorkTags"/>.
        ///
        /// <para/>That last gate is this port's own, and deliberate: the random path has always refused to give
        /// a pawn a trait whose work it cannot do, and a forced trait that ignores the same rule produces the
        /// exact nonsense the rule exists to prevent — a colonist barred from violence by a backstory or a gene,
        /// carrying bloodlust. "Never given to a pawn who cannot do that work" is worth more as an invariant
        /// than as a rule with one exception, and content that wants the trait regardless can say so by not
        /// declaring requiredWorkTags on it.
        /// </summary>
        private static void TryForceTrait(Pawn pawn, TraitDef? def, int degree, HashSet<TraitDef> disallowed)
        {
            if (def == null || disallowed.Contains(def)) return;
            if (pawn.story.traits.HasTrait(def) || ConflictsWithExisting(pawn, def)) return;
            if (RequiredTagsBlocked(pawn, def)) return;
            int useDegree = def.HasDegree(degree) ? degree : def.degreeDatas[0].degree;
            pawn.story.traits.GainTrait(new Trait(def, useDegree, forced: true));
        }

        private static bool ConflictsWithExisting(Pawn pawn, TraitDef candidate)
        {
            foreach (Trait trait in pawn.story.traits.allTraits)
            {
                if (trait.def.ConflictsWith(candidate) || candidate.ConflictsWith(trait.def)) return true;
            }
            return false;
        }

        private static bool RequiredTagsBlocked(Pawn pawn, TraitDef def)
        {
            return def.requiredWorkTags != WorkTags.None && (pawn.CombinedDisabledWorkTags & def.requiredWorkTags) != WorkTags.None;
        }

        private static float TraitCommonality(TraitDef def, bool female)
        {
            return female && def.commonalityFemale >= 0f ? def.commonalityFemale : def.commonality;
        }

        private static int PickDegree(TraitDef def, bool female)
        {
            if (def.degreeDatas.Count == 1) return def.degreeDatas[0].degree;
            return GenCollection.TryRandomElementByWeight(def.degreeDatas, d => d.commonality, Rand.Current, out TraitDegreeData picked)
                ? picked.degree
                : def.degreeDatas[0].degree;
        }

        /// <summary>Internal (not private) so tests can isolate the skill roll from the rest of generation.</summary>
        internal static void GenerateSkills(Pawn pawn)
        {
            float ageYears = pawn.ageTracker.AgeBiologicalYearsFloat;
            float ageFactor = AgeSkillMaxFactorCurve.Evaluate(ageYears);

            foreach (SkillRecord record in pawn.skills.skills)
            {
                if (record.TotallyDisabled)
                {
                    record.Level = 0;
                    record.passion = Passion.None;
                    continue;
                }

                float raw = Rand.ByCurve(LevelRandomCurve);
                raw += SkillGainFromBackstories(pawn, record.def);
                raw += SkillGainFromTraits(pawn, record.def);

                float adjusted = LevelFinalAdjustmentCurve.Evaluate(raw) * ageFactor;
                int level = GenMath.Clamp((int)Math.Round(adjusted, MidpointRounding.AwayFromZero), SkillRecord.MinLevel, SkillRecord.MaxLevel);
                record.Level = level;

                record.passion = Passion.None;
                if (level > 0)
                {
                    float chance = level * 0.11f;
                    float roll = Rand.Value;
                    if (roll < chance)
                    {
                        record.passion = roll < chance * 0.2f ? Passion.Major : Passion.Minor;
                    }
                }
            }
        }

        private static float SkillGainFromBackstories(Pawn pawn, SkillDef skill)
        {
            float total = 0f;
            foreach (BackstoryDef backstory in pawn.story.AllBackstories)
            {
                total += SumGains(backstory.skillGains, skill);
            }
            return total;
        }

        private static float SkillGainFromTraits(Pawn pawn, SkillDef skill)
        {
            float total = 0f;
            foreach (Trait trait in pawn.story.traits.allTraits)
            {
                total += SumGains(trait.CurrentData.skillGains, skill);
            }
            return total;
        }

        private static float SumGains(List<SkillGain>? gains, SkillDef skill)
        {
            if (gains == null) return 0f;
            float total = 0f;
            for (int i = 0; i < gains.Count; i++)
            {
                if (gains[i].skill == skill) total += gains[i].amount;
            }
            return total;
        }

        private static void GenerateAppearance(Pawn pawn)
        {
            pawn.story.melanin = Rand.Value;
            if (!pawn.RaceProps.Humanlike) return;

            string genderBody = pawn.gender == Gender.Female ? "Female" : "Male";
            var options = new[]
            {
                (label: genderBody, weight: 0.6f),
                (label: "Thin", weight: 0.15f),
                (label: "Fat", weight: 0.15f),
                (label: "Hulk", weight: 0.1f),
            };
            GenCollection.TryRandomElementByWeight(options, o => o.weight, Rand.Current, out var picked);
            pawn.story.bodyType = picked.label;
        }

        private static void AddAll(HashSet<TraitDef> set, List<TraitDef>? source)
        {
            if (source == null) return;
            foreach (TraitDef def in source) set.Add(def);
        }
    }
}
