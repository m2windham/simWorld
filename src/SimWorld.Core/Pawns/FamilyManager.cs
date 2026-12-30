using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Health;
using SimWorld.Pawns.Generation;
using SimWorld.Pawns.Genes;
using SimWorld.Sim;

namespace SimWorld.Pawns
{
    /// <summary>
    /// Owns every <see cref="Family"/> and runs the population-wide marriage/birth/death-from-age sweep
    /// (exposed as <see cref="Sim.Find.FamilyManager"/>, following the same service-locator shape as
    /// <c>Find.Storyteller</c>/<c>Find.ResearchManager</c>). There is no per-pawn tick hook here by design:
    /// <see cref="DemographyTick"/> gates itself to <see cref="DemographyTuning.DemographyIntervalTicks"/> the
    /// same way <c>Storyteller.StorytellerTick</c> gates to <c>IncidentCycleLengthTicks</c>, then does one
    /// pass over the given population — a rare-tick manager sweep, not per-tick-per-pawn work. Callers (a test,
    /// or eventually a host's <c>TickManager.PostTickers</c>) supply the living population explicitly, the same
    /// way <c>Storyteller.MakeIncidentsForInterval</c> iterates its own registered targets rather than owning a
    /// global pawn registry.
    /// </summary>
    public sealed class FamilyManager : IExposable
    {
        private readonly List<Family> families = new List<Family>();
        private int nextFamilyId;

        /// <summary>Births rolled at the yearly sweep and due on their own day within the year (backlog 88).</summary>
        private List<PendingBirth> pendingBirths = new List<PendingBirth>();

        /// <summary>The dead the living still name children for (<see cref="RememberDead"/>).</summary>
        private List<RememberedDead> rememberedDead = new List<RememberedDead>();

        /// <summary>Births rolled and not yet born, oldest first. Read by tests and the bench.</summary>
        public IReadOnlyList<PendingBirth> PendingBirths => pendingBirths;

        /// <summary>The dead remembered for naming, oldest first.</summary>
        public IReadOnlyList<RememberedDead> RememberedDeadList => rememberedDead;

        public IReadOnlyList<Family> Families => families;

        public Family? GetFamily(int id) => id == Pawn_RelationsTracker.None ? null : families.Find(f => f.id == id);

        /// <summary>
        /// Founds a brand new household for a couple who just married (or a single founder with
        /// <paramref name="founderB"/> null, for symmetry with future immigration-style founding). Never merges
        /// either spouse into the other's existing family — see the class and <see cref="Family"/> docs for why
        /// that is the one rule this whole module exists to enforce. Any prior household either spouse belonged
        /// to loses them from its living count; this new one starts fresh.
        /// </summary>
        public Family FoundHousehold(Pawn founderA, Pawn? founderB, int foundingTick)
        {
            if (founderA == null) throw new ArgumentNullException(nameof(founderA));

            LeaveCurrentFamily(founderA);
            if (founderB != null) LeaveCurrentFamily(founderB);

            int generation = founderA.relations.generation;
            if (founderB != null) generation = Math.Max(generation, founderB.relations.generation);

            var family = new Family
            {
                id = nextFamilyId++,
                foundingTick = foundingTick,
                founderIdA = founderA.thingIDNumber,
                founderIdB = founderB?.thingIDNumber ?? Pawn_RelationsTracker.None,
                generation = generation,
                livingCount = founderB == null ? 1 : 2,
                totalCount = founderB == null ? 1 : 2,
                lastBirthTick = foundingTick - DemographyTuning.MinBirthIntervalTicks,
                surname = HouseholdSurname(founderA, founderB),
            };
            families.Add(family);

            founderA.relations.familyId = family.id;
            founderA.relations.generation = generation;
            if (founderB != null)
            {
                founderB.relations.familyId = family.id;
                founderB.relations.generation = generation;
                founderA.relations.spouseId = founderB.thingIDNumber;
                founderB.relations.spouseId = founderA.thingIDNumber;
            }

            return family;
        }

        /// <summary>
        /// The name a new household goes by: the husband's surname for a married couple, the founder's own for a
        /// single founder, a fresh one only when neither carries a surname. A household drawn a surname from the
        /// bank at random named nobody in it ("Senna joins family 0", "the Ashgrove household" of two people
        /// called Westerly and Holt). Taking the husband's name is the custom of most of the societies the eras
        /// stand for, from Roman gens to the English parish; it is a custom, not a rule of the world, and a
        /// content flag can change it when one is wanted.
        /// </summary>
        private static string HouseholdSurname(Pawn founderA, Pawn? founderB)
        {
            Pawn? husband = founderB == null ? founderA
                : founderA.gender == Gender.Male ? founderA
                : founderB.gender == Gender.Male ? founderB
                : founderA;
            string? last = (husband.Name as NameTriple)?.last;
            if (string.IsNullOrEmpty(last) && founderB != null) last = (founderB.Name as NameTriple)?.last;
            return string.IsNullOrEmpty(last) ? PawnBioAndNameGenerator.GenerateSurname() : last!;
        }

        private void LeaveCurrentFamily(Pawn pawn)
        {
            Family? old = GetFamily(pawn.relations.familyId);
            if (old != null) old.livingCount = Math.Max(0, old.livingCount - 1);
        }

        /// <summary>
        /// The single wiring point for demography: gated to <see cref="DemographyTuning.DemographyIntervalTicks"/>,
        /// then deaths, marriages and births run in that order (so a pawn who dies of age this interval cannot
        /// also marry or roll a birth in the same pass, and a freshly-married couple cannot roll a birth before
        /// its household exists). <paramref name="population"/> is mutated in place: newborns are appended to
        /// it (see <see cref="ProcessBirths"/>); the dead are marked but never removed, matching
        /// <see cref="Pawn_HealthTracker.Kill"/>'s own contract of leaving the pawn in place.
        /// </summary>
        public void DemographyTick(List<Pawn> population) => DemographyTick(population, 1f);

        /// <summary>
        /// <see cref="DemographyTick(List{Pawn})"/> for a town whose stores weigh on its births:
        /// <paramref name="storesBirthFactor"/> (0-1, <c>Economy.PreventiveCheck.BirthFactor</c>) scales every
        /// couple's birth chance this year. 1 leaves the roll exactly as it was.
        /// </summary>
        public void DemographyTick(List<Pawn> population, float storesBirthFactor)
        {
            if (population == null) throw new ArgumentNullException(nameof(population));
            DeliverDueBirths(population);
            if (Find.TickManager.TicksGame % DemographyTuning.DemographyIntervalTicks != 0) return;

            ProcessDeathsFromAge(population);

            // After the deaths, so the oldest living citizen really is living. This is the cadence a
            // civilization-scale "has anyone outlived everyone before them" question wants — once a year,
            // over a whole population — and demography is the only sweep with both. See ChronicleFame for
            // what it does and, at more length, for why it is the one thing that names a living citizen.
            Director.ChronicleFame.ConsiderDoyen(population);

            ProcessMarriages(population);
            RollBirths(population, spread: true, storesBirthFactor);
        }

        /// <summary>
        /// Who marries whom, once a year, in three passes (engagement lane L4, stories blueprint C):
        /// <list type="number">
        /// <item><b>Lovers first.</b> A couple who are already together (<c>Lover</c>, made by courtship in
        /// <c>Social.RomanceUtility</c>) marry. Marriage used to pair the first two unmatched adults by thing
        /// id and ignore who was courting whom, so lovers married other people.</item>
        /// <item><b>Then those who like each other best.</b> Pairs whose opinion of each other, the lower of
        /// the two, reaches <see cref="CourtshipOpinionFloor"/>, best pair first.</item>
        /// <item><b>Then a match made for them.</b> Anyone still single with one side past
        /// <see cref="ArrangedMatchAgeYears"/> is matched the old way, by seniority (thing id), skipping a pair
        /// who openly dislike each other (<see cref="AversionFloor"/>) or are further apart in age than
        /// <see cref="ArrangedMatchMaxAgeGapYears"/>.</item>
        /// </list>
        /// Real marriage ran this way in most of the societies the eras stand for: courtship-led where it could
        /// be, with families arranging a match for those still single in their twenties (the Hajnal pattern in
        /// north-west Europe married late and by choice; most other places married earlier and more often by
        /// arrangement). The third pass is what keeps marriage, and so births, at the rate it always had: the
        /// rule under change is who marries, not how many.
        /// <para/>Every match founds a new household via <see cref="FoundHousehold"/> and writes a "Wedding:"
        /// line; nothing here merges a spouse into the other's family, and close kin never marry.
        /// </summary>
        public void ProcessMarriages(List<Pawn> population)
        {
            List<Pawn> eligible = population
                .Where(p => !p.Dead && p.RaceProps.Humanlike && !p.relations.IsMarried &&
                            p.ageTracker.AgeBiologicalYearsFloat >= DemographyTuning.MinMarriageAgeYears)
                .OrderBy(p => p.thingIDNumber)
                .ToList();
            if (eligible.Count < 2) return;

            var matched = new HashSet<int>();

            // 1. Lovers.
            for (int i = 0; i < eligible.Count; i++)
            {
                Pawn a = eligible[i];
                if (matched.Contains(a.thingIDNumber)) continue;
                for (int j = i + 1; j < eligible.Count; j++)
                {
                    Pawn b = eligible[j];
                    if (matched.Contains(b.thingIDNumber) || !MayWed(a, b)) continue;
                    if (!a.relations.HasDirectRelation(Social.PawnRelationDefOf.Lover, b.thingIDNumber)) continue;
                    Wed(a, b, MatchKind.Lovers, matched);
                    break;
                }
            }

            // 2. Those who like each other best. Skipped for a very large pool, where the pairwise opinion
            // read would cost more than a yearly sweep should; the arranged pass still marries them.
            if (eligible.Count <= CourtshipPoolCap)
            {
                var pairs = new List<(Pawn A, Pawn B, int Mutual)>();
                for (int i = 0; i < eligible.Count; i++)
                {
                    Pawn a = eligible[i];
                    if (matched.Contains(a.thingIDNumber)) continue;
                    for (int j = i + 1; j < eligible.Count; j++)
                    {
                        Pawn b = eligible[j];
                        if (matched.Contains(b.thingIDNumber) || !MayWed(a, b)) continue;
                        int mutual = Math.Min(a.relations.OpinionOf(b), b.relations.OpinionOf(a));
                        if (mutual >= CourtshipOpinionFloor) pairs.Add((a, b, mutual));
                    }
                }
                pairs.Sort((x, y) =>
                {
                    int byMutual = y.Mutual.CompareTo(x.Mutual);
                    if (byMutual != 0) return byMutual;
                    int byA = x.A.thingIDNumber.CompareTo(y.A.thingIDNumber);
                    return byA != 0 ? byA : x.B.thingIDNumber.CompareTo(y.B.thingIDNumber);
                });
                foreach ((Pawn a, Pawn b, int _) in pairs)
                {
                    if (matched.Contains(a.thingIDNumber) || matched.Contains(b.thingIDNumber)) continue;
                    Wed(a, b, MatchKind.Courtship, matched);
                }
            }

            // 3. A match made for those still single past the age a family would wait.
            for (int i = 0; i < eligible.Count; i++)
            {
                Pawn a = eligible[i];
                if (matched.Contains(a.thingIDNumber)) continue;
                for (int j = i + 1; j < eligible.Count; j++)
                {
                    Pawn b = eligible[j];
                    if (matched.Contains(b.thingIDNumber) || !MayWed(a, b)) continue;
                    if (a.ageTracker.AgeBiologicalYearsFloat < ArrangedMatchAgeYears
                        && b.ageTracker.AgeBiologicalYearsFloat < ArrangedMatchAgeYears) continue;
                    if (Math.Abs(a.ageTracker.AgeBiologicalYearsFloat - b.ageTracker.AgeBiologicalYearsFloat) > ArrangedMatchMaxAgeGapYears) continue;
                    if (eligible.Count <= CourtshipPoolCap
                        && Math.Min(a.relations.OpinionOf(b), b.relations.OpinionOf(a)) < AversionFloor) continue;
                    Wed(a, b, MatchKind.Arranged, matched);
                    break;
                }
            }
        }

        /// <summary>How the two came to marry; it changes only the wedding line.</summary>
        private enum MatchKind
        {
            Lovers,
            Courtship,
            Arranged,
        }

        /// <summary>The lower of two people's opinions of each other at which they marry by choice: the same bar
        /// a romance attempt has to clear (<c>SocialTuning.RomanceMinOpinion</c>, 15). This port's own number.</summary>
        public const int CourtshipOpinionFloor = 15;

        /// <summary>The age past which a single person's family makes a match for them. Real ages ran from the
        /// late teens to the mid-twenties (Hajnal's north-west Europe about 25 for women; most other places
        /// earlier); 22 sits between, so a run of 60-day years sees its eighteen-year-olds courting for a few
        /// years before a match is made. This port's own number, pinned by behaviour in the tests.</summary>
        public const float ArrangedMatchAgeYears = 22f;

        /// <summary>
        /// The widest age gap a family will arrange a match across. Seniority alone (thing id) hands the oldest
        /// single person the first pick, and with the young kept apart until <see cref="ArrangedMatchAgeYears"/>
        /// that pick was an eighteen-year-old: a sixty-year-old widower was matched with a girl while the young
        /// men of her own age were made to wait, and since a birth needs both parents under
        /// <see cref="DemographyTuning.MaxFertilityAgeYears"/> the match was childless. Over a century of
        /// demography (48 founding seeds, the <c>AttentionBudgetTests</c> century) this funnel cut the typical
        /// town by a fifth (geometric mean 605 people without it, 481 with; the smallest 273, not 95) and left founding bands stalled near
        /// a hundred people for fifty years, with a score of single young men and every young woman married
        /// to a man past fifty. Arranged marriages ran between people of an age: the usual gap
        /// between spouses in parish registers is a few years, the husband older, and a gap past fifteen is
        /// rare. Fifteen is this port's own number, pinned by behaviour in <c>FamilyStoryTests</c>. Lovers and
        /// those who choose each other (the first two passes) may still marry across any gap.
        /// </summary>
        public const float ArrangedMatchMaxAgeGapYears = 15f;

        /// <summary>A pair below this opinion of each other is not matched: nobody arranged a marriage between
        /// open enemies. This port's own number.</summary>
        public const int AversionFloor = -40;

        /// <summary>Above this many unmarried adults the yearly opinion pass is skipped (it reads every pair).</summary>
        public const int CourtshipPoolCap = 60;

        private static bool MayWed(Pawn a, Pawn b) =>
            a.gender != b.gender && !SameFamily(a, b) && !CloseKin(a, b);

        /// <summary>Parent and child, or a shared parent. Siblings who married out live in different households,
        /// so the household test alone let a brother and sister wed.</summary>
        private static bool CloseKin(Pawn a, Pawn b)
        {
            Pawn_RelationsTracker ra = a.relations;
            Pawn_RelationsTracker rb = b.relations;
            if (ra.parentIdA == b.thingIDNumber || ra.parentIdB == b.thingIDNumber) return true;
            if (rb.parentIdA == a.thingIDNumber || rb.parentIdB == a.thingIDNumber) return true;
            if (ra.parentIdA != Pawn_RelationsTracker.None && (ra.parentIdA == rb.parentIdA || ra.parentIdA == rb.parentIdB)) return true;
            if (ra.parentIdB != Pawn_RelationsTracker.None && (ra.parentIdB == rb.parentIdA || ra.parentIdB == rb.parentIdB)) return true;
            return false;
        }

        private void Wed(Pawn a, Pawn b, MatchKind kind, HashSet<int> matched)
        {
            int now = Find.TickManager.TicksGame;
            int courtedSince = -1;
            if (kind == MatchKind.Lovers)
            {
                foreach (Social.DirectPawnRelation r in a.relations.DirectRelationsWith(b.thingIDNumber))
                {
                    if (r.def == Social.PawnRelationDefOf.Lover) courtedSince = r.startTicks;
                }
            }

            Family household = FoundHousehold(a, b, now);
            matched.Add(a.thingIDNumber);
            matched.Add(b.thingIDNumber);

            string how = kind switch
            {
                MatchKind.Lovers when courtedSince >= 0 && now - courtedSince >= GenDate.TicksPerDay =>
                    " after " + DaysText((now - courtedSince) / GenDate.TicksPerDay) + " together",
                MatchKind.Arranged => " in a match made for them",
                _ => "",
            };
            string house = HouseLabel(household, families);
            if (!AnotherPeoplesAffair(a, b))
                Find.Storyteller?.RecordChronicle("Wedding: " + WeddingName(a, b, household.surname) + " and " + WeddingName(b, a, household.surname)
                    + " wed" + how + "; " + house + " is founded.");
        }

        /// <summary>
        /// How a spouse is named in the wedding line: by the name they go by, and in full when the new household
        /// takes a surname neither name shows. "Willowmere and Mordecai wed; the Ridgeback household is founded"
        /// (builder-101 day 180) named a house after nobody in the line; a parish register writes the groom's
        /// full name, "Willowmere and Mordecai Ridgeback wed", and the house's name reads as his.
        /// </summary>
        internal static string WeddingName(Pawn spouse, Pawn other, string? surname)
        {
            string label = spouse.Label;
            if (string.IsNullOrEmpty(surname) || !(spouse.Name is NameTriple t) || t.last != surname) return label;
            if (label.IndexOf(surname!, StringComparison.Ordinal) >= 0 || other.Label.IndexOf(surname!, StringComparison.Ordinal) >= 0) return label;
            return label + " " + surname;
        }

        private static string DaysText(int days) =>
            days == 1 ? "a day" : days.ToString(System.Globalization.CultureInfo.InvariantCulture) + " days";

        private static bool SameFamily(Pawn a, Pawn b) =>
            a.relations.HasFamily && a.relations.familyId == b.relations.familyId;

        /// <summary>
        /// Rolls one birth per married couple and delivers it at once: iterating the population in id order and
        /// only acting when <c>pawn.thingIDNumber &lt; spouseId</c> guarantees the couple is considered exactly
        /// once (Epoch's own de-duplication trick, §5: "only the lower-id spouse's iteration fires"). A newborn
        /// is generated through the existing <see cref="PawnGenerator.GenerateNewborn"/> path (which already
        /// records its own "Born" life event), then wired into the household: family id, both parent ids, and
        /// generation one past the family's own. Newborns are appended to <paramref name="population"/> so a
        /// later call in the same simulation sees them.
        /// <para/>The yearly sweep (<see cref="DemographyTick"/>) rolls the same births but spreads them through
        /// the year (<see cref="PendingBirths"/>); this is the immediate form the tests drive.
        /// </summary>
        public void ProcessBirths(List<Pawn> population) => RollBirths(population, spread: false);

        /// <summary><see cref="ProcessBirths(List{Pawn})"/> with every couple's chance scaled by
        /// <paramref name="storesBirthFactor"/>, as a town short of stores rolls it.</summary>
        public void ProcessBirths(List<Pawn> population, float storesBirthFactor) =>
            RollBirths(population, spread: false, storesBirthFactor);

        /// <summary>
        /// The birth roll. With <paramref name="spread"/> each birth is given its own day within the coming
        /// year and delivered then (<see cref="DeliverDueBirths"/>), rather than every child in the town
        /// arriving on the same day each year: all 110 births in the Dec 11 play-style runs fell on a multiple of
        /// day 60 (backlog 88). The yearly rate is unchanged: the roll, its odds and the household's spacing
        /// (stamped now, when the child is conceived in effect) are exactly as before; only the day moves.
        /// </summary>
        /// <summary>
        /// The founding year's birth roll for a band just founded (<c>World.SettlementFounder.Found</c>). The yearly
        /// sweep (<see cref="DemographyTick(List{Pawn}, float)"/>) rolls each year's births at the year's turn and
        /// spreads them over the year after it, so a band founded after a turn waited until the next turn for its
        /// first roll and had no child at all in its first year, whatever its couples (release verify, Dec 18: no
        /// birth in 61 days of a new game; the build before births were spread had three). A real band of ten
        /// couples does not arrive childless for a year: some of its women are already with child when it settles.
        /// So the band rolls the rest of the current year at founding, each couple's chance scaled by the share of
        /// the year left, and its births fall in that remainder. The next turn rolls as every year does.
        /// </summary>
        public void RollFoundingYear(List<Pawn> founders)
        {
            if (founders == null) throw new ArgumentNullException(nameof(founders));
            int now = Find.TickManager.TicksGame;
            int left = DemographyTuning.DemographyIntervalTicks - (now % DemographyTuning.DemographyIntervalTicks);
            if (left <= 1 || founders.Count == 0) return;
            // On a stream of its own, seeded from the game seed and the band, so founding a town moves no other draw of
            // the game (a seed founds the same world, map and band it always did).
            int seed = Rand.HashInt(Rand.Seed ^ Rand.HashInt(now) ^ Rand.HashInt(founders[0].thingIDNumber));
            Rand.PushState(seed);
            try
            {
                RollBirths(founders, spread: true, storesBirthFactor: 1f, windowTicks: left);
            }
            finally
            {
                Rand.PopState();
            }
        }

        /// <summary>Drops every birth not yet delivered. For a test that isolates another system from demography (a
        /// founding band now has children due in its first year, and a newborn's draws reshuffle a short run).</summary>
        internal void CancelPendingBirthsForTest() => pendingBirths.Clear();

        private void RollBirths(List<Pawn> population, bool spread, float storesBirthFactor = 1f, int windowTicks = DemographyTuning.DemographyIntervalTicks)
        {
            Dictionary<int, Pawn> byId = population.ToDictionary(p => p.thingIDNumber);
            List<Pawn> ordered = population.OrderBy(p => p.thingIDNumber).ToList();

            foreach (Pawn a in ordered)
            {
                if (a.Dead || !a.RaceProps.Humanlike) continue;
                int spouseId = a.relations.spouseId;
                if (spouseId == Pawn_RelationsTracker.None) continue;
                if (a.thingIDNumber > spouseId) continue; // the other spouse's own turn already handled (or will) this couple

                if (!byId.TryGetValue(spouseId, out Pawn? b) || b.Dead) continue;

                Family? family = GetFamily(a.relations.familyId);
                if (family == null || family.id != b.relations.familyId) continue;
                if (HasPendingBirth(family.id)) continue;

                if (!EligibleForBirth(a) || !EligibleForBirth(b)) continue;
                if (Find.TickManager.TicksGame - family.lastBirthTick < DemographyTuning.MinBirthIntervalTicks) continue;

                float chance = BirthChanceFor(a, b);
                // A roll over part of a year (the founding year's remainder) is that share of a year's chance.
                if (windowTicks < DemographyTuning.DemographyIntervalTicks)
                    chance *= windowTicks / (float)DemographyTuning.DemographyIntervalTicks;
                // Fewer children where nothing is put by (Economy.PreventiveCheck); untouched at 1.
                if (storesBirthFactor < 1f) chance *= Math.Max(0f, storesBirthFactor);
                if (!Rand.Chance(chance)) continue;

                // What can go wrong at a birth (backlog 20; ChildbirthRisk has the record behind the numbers).
                // Both rolled every birth, in this order, so the stream does not depend on which came true.
                bool stillborn = Rand.Chance(ChildbirthRisk.StillbirthChance());
                bool motherLost = Rand.Chance(ChildbirthRisk.MaternalDeathChance());

                if (spread)
                {
                    int now = Find.TickManager.TicksGame;
                    family.lastBirthTick = now;
                    pendingBirths.Add(new PendingBirth
                    {
                        familyId = family.id,
                        parentIdA = a.thingIDNumber,
                        parentIdB = b.thingIDNumber,
                        dueTick = now + Rand.Range(1, windowTicks),
                        stillborn = stillborn,
                        motherLost = motherLost,
                        parentA = a,
                        parentB = b,
                    });
                    continue;
                }

                Deliver(family, a, b, stillborn, motherLost, population, byId, stamp: true);
            }
        }

        private bool HasPendingBirth(int familyId)
        {
            for (int i = 0; i < pendingBirths.Count; i++) if (pendingBirths[i].familyId == familyId) return true;
            return false;
        }

        /// <summary>How often <see cref="DeliverDueBirths"/> looks at its list: a birth lands within a few hours
        /// of its day, and the per-settlement tick costs a modulo the rest of the time.</summary>
        public const int DeliveryCheckTicks = 250;

        /// <summary>
        /// Delivers every birth that has come due whose mother is in <paramref name="population"/>: the
        /// settlement's own tick calls this, and so does <see cref="DemographyTick"/> before its sweep. A birth
        /// whose mother has died is dropped. A father who has died does not stop it: a child born after the
        /// father fell is an old story (a posthumous child), and the birth line says so.
        /// </summary>
        public void DeliverDueBirths(List<Pawn> population)
        {
            if (population == null) throw new ArgumentNullException(nameof(population));
            if (pendingBirths.Count == 0) return;
            int now = Find.TickManager.TicksGame;
            if (now % DeliveryCheckTicks != 0 && now % DemographyTuning.DemographyIntervalTicks != 0) return;

            Dictionary<int, Pawn>? byId = null;
            for (int i = 0; i < pendingBirths.Count; i++)
            {
                PendingBirth birth = pendingBirths[i];
                if (birth.dueTick > now) continue;

                byId ??= population.ToDictionary(p => p.thingIDNumber);
                Pawn? a = Resolve(birth.parentIdA, birth.parentA, byId);
                Pawn? b = Resolve(birth.parentIdB, birth.parentB, byId);
                Pawn? mother = a != null && b != null ? ChildbirthRisk.MotherOf(a, b) : null;
                bool here = mother != null ? byId.ContainsKey(mother.thingIDNumber)
                    : byId.ContainsKey(birth.parentIdA) || byId.ContainsKey(birth.parentIdB);
                bool stale = now - birth.dueTick > DemographyTuning.DemographyIntervalTicks;
                bool motherGone = mother != null && mother.Dead;
                if (!here && !stale && !motherGone) continue; // another settlement's birth

                pendingBirths.RemoveAt(i);
                i--;
                // A mother on no roster here when the child is due (taken captive, sold away, gone down the road) bears
                // it wherever she is: the town is not handed a baby whose mother it lost months ago (round 6 blind
                // review, chaotic seed 99: a son born at Bramblemarsh on day 112 to Juniper, sold away on day 31).
                if (!here) continue;
                Family? family = GetFamily(birth.familyId);
                if (a == null || b == null || mother == null || mother.Dead || family == null) continue;

                Deliver(family, a, b, birth.stillborn, birth.motherLost, population, byId, stamp: false);
            }
        }

        private static Pawn? Resolve(int id, Pawn? held, Dictionary<int, Pawn> byId) =>
            byId.TryGetValue(id, out Pawn? p) ? p : held;

        private void Deliver(Family family, Pawn a, Pawn b, bool stillborn, bool motherLost,
            List<Pawn> population, Dictionary<int, Pawn> byId, bool stamp)
        {
            if (stillborn)
            {
                RecordStillbirth(family, a, b, stamp);
            }
            else
            {
                Pawn newborn = DoBirth(family, a, b, stamp);
                population.Add(newborn);
                byId[newborn.thingIDNumber] = newborn;
            }

            if (motherLost)
            {
                Pawn? mother = ChildbirthRisk.MotherOf(a, b);
                if (mother != null && !mother.Dead) HandleDeath(mother, DeathCause.Childbirth, byId);
            }
        }

        /// <summary>
        /// A child born dead. No pawn is made, as none lived; the household still waits its usual spacing before
        /// the next (the pregnancy happened), both parents carry the loss as a memory, and the chronicle says so
        /// under its own prefix, so a reader counting <c>"Birth: "</c> lines counts live births only.
        /// </summary>
        private static void RecordStillbirth(Family family, Pawn parentA, Pawn parentB, bool stamp)
        {
            if (stamp) family.lastBirthTick = Find.TickManager.TicksGame;
            if (!parentA.Dead) GrieveStillbirth(parentA);
            if (!parentB.Dead) GrieveStillbirth(parentB);
            string household = string.IsNullOrEmpty(family.surname) ? "a household" : "the " + family.surname + " household";
            if (!AnotherPeoplesAffair(parentA, parentB))
                Find.Storyteller.RecordChronicle("Stillborn: a child of " + household + " was born dead.");
        }

        private static void GrieveStillbirth(Pawn parent)
        {
            if (ChildbirthThoughtDefOf.Stillbirth == null) return;
            parent.needs?.mood?.thoughts?.memories?.TryGainMemory(ChildbirthThoughtDefOf.Stillbirth);
        }

        /// <summary>
        /// Whether this pawn can father or bear a child right now. Two independent questions, and neither
        /// subsumes the other:
        /// <list type="bullet">
        /// <item><description><b>Is this body capable of it at all?</b> The race's content answers that, per
        /// life stage, with <see cref="LifeStageDef.reproductive"/> — the flag every shipped life stage sets
        /// and, until now, nothing read. A race whose stages disagree with humans' (a species mature at three
        /// months, or one with a post-fertile old age) gets the right answer from its own content instead of
        /// from a constant written for people. A race that declares no life stages at all is not refused:
        /// there is no stage to have said no.</description></item>
        /// <item><description><b>Is this pawn in the window SimWorld models?</b> That is the constant pair,
        /// and it stays. <see cref="DemographyTuning.MinMarriageAgeYears"/> is deliberately stricter than the
        /// life stage for humans — <c>HumanlikeTeenager</c> is flagged reproductive from thirteen, as
        /// RimWorld's own biology model has it, and this port chooses not to model teen parenthood; that
        /// decision is recorded on the constant itself and the stage flag does not overrule it.</description></item>
        /// </list>
        /// Read fresh on every demography sweep, so a pawn that ages out of a reproductive stage stops being
        /// eligible the sweep after it does.
        /// </summary>
        private static bool EligibleForBirth(Pawn p)
        {
            LifeStageDef? stage = p.ageTracker.CurLifeStage;
            if (stage != null && !stage.reproductive) return false;
            float age = p.ageTracker.AgeBiologicalYearsFloat;
            return age >= DemographyTuning.MinMarriageAgeYears && age <= DemographyTuning.MaxFertilityAgeYears;
        }

        private static float AverageMood(Pawn a, Pawn b) =>
            (MoodLevel(a) + MoodLevel(b)) / 2f;

        private static float MoodLevel(Pawn p) => p.needs?.mood?.CurLevelPercentage ?? 0.5f;

        /// <summary>
        /// A couple's chance at the birth roll, from their mood now and how well the weaker-fed of the two has
        /// eaten over the last season (<see cref="Needs.Need_Food.WellFedShare"/>), not how full they happen to
        /// be at the tick of the roll (backlog 134). Internal so a test can read it for a given pair.
        /// </summary>
        internal static float BirthChanceFor(Pawn a, Pawn b) =>
            ComputeBirthChance(AverageMood(a, b), Math.Min(WellFedShare(a), WellFedShare(b)));

        private static float WellFedShare(Pawn p) => p.needs?.food?.WellFedShare ?? 1f;

        /// <summary>
        /// The birth-probability formula, shaped after Epoch's own (base × mood × food-security ×
        /// [doctrine, later]) per <c>docs/research/epoch-inspiration.md</c> §5, but with SimWorld's own
        /// constants (<see cref="DemographyTuning"/>) on SimWorld's own clock. <paramref name="averageMood"/>
        /// is expected in [0, 1]; the (0.5 + mood) term means a maximally unhappy couple still has half the
        /// base chance rather than zero — mood discourages, it does not sterilize. Internal (not private) so
        /// it is directly testable without needing two fully-fledged married pawns.
        /// </summary>
        internal static float ComputeBirthChance(float averageMood, bool foodSecure) =>
            ComputeBirthChance(averageMood, foodSecure ? 1f : 0f);

        /// <summary>
        /// The same formula, graded by <paramref name="wellFedShare"/> (0-1): the share of the last season the
        /// couple ate enough. A whole season fed is the full chance; a whole season of famine is
        /// <see cref="DemographyTuning.FoodInsecureBirthFactor"/> of it; a hungry month in between lands in
        /// between, as conceptions do in a hard year (backlog 134).
        /// </summary>
        internal static float ComputeBirthChance(float averageMood, float wellFedShare)
        {
            float fed = Math.Clamp(wellFedShare, 0f, 1f);
            float foodFactor = DemographyTuning.FoodInsecureBirthFactor + (1f - DemographyTuning.FoodInsecureBirthFactor) * fed;
            return DemographyTuning.BaseBirthChancePerInterval * (0.5f + averageMood) * foodFactor;
        }

        internal Pawn DoBirth(Family family, Pawn parentA, Pawn parentB, bool stamp)
        {
            PawnKindDef kind = parentA.kindDef ?? parentB.kindDef ?? PawnKindDefOf.Colonist;

            // A child is born into its parents' civilization (RimWorld passes the mother's faction on the
            // same request). Without this a settlement's own next generation arrived factionless while the
            // founders around them were not, and hostility — which needs a faction on both sides — would
            // have quietly gone blind again one generation in. Either parent answers: the pair is a
            // household, and a household in this port never spans two factions.
            Factions.Faction? faction = parentA.faction ?? parentB.faction;
            Pawn newborn = PawnGenerator.GenerateNewborn(kind, faction: faction);

            // pawngen.genes: endogenes only, never xenogenes — see GeneInheritanceUtility's own doc for the
            // rule and why it is SimWorld's own rather than a sourced RimWorld one. A no-op (and zero extra
            // Rand calls) for the overwhelming majority of today's population, which carries no genes at all.
            GeneInheritanceUtility.InheritEndogenesFrom(newborn, parentA, parentB);

            newborn.relations.familyId = family.id;
            newborn.relations.SetParents(parentA.thingIDNumber, parentB.thingIDNumber);
            newborn.relations.generation = family.generation + 1;

            // Named into the household, and now and then for one of its dead (NameNewborn).
            RememberedDead? namesake = NameNewborn(newborn, family, parentA, parentB);

            if (!parentA.Dead) parentA.relations.Notify_ChildBorn(newborn.thingIDNumber);
            if (!parentB.Dead) parentB.relations.Notify_ChildBorn(newborn.thingIDNumber);

            family.totalCount++;
            family.livingCount++;
            if (stamp) family.lastBirthTick = Find.TickManager.TicksGame;

            if (!AnotherPeoplesAffair(parentA, parentB))
                Find.Storyteller.RecordChronicle(BirthLine(newborn, parentA, parentB, namesake));

            return newborn;
        }

        /// <summary>
        /// "Birth: Senna Westerly, daughter of Ines and Holt, named for her sister Elowen." It used to read
        /// "Senna joins family 0": a household number is a database key, not a family. Mother first, as a parish
        /// register reads; a father who died before the birth is named as such.
        /// </summary>
        internal static string BirthLine(Pawn baby, Pawn parentA, Pawn parentB, RememberedDead? namesake)
        {
            string child = baby.gender == Gender.Female ? "daughter" : baby.gender == Gender.Male ? "son" : "child";
            Pawn mother = ChildbirthRisk.MotherOf(parentA, parentB) ?? parentA;
            Pawn other = ReferenceEquals(mother, parentA) ? parentB : parentA;
            // A baby whose first name is already in use is known by first and last name ("Leon Woodhouse"), and the
            // line once added the surname again: "Birth: Leon Woodhouse Woodhouse" (round 4, militarist seed 99 day 223).
            string full = baby.Name is NameTriple t && t.last.Length > 0 && t.last != baby.Label
                && !baby.Label.EndsWith(" " + t.last, StringComparison.Ordinal)
                ? baby.Label + " " + t.last
                : baby.Label;

            // The parent the surname comes from is named with it: "son of Fernley and Quentin Eastwick". Parents known by
            // first name alone left a reader with a baby surnamed like nobody in the line, and like the elder who goes
            // by "Eastwick" (round 4, hands-off seed 101 day 63). A parish register names the father in full the same way.
            string surname = baby.Name is NameTriple bt ? bt.last : string.Empty;
            string otherName = WithSurname(other, surname);
            string motherName = otherName == other.Label ? WithSurname(mother, surname) : mother.Label;
            string line = "Birth: " + full + ", " + child + " of " + motherName + " and " + otherName;
            if (other.Dead) line += ", born after " + Possessive(baby) + " father's death";
            line += ".";
            if (namesake != null)
            {
                line += " Named for " + Possessive(baby) + " " + namesake.Kin(baby) + " " + namesake.nick + ", who died "
                    + RememberedDead.WhenText(namesake.deathTick) + ".";
            }
            return line;
        }

        /// <summary><paramref name="parent"/>'s label, with <paramref name="surname"/> after it when the parent bears
        /// that surname and the label does not already show it; the label itself, unchanged, otherwise.</summary>
        private static string WithSurname(Pawn parent, string surname)
        {
            string label = parent.Label;
            if (surname.Length == 0 || !(parent.Name is NameTriple t) || t.last != surname) return label;
            if (label == surname || label.EndsWith(" " + surname, StringComparison.Ordinal)) return label;
            return label + " " + surname;
        }

        private static string Possessive(Pawn baby) =>
            baby.gender == Gender.Female ? "her" : baby.gender == Gender.Male ? "his" : "their";

        /// <summary>How often a child with a dead grandparent or sibling of the same sex is named for them.
        /// Naming a child for the dead is common across Europe (English parish registers reuse a dead
        /// sibling's name constantly) and the rule itself in Ashkenazi custom; a third is this port's own
        /// figure for "often, not always".</summary>
        public const float NamedForTheDeadChance = 0.33f;

        /// <summary>
        /// Gives a newborn its household's surname and a first name only the dead of its people bear, now and
        /// then the name of a dead grandparent or sibling. Returns the namesake, or null.
        /// </summary>
        private RememberedDead? NameNewborn(Pawn baby, Family family, Pawn parentA, Pawn parentB)
        {
            if (!(baby.Name is NameTriple born)) return null;
            Factions.Faction? faction = baby.Faction;
            // Never the name of somebody living, of any people: a raider in the yard, a captive, a neighbour's chief
            // (backlog 105). The town's own living are read in through every settlement's roster.
            HashSet<string> living = TownNames.EveryLivingNick(baby);
            if (faction != null) living.UnionWith(TownNames.LivingNicks(faction, baby));
            // And, unless named for them on purpose, not the name of one of our dead the town still remembers.
            HashSet<string> remembered = TownNames.RememberedNicks(faction, baby);
            remembered.UnionWith(living);

            RememberedDead? namesake = null;
            List<RememberedDead> candidates = NamesakesFor(baby, parentA, parentB, living);
            if (candidates.Count > 0 && Rand.Chance(NamedForTheDeadChance))
            {
                namesake = candidates[Rand.Range(0, candidates.Count)];
            }

            string last = string.IsNullOrEmpty(family.surname) ? born.last : family.surname;
            string first;
            string nick;
            Func<string, float?> eldest = f => faction != null ? TownNames.EldestBearerAge(faction, f) : null;
            if (namesake != null)
            {
                first = namesake.first;
                nick = !living.Contains(first) ? first : TownNames.Byname(first, last, 0f, living, eldest);
            }
            else
            {
                first = !remembered.Contains(born.first)
                    ? born.first
                    : PawnBioAndNameGenerator.FreeFirstName(baby.gender, remembered) ?? born.first;
                nick = !remembered.Contains(first)
                    ? first
                    : !remembered.Contains(born.nick) && born.nick != born.last ? born.nick
                    : TownNames.Byname(first, last, 0f, remembered, eldest);
            }

            var named = new NameTriple(first, nick, last);
            NameUseChecker.AddName(named);
            baby.Name = named;
            // Kept among the names the player's people have gone by, so a raider or a newcomer later never takes it,
            // even after the child is dead (NameUseChecker.PlayerNicks).
            if (faction != null && ReferenceEquals(faction, Find.FactionManager?.OfPlayer)) NameUseChecker.AddPlayerNick(nick);
            return namesake;
        }

        private List<RememberedDead> NamesakesFor(Pawn baby, Pawn parentA, Pawn parentB, HashSet<string> taken)
        {
            var kin = new HashSet<int>
            {
                parentA.relations.parentIdA, parentA.relations.parentIdB,
                parentB.relations.parentIdA, parentB.relations.parentIdB,
            };
            foreach (int c in parentA.relations.childIds) kin.Add(c);
            foreach (int c in parentB.relations.childIds) kin.Add(c);
            kin.Remove(Pawn_RelationsTracker.None);

            var found = new List<RememberedDead>();
            for (int i = 0; i < rememberedDead.Count; i++)
            {
                RememberedDead d = rememberedDead[i];
                if (!kin.Contains(d.id) || d.gender != baby.gender || string.IsNullOrEmpty(d.first)) continue;
                if (taken.Contains(d.first)) continue; // never the name of somebody living
                d.relationToBaby = d.id == parentA.relations.parentIdA || d.id == parentA.relations.parentIdB
                    || d.id == parentB.relations.parentIdA || d.id == parentB.relations.parentIdB
                    ? RememberedDead.Grandparent : RememberedDead.Sibling;
                found.Add(d);
            }
            return found;
        }

        /// <summary>The most dead remembered for naming; the oldest are forgotten first.</summary>
        public const int RememberedDeadCap = 400;

        /// <summary>
        /// Keeps the name of a citizen who has died, so a later child of the family can be named for them.
        /// Called for every death of the civilization's own people (<c>StorytellerDeathEvents</c>). The pawn
        /// itself is not kept: a settlement prunes its dead, and holding them would keep every body alive.
        /// </summary>
        public void RememberDead(Pawn pawn)
        {
            if (pawn == null || !pawn.RaceProps.Humanlike || !(pawn.Name is NameTriple n)) return;
            for (int i = 0; i < rememberedDead.Count; i++) if (rememberedDead[i].id == pawn.thingIDNumber) return;
            rememberedDead.Add(new RememberedDead
            {
                id = pawn.thingIDNumber,
                first = n.first,
                nick = pawn.Label,
                gender = pawn.gender,
                deathTick = Find.TickManager.TicksGame,
            });
            while (rememberedDead.Count > RememberedDeadCap) rememberedDead.RemoveAt(0);
        }

        /// <summary>Sweeps <paramref name="population"/> for pawns whose hidden lifespan budget has been
        /// reached (<see cref="Pawn_AgeTracker.ShouldDieOfAge"/>) and kills them with <see cref="DeathCause.Age"/>.
        /// Only humanlike pawns are considered — SimWorld has not built age-based death for animals yet.</summary>
        public void ProcessDeathsFromAge(List<Pawn> population)
        {
            Dictionary<int, Pawn>? byId = null;
            foreach (Pawn p in population)
            {
                if (p.Dead || !p.RaceProps.Humanlike || !p.ageTracker.ShouldDieOfAge()) continue;
                byId ??= population.ToDictionary(x => x.thingIDNumber);
                HandleDeath(p, DeathCause.Age, byId);
            }
        }

        /// <summary>
        /// The reusable half of death handling every cause funnels through: kill the pawn via the existing
        /// health system (never a parallel path), shrink its household's living count, mark spouse/parents/
        /// children bereaved, and record the cause on the chronicle. <see cref="ProcessDeathsFromAge"/> is the
        /// only caller wired up in this module; future systems (starvation, disease, injury, combat) call this
        /// the same way once they roll their own <see cref="DeathCause"/>.
        /// </summary>
        public void HandleDeath(Pawn pawn, DeathCause cause, IReadOnlyDictionary<int, Pawn> population) =>
            HandleDeath(pawn, cause, population, null);

        /// <summary>
        /// How a wedding line names the household it founds: "the Zephrine household", or "a new Zephrine household"
        /// when another living household already carries the name. Two brothers who each marry each found a
        /// household of their own under their father's name, and a village said so; the same words twice read as one
        /// household founded twice (round 6 review, militarist seed 99, day 480).
        /// </summary>
        internal static string HouseLabel(Family household, IEnumerable<Family> all)
        {
            if (string.IsNullOrEmpty(household.surname)) return "a new household";
            foreach (Family other in all)
            {
                if (!ReferenceEquals(other, household) && other.livingCount > 0
                    && string.Equals(other.surname, household.surname, StringComparison.Ordinal))
                    return "a new " + household.surname + " household";
            }
            return "the " + household.surname + " household";
        }

        /// <summary>
        /// The small children illness takes this year (<see cref="ChildhoodRisk"/>): one roll per living child under
        /// <see cref="ChildhoodRisk.UnderYears"/>, in thing-id order so a sweep draws the same way every run.
        /// </summary>
        public void ProcessChildhoodDeaths(List<Pawn> population) => ProcessChildhoodDeaths(population, ChildhoodRisk.DeathChance);

        /// <summary>
        /// A day of the illnesses that take small children, rolled once a day (at the day's turn) at the daily share
        /// of each child's yearly chance (<see cref="ChildhoodRisk.DailyChance"/>), so a town loses its children
        /// through the year as a real one did, not three on the same morning at the year's turn (cmp11, Dec 21:
        /// "moment day 60" named three children dead of a fever on one day). Called from the settlement's own tick.
        /// </summary>
        public void ChildhoodTick(List<Pawn> population)
        {
            if (population == null) throw new ArgumentNullException(nameof(population));
            int now = Find.TickManager.TicksGame;
            if (now <= 0 || now % GenDate.TicksPerDay != 0) return;
            ProcessChildhoodDeaths(population, ChildhoodRisk.DailyChance);
        }

        private void ProcessChildhoodDeaths(List<Pawn> population, Func<Pawn, float> chanceOf)
        {
            if (population == null) throw new ArgumentNullException(nameof(population));
            Dictionary<int, Pawn>? byId = null;
            List<Pawn> children = population.Where(p => !p.Dead && p.RaceProps.Humanlike
                    && p.ageTracker.AgeBiologicalYearsFloat < ChildhoodRisk.UnderYears)
                .OrderBy(p => p.thingIDNumber).ToList();
            foreach (Pawn child in children)
            {
                float chance = chanceOf(child);
                if (chance <= 0f || !Rand.Chance(chance)) continue;
                byId ??= population.ToDictionary(x => x.thingIDNumber);
                // Named, not run: the hediff only tells the letter and the chronicle what took the child.
                Hediff fever = HediffMaker.MakeHediff(ChildhoodRiskDefOf.ChildhoodFever, child);
                HandleDeath(child, DeathCause.Disease, byId, fever);
            }
        }

        /// <summary><see cref="HandleDeath(Pawn, DeathCause, IReadOnlyDictionary{int, Pawn})"/> naming the illness or
        /// wound that killed, so the letter and the chronicle can say it.</summary>
        public void HandleDeath(Pawn pawn, DeathCause cause, IReadOnlyDictionary<int, Pawn> population, Hediff? culprit)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (population == null) throw new ArgumentNullException(nameof(population));

            pawn.health.Kill(null, culprit, cause);

            Family? family = GetFamily(pawn.relations.familyId);
            if (family != null) family.livingCount = Math.Max(0, family.livingCount - 1);

            int spouseId = pawn.relations.spouseId;
            MarkBereaved(spouseId, cause, population);
            MarkBereaved(pawn.relations.parentIdA, cause, population);
            MarkBereaved(pawn.relations.parentIdB, cause, population);
            foreach (int childId in pawn.relations.childIds) MarkBereaved(childId, cause, population);

            // A widow/widower is freed to remarry (ProcessMarriages only ever considers spouseId == None
            // eligible) rather than staying permanently unmarriageable — real households re-form after a death,
            // and over a long enough run leaving this out would quietly stall population growth.
            if (spouseId != Pawn_RelationsTracker.None && population.TryGetValue(spouseId, out Pawn? spouse) && spouse != null && !spouse.Dead)
            {
                spouse.relations.spouseId = Pawn_RelationsTracker.None;
            }

            // Find.Storyteller is Layer 5 (Director); reached only through the Find service locator, the same
            // sanctioned cross-layer path Find.cs itself uses — this file never references SimWorld.Director.
            string detail = cause == DeathCause.Age ? pawn.ageTracker.DescribeLifespanForChronicle() : "";
            if (detail.Length > 0) detail = "old age; " + detail;
            if (!AnotherPeoplesAffair(pawn)) Find.Storyteller.RecordDeath(pawn, cause, detail);
        }

        /// <summary>
        /// Whether every one of <paramref name="pawns"/> belongs to a people other than the player's
        /// civilization (backlog 100 and 104). Every settlement in the world runs this same demography, the
        /// other peoples' towns included, and every wedding, birth and old-age death it made was written into
        /// the one chronicle the player reads as their own history: "Wedding: Leon and Edda wed" told of the
        /// Stone Folk's elder as if he had married into the town, and the season and year tallies, which count
        /// "Birth:" lines, counted the neighbours' children as ours, so the year's sum never matched its
        /// head count. A parish register records its own parish. A pawn of no people, or with no player
        /// civilization in the game (most tests), is treated as ours, as before.
        /// </summary>
        internal static bool AnotherPeoplesAffair(params Pawn[] pawns)
        {
            Factions.Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return false;
            for (int i = 0; i < pawns.Length; i++)
            {
                Factions.Faction? f = pawns[i].Faction;
                if (f == null || ReferenceEquals(f, player)) return false;
            }
            return true;
        }

        /// <summary>
        /// One of the four tier-promotion triggers (<c>docs/spec/simworld-spec.md</c> §11.3): "a relationship
        /// attaches them to someone already promoted". Walks <paramref name="promoted"/>'s spouse, both parents
        /// and every child — one hop only, not the whole lineage; a promoted leader's grandparent's spouse's
        /// distant cousin is not "attached" to them, it is a coincidence of descent — and marks each pawn that
        /// resolves in <paramref name="population"/> as related-to-promoted, which promotes it to Full
        /// (<see cref="Pawn_TierTracker.Notify_RelatedToPromoted"/>) if it is not there already. Idempotent:
        /// calling this again after nothing has changed re-sends the same notification, which is a no-op.
        /// </summary>
        public static void PromoteRelativesOf(Pawn promoted, IReadOnlyDictionary<int, Pawn> population)
        {
            if (promoted == null) throw new ArgumentNullException(nameof(promoted));
            if (population == null) throw new ArgumentNullException(nameof(population));

            MarkRelated(promoted.relations.spouseId, population);
            MarkRelated(promoted.relations.parentIdA, population);
            MarkRelated(promoted.relations.parentIdB, population);
            foreach (int childId in promoted.relations.childIds) MarkRelated(childId, population);
        }

        private static void MarkRelated(int id, IReadOnlyDictionary<int, Pawn> population)
        {
            if (id == Pawn_RelationsTracker.None) return;
            if (population.TryGetValue(id, out Pawn? relative) && relative != null)
            {
                relative.tier.Notify_RelatedToPromoted(true);
            }
        }

        private static void MarkBereaved(int id, DeathCause cause, IReadOnlyDictionary<int, Pawn> population)
        {
            if (id == Pawn_RelationsTracker.None) return;
            if (population.TryGetValue(id, out Pawn? relative) && relative != null && !relative.Dead)
            {
                relative.relations.Notify_Bereaved(cause);
            }
        }

        public void ExposeData()
        {
            List<Family>? list = new List<Family>(families);
            Scribe_Collections.Look(ref list, "families", LookMode.Deep);
            families.Clear();
            if (list != null) families.AddRange(list);
            Scribe_Values.Look(ref nextFamilyId, "nextFamilyId");
            List<PendingBirth>? births = pendingBirths;
            Scribe_Collections.Look(ref births, "pendingBirths", LookMode.Deep);
            pendingBirths = births ?? new List<PendingBirth>();
            List<RememberedDead>? dead = rememberedDead;
            Scribe_Collections.Look(ref dead, "rememberedDead", LookMode.Deep);
            rememberedDead = dead ?? new List<RememberedDead>();
        }
    }
}
