using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Work;
using SimWorld.World;

namespace SimWorld.Research
{
    /// <summary>Numbers <see cref="ScholarInitiative"/> owns. Its own class in its own file, per CLAUDE.md.</summary>
    public static class ScholarTuning
    {
        /// <summary>
        /// Scholars a town keeps for each research bench it has built. Two, so the bench is worked through the
        /// waking day: a scholar who puts study first still sleeps, eats and rests, and spends about half the day at
        /// the bench, so one alone leaves it empty half the time and a third finds it taken. Unsourced as a
        /// literal; a master and a pupil to a desk is how a scriptorium or a village school was kept. Pinned by
        /// <c>ScholarTests</c> as a band (a few scholars per bench, far fewer than the town), not as this number.
        /// </summary>
        public const int ScholarsPerBench = 2;

        /// <summary>
        /// The share of its benches a town adds while an edict sends its people to study (patronage of learning,
        /// mass higher education), rounded up so even a one-bench village gains a desk. A patron did not only order
        /// people to their desks; it paid for some more of them: the Medici's academy, the Abbasid House of Wisdom,
        /// the post-war universities. With dedicated scholars already keeping the town's benches staffed, the push
        /// alone left little to fill, so the decree adds desks too. A quarter, not double: doubling put 14 to 24
        /// benches and up to 55 people at study in a town of 60, and brought every era from the Medieval on 60 to
        /// 90 days sooner than the same decree did before scholars, where a quarter more restores its old margin
        /// of about a month. Unsourced as a literal; pinned by <c>EdictProgressionMapTests</c> as "more benches
        /// under the decree" and by <c>ScholarTests</c> as "fewer than double", not as this number.
        /// </summary>
        public const float DecreedBenchShare = 0.25f;

        /// <summary>The benches a town wants while study is decreed, from the <paramref name="ordinary"/> count.</summary>
        public static int DecreedBenches(int ordinary) =>
            ordinary <= 0 ? ordinary : ordinary + (int)Math.Ceiling(ordinary * DecreedBenchShare);

        /// <summary>
        /// Benches a player's research focus adds (pacing P4, backlog 87): one. While the player has named the
        /// project (<see cref="ResearchManager.CurrentChosenByPlayer"/>), the town seats one more bench's worth of
        /// scholars at once and wants one more bench built, so the push shows within days and costs real hands:
        /// the extra scholars come out of the fields and the building crews, and the bench costs its materials
        /// and a builder's time. Concentrated patronage that took people from other work: Henry the Navigator's
        /// pilots and chart-makers at Sagres, the Manhattan Project. One, not a share, because a focus is one
        /// project pushed, not a whole people sent to study (that is the decree, <see cref="DecreedBenchShare"/>).
        /// Unsourced as a literal; pinned by <c>ResearchFocusTests</c> as "more scholars, out of the workforce".
        /// </summary>
        public const int FocusBenches = 1;

        /// <summary>Whether the player's own pick is being pushed now.</summary>
        public static bool FocusPushed() => Find.ResearchManager.CurrentChosenByPlayer;

        /// <summary>
        /// The benches a town wants from its <paramref name="ordinary"/> count: more while study is decreed
        /// (<see cref="DecreedBenches"/>), and <see cref="FocusBenches"/> more while the player pushes a project.
        /// A town with no ordinary bench wants none either way.
        /// </summary>
        public static int BenchesWanted(int ordinary)
        {
            if (ordinary <= 0) return ordinary;
            int wanted = ScholarInitiative.StudyDecreed() ? DecreedBenches(ordinary) : ordinary;
            return FocusPushed() ? wanted + FocusBenches : wanted;
        }
    }

    /// <summary>
    /// A town keeps a few dedicated scholars instead of sending everyone to the research bench (backlog 43).
    /// <para/>
    /// <b>Why.</b> RimWorld's player switches research off for everyone but the researchers. Here no player sets
    /// priorities, and every citizen had research on at the default, so whoever was idle sat down at the bench:
    /// on the 900-day arcs 18 to 20 people took turns at one bench, and their mean Intellectual stood at 15 by day
    /// 60 and 18 by day 90, a town of sages. Real towns kept a small learned class, the monks of a scriptorium,
    /// the scribes of a temple, a village schoolmaster, a university's fellows, while everyone else farmed and
    /// built; even with mass schooling the people who did research for a living stayed a few in a hundred.
    /// <para/>
    /// <b>What it does.</b> Seats <see cref="ScholarTuning.ScholarsPerBench"/> citizens per built bench in the
    /// <c>Scholar</c> role, taken from the town's own people on its map: those with a passion for the work first,
    /// then the most learned, then by seniority (roster order). It keeps the ones it has, releases the role from
    /// anyone past the count or no longer on the map, and never takes a citizen who holds another role (an office,
    /// a guild seat, a standing work policy). <see cref="AI.WorkGiver_Research"/> then keeps the bench to those who
    /// put study first (<see cref="MayStudy"/>). Stateless: the roles are the record.
    /// </summary>
    public static class ScholarInitiative
    {
        private static RoleDef? scholar;

        /// <summary>The Scholar role from content (resolved once, by name).</summary>
        public static RoleDef ScholarRole => scholar ??= DefDatabase<RoleDef>.GetNamed("Scholar");

        /// <summary>Whether <paramref name="role"/> puts research first (the Scholar, the Elder office).</summary>
        public static bool PutsStudyFirst(RoleDef? role) =>
            role != null && role.emphasizedWorkTypes.Contains(WorkTypeDefOf.Research);

        /// <summary>Seats and releases the town's scholars on <paramref name="map"/>; returns how many it seats now.</summary>
        public static int Tick(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            RoleDef role = ScholarRole;
            int seats = Seats(Benches(map), ScholarTuning.FocusPushed());

            var candidates = new List<Pawn>();
            int seated = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                bool carries = ReferenceEquals(p.workSettings?.Role, role);
                bool able = Able(p, map);
                if (carries)
                {
                    if (able && seated < seats) seated++;
                    else p.workSettings!.SetRole(null);
                }
                else if (able && p.workSettings!.Role == null)
                {
                    candidates.Add(p);
                }
            }
            if (seated >= seats || candidates.Count == 0) return seated;

            // Stable: equal keys keep roster order, which reads as seniority.
            var ranked = new List<(Pawn pawn, int order)>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++) ranked.Add((candidates[i], i));
            ranked.Sort((a, b) =>
            {
                int c = Aptitude(b.pawn).CompareTo(Aptitude(a.pawn));
                return c != 0 ? c : a.order.CompareTo(b.order);
            });
            for (int i = 0; i < ranked.Count && seated < seats; i++)
            {
                ranked[i].pawn.workSettings!.SetRole(role);
                seated++;
            }
            return seated;
        }

        /// <summary>
        /// Whether <paramref name="pawn"/> may sit at a research bench. Yes for anyone whose role puts study first,
        /// for anyone an active edict sends to study (mass higher education is the player's order), and for
        /// everyone when nobody on the map puts study first, so a town whose scholars died or left is never cut off
        /// from its bench. Otherwise no: the bench is the scholars'.
        /// </summary>
        public static bool MayStudy(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (PutsStudyFirst(pawn.workSettings?.Role)) return true;
            if (EdictSendsToStudy(pawn)) return true;
            Map.Map? map = pawn.Map;
            if (map == null) return true;
            IReadOnlyList<Pawn> here = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < here.Count; i++)
            {
                Pawn other = here[i];
                if (!other.Dead && other.Faction == pawn.Faction && PutsStudyFirst(other.workSettings?.Role)) return false;
            }
            return true;
        }

        /// <summary>Whether an active edict sends the civilization's people to study.</summary>
        public static bool StudyDecreed()
        {
            IReadOnlyList<God.EdictDef> active = Find.God.ActiveEdicts;
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i].prioritizedWork.Contains(WorkTypeDefOf.Research)) return true;
            }
            return false;
        }

        private static bool EdictSendsToStudy(Pawn pawn)
        {
            IReadOnlyList<God.EdictDef> active = Find.God.ActiveEdicts;
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i].prioritizedWork.Contains(WorkTypeDefOf.Research) && active[i].Worker.AppliesTo(pawn)) return true;
            }
            return false;
        }

        /// <summary>
        /// Scholar seats for <paramref name="benches"/> built benches: <see cref="ScholarTuning.ScholarsPerBench"/>
        /// each, and one bench's worth more while the player pushes a project (<paramref name="focused"/>), seated
        /// at once, before the focus's bench is raised, so the cost in hands is paid from the first day. A town
        /// with no bench keeps no scholars, focus or not. A bench raised for a focus stays standing and staffed
        /// once the focus ends, as a school founded under a patron outlived the patronage.
        /// </summary>
        public static int Seats(int benches, bool focused)
        {
            if (benches <= 0) return 0;
            int seats = benches * ScholarTuning.ScholarsPerBench;
            return focused ? seats + ScholarTuning.FocusBenches * ScholarTuning.ScholarsPerBench : seats;
        }

        private static int Benches(Map.Map map)
        {
            int n = 0;
            IReadOnlyList<Things.Thing> benches = map.listerThings.ThingsOfDef(ResearchWorkDefOf.ResearchBench);
            for (int i = 0; i < benches.Count; i++)
            {
                if (benches[i].Spawned) n++;
            }
            return n;
        }

        private static bool Able(Pawn p, Map.Map map) =>
            !p.Dead
            && p.Spawned
            && ReferenceEquals(p.Map, map)
            && p.RaceProps.Humanlike
            && p.workSettings != null
            && p.workSettings.EverWork
            && !p.WorkTypeIsDisabled(WorkTypeDefOf.Research);

        /// <summary>Passion first (a burning one over a minor one over none), then the Intellectual level.</summary>
        private static int Aptitude(Pawn p)
        {
            SkillRecord? s = p.skills?.GetSkill(SkillDefOf.Intellectual);
            if (s == null) return 0;
            return (int)s.passion * 100 + s.Level;
        }
    }
}
