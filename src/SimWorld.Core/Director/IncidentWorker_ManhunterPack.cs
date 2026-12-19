using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Director
{
    /// <summary>
    /// A pack of animals turns on a settlement (RimWorld: <c>IncidentWorker_ManhunterPack</c>).
    ///
    /// <para/><b>What this replaces.</b> <see cref="IncidentWorker_ThreatEvent"/>, whose entire body was
    /// <c>=&gt; parms.points &gt; 0f</c>. The incident fired, reported success to the storyteller, spent its
    /// refire timer, counted against the threat budget — and spawned nothing. Shipped content pointing at a
    /// no-op, which is worse than absent content, because every system downstream believed a threat had
    /// happened.
    ///
    /// <para/><b>Where it lands is the player's decision, and that is the point.</b> A watched settlement
    /// fights the pack on a real map with real animals; an unwatched one resolves abstractly through
    /// <see cref="SettlementRaidResolver"/>, and does worse. This is not a new rule — it is exactly what
    /// <see cref="IncidentWorker_RaidEnemy"/> already does, asked the same way
    /// (<c>God.AttentionManager</c>'s focused tile). A god can watch one settlement. Threats do not queue up
    /// politely at that one. So the standing question "where am I looking" acquires a cost, which is what
    /// makes attention a currency rather than a camera.
    ///
    /// <para/><b>The pack turns among them; it does not march in.</b> A raid arrives at a map edge and walks,
    /// carried by <c>AI.DutyDefOf.AssaultSettlement</c> — and <c>ThinkTrees_Animal.xml</c> has no
    /// <c>ThinkNode_Duty</c> in it, so an animal handed that duty would simply ignore it. Edge-spawning this
    /// pack would put it a hundred cells outside every acquire radius with nothing to walk it in, and
    /// <c>AI.JobGiver_WanderAnywhere</c> would take over: a "threat" that mills about in a field. That is the
    /// stranded-squad bug <see cref="IncidentWorker_RaidEnemy"/>'s own doc records paying for, and it is not
    /// worth paying twice. Turning among the settlement is also what the incident describes — animals that
    /// were already there and snapped — and it reads to the player immediately instead of after a walk.
    ///
    /// <para/><b>Its dice are its own.</b> Every roll comes from <see cref="NamedRand"/>, never the ambient
    /// stream, and the pack is composed <i>before</i> the watched/unwatched branch — so both arms of a probe
    /// run draw identically and the difference between them is the thing being measured rather than a
    /// reshuffle. See <see cref="NamedRand"/>'s own doc for why that is not optional.
    /// </summary>
    public sealed class IncidentWorker_ManhunterPack : IncidentWorker
    {
        /// <summary>The stream every roll in this incident comes from, qualified by the tick so two firings in
        /// one game differ while a replay of the same game does not.</summary>
        private const string StreamName = "ManhunterPack";

        /// <summary>
        /// How long the pack stays hostile. Not sourced from RimWorld — its manhunter state ends on a mental
        /// state recovery roll this port has no equivalent of for animals, so a deadline stands in. Long
        /// enough that a settlement cannot simply wait indoors for it to pass, short enough that survivors
        /// are not hunted forever. Pinned by behaviour in the tests rather than by this literal.
        /// </summary>
        private const int ManhunterDurationTicks = GenDate.TicksPerDay;

        /// <summary>
        /// Points per unit of a kind's <see cref="PawnKindDef.combatPower"/>, i.e. how big a pack the
        /// storyteller's threat budget buys. A settlement is not a battlefield and its people are not
        /// soldiers, so a pack is deliberately cheaper per head than a raid squad of the same points.
        /// </summary>
        private const float PointsPerPower = 1f;

        private const int MinPack = 2;

        private const int MaxPack = 12;

        /// <summary>Animals below this are not a threat to anybody and turning them manhunter is a joke rather
        /// than an incident — the shipped <c>Chicken</c> is combat power 4.</summary>
        private const float MinCredibleCombatPower = 10f;

        /// <summary>How far from its anchor the pack scatters when it turns.</summary>
        private const int ScatterRadius = 8;

        private const int ScatterTries = 12;

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (parms == null) throw new ArgumentNullException(nameof(parms));

            RandomStream rand = NamedRand.For(
                StreamName + "|" + (Find.TickManager?.TicksGame ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture));

            // Composed before anything is asked about where it lands, so the watched and unwatched arms of the
            // same seed draw the same pack and differ only in what happens to it.
            PawnKindDef? kind = ChooseKind(parms.points, rand);
            if (kind == null) return false;

            int count = PackSize(parms.points, kind, rand);
            if (count <= 0) return false;

            var civ = parms.target as CivilizationTarget;
            if (civ == null) return false;
            SimWorld.World.Settlement? settlement = civ.ChooseTargetSettlement(rand);

            // The first pack this civilization has ever met teaches (backlog 86). Read before TryExecute records
            // this firing, so it is true exactly once, and off the story state the game already saves.
            bool first = def != null && !civ.StoryState.HasFired(def);

            // Ablated: everything above has happened — the storyteller picked this incident, the refire
            // timer is spent, the pack was sized — and nothing below will. The one draw Generate would have
            // taken is taken anyway so the stream lands where it would have, because a defect that advances
            // its own stream differently when off is a defect that cannot be measured. See Ablation.
            if (Ablation.IsDisabled(def?.defName))
            {
                _ = rand.Int;
                return true;
            }

            List<Pawn> pack = Generate(kind, count, rand);
            if (pack.Count == 0) return false;
            LastPack = pack;

            // Every animal in this pack remembers that this incident put it here, so a citizen it kills on a
            // watched map is attributed to the pack rather than merely to "Injury". See Pawn.spawnedByIncident.
            for (int i = 0; i < pack.Count; i++) pack[i].spawnedByIncident = def?.defName;

            Map.Map? map = ArrivalMapFor(civ, settlement);
            if (map != null)
            {
                parms.location = TurnAmong(pack, map, rand);
                if (settlement != null) parms.location.tile = settlement.tile;
                SendLetter(settlement, kind, pack.Count, watched: true, parms.location, pack, first);
                // The account that tells how it ended, once the beasts are dead or calm (PackAccounts).
                Find.Storyteller?.raidAftermath.Packs.OpenFor(settlement, def?.defName, kind.LabelFor(pack.Count), pack,
                    Find.TickManager?.TicksGame ?? 0);
                return true;
            }

            if (settlement != null)
            {
                // Nobody is looking. The pack is settled the way an unattended raid is — this port's one
                // answer to "what happens on a map that does not exist".
                // Attribution needs nothing here: every animal in the pack carries spawnedByIncident, and the
                // resolver credits each citizen it kills to the provenance of whoever killed them. Crediting
                // from the outcome's CitizensKilled instead was the first attempt and was wrong — it counted
                // deaths the ledger itself had declined to count, and reported four kills against a total of
                // zero. The resolver reads its own ledger delta, so the two axes cannot drift apart.
                SettlementRaidOutcome outcome = SettlementRaidResolver.Resolve(settlement, pack, null, rand);

                parms.location = new Letters.EventLocation(settlement.tile);
                SendLetter(settlement, kind, pack.Count, watched: false, parms.location, null, first, UnwatchedOutcome(outcome, pack.Count));
                return true;
            }

            return false;
        }

        /// <summary>
        /// How an unwatched pack ended, told in the same letter that reports it (round 4 blind review: a maddened
        /// pack's letters never said how it ended). The resolver has already reckoned it, so the facts are in hand.
        /// </summary>
        internal static string UnwatchedOutcome(SettlementRaidOutcome outcome, int came)
        {
            if (!outcome.Resolved) return "";
            int killed = Math.Min(came, outcome.RaidersKilled);
            string beasts = killed <= 0 ? "None of the beasts was killed"
                : killed >= came ? (came == 1 ? "The beast was killed" : "All " + killed + " beasts were killed")
                : killed + (killed == 1 ? " of the beasts was killed" : " of the beasts were killed");
            int lost = outcome.TotalLivesLost;
            string ours = lost <= 0 ? "we lost nobody" : lost == 1 ? "we lost one person" : "we lost " + lost + " people";
            return beasts + ", and " + ours + ".";
        }

        /// <summary>The pack this worker last composed, for a test that wants to assert about it without
        /// re-deriving it. Mirrors <c>IncidentWorker_RaidEnemy.LastRaidPawns</c>.</summary>
        public IReadOnlyList<Pawn>? LastPack { get; private set; }

        /// <summary>
        /// The map this pack physically turns on, or null when it must resolve abstractly. A settlement's
        /// interior counts only while the god is watching that settlement; with no settlement at all — a
        /// target posed by hand — the bare <see cref="CivilizationTarget.Map"/> hook is honoured, exactly as
        /// <see cref="IncidentWorker_RaidEnemy"/> honours it.
        /// </summary>
        private static Map.Map? ArrivalMapFor(CivilizationTarget civ, SimWorld.World.Settlement? settlement)
        {
            if (settlement == null) return civ.MapFor(null);
            return IsWatched(settlement) ? civ.MapFor(settlement) : null;
        }

        // ---- composing the pack ----

        /// <summary>
        /// One credible animal kind for the whole pack, drawn from this incident's own stream among the kinds whose
        /// smallest pack the threat budget affords (lane L7, boredom C4). It used to be the heaviest credible
        /// animal every time, so every maddened pack in every run was woolly oxen; a feral dog pack and a
        /// stampeding herd are different fights (many small biters against a few heavy bodies) and both are what
        /// actually turns on a settlement. When no kind's smallest pack is affordable, the lightest credible kind,
        /// so a poor civilization still meets the smaller animal. A pack stays one animal throughout, because that
        /// is what a pack is. Returns null when content ships nothing that could threaten anyone, which is a real
        /// answer: the incident declines rather than inventing a menace out of chickens.
        /// </summary>
        private static PawnKindDef? ChooseKind(float points, RandomStream rand)
        {
            var credible = new List<PawnKindDef>();
            IReadOnlyList<PawnKindDef> all = DefDatabase<PawnKindDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                PawnKindDef k = all[i];
                if (k.race?.race == null || k.race.race.Humanlike) continue;
                if (k.combatPower < MinCredibleCombatPower) continue;
                credible.Add(k);
            }
            if (credible.Count == 0) return null;
            // defName order, so the draw does not depend on def load order: determinism is a feature.
            credible.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
            List<PawnKindDef> affordable = credible.Where(k => k.combatPower * MinPack <= points * PointsPerPower).ToList();
            if (affordable.Count == 0) return credible.OrderBy(k => k.combatPower).First();
            return affordable[rand.Range(0, affordable.Count)];
        }

        /// <summary>What the threat budget buys, clamped so a rich civilization does not get an unsurvivable
        /// wall of animals and a poor one still gets a pack rather than a single cross beast.</summary>
        private static int PackSize(float points, PawnKindDef kind, RandomStream rand)
        {
            float power = Math.Max(1f, kind.combatPower);
            int affordable = (int)Math.Floor(points * PointsPerPower / power);
            if (affordable < MinPack) affordable = MinPack;
            if (affordable > MaxPack) affordable = MaxPack;

            // A little spread so two firings at the same points are not identical, drawn from this incident's
            // own stream.
            return Math.Max(MinPack, affordable - rand.Range(0, 2));
        }

        /// <summary>
        /// Builds the pack with the ambient stream <b>pushed aside</b>, and this is not a flourish.
        ///
        /// <para/><see cref="PawnGenerator"/> rolls against <see cref="Rand.Current"/> internally — it has no
        /// idea this incident has a stream of its own — so generating a dozen animals silently spent 33 draws
        /// of the shared stream and shifted every later roll in the game. Switching the incident on would then
        /// have moved the weather, the births and the raids too, and a probe run "with the pack" versus
        /// "without" would have measured mostly that reshuffle. The test that caught it asserts the ambient
        /// stream's position is unchanged across a firing, which is the only way this stays true as the worker
        /// grows.
        ///
        /// <para/><see cref="Rand.PushState(int)"/> is RimWorld's own answer and restores the position exactly
        /// on pop, so the generator gets a seed this incident controls and the rest of the game gets its
        /// stream back untouched. <b>Holding a private stream is not enough on its own</b>: anything called
        /// that draws ambiently has to be scoped like this, or the discipline leaks through the helper.
        /// </summary>
        private static List<Pawn> Generate(PawnKindDef kind, int count, RandomStream rand)
        {
            var pack = new List<Pawn>(count);
            Rand.PushState(rand.Int);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    pack.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind)));
                }
            }
            finally
            {
                Rand.PopState();
            }
            return pack;
        }

        // ---- the watched path ----

        /// <summary>
        /// Puts the pack on the map among the people it is turning on, scattered rather than stacked, and
        /// makes it hostile. Hostility is set <b>after</b> spawning on purpose:
        /// <c>Pawn_MindState.manhunterUntilTick</c> files the animal in <c>AI.AttackTargetsCache</c>'s
        /// out-of-faction bucket as it is written, and a pawn with no map yet has no index to be filed in.
        /// </summary>
        private static Letters.EventLocation TurnAmong(IReadOnlyList<Pawn> pack, Map.Map map, RandomStream rand)
        {
            IntVec3 anchor = AnchorAmongCitizens(map, rand);
            int until = (Find.TickManager?.TicksGame ?? 0) + ManhunterDurationTicks;
            // Where the god view marks it: the anchor the pack turned on, and where each animal stood.
            Letters.EventLocation location = Letters.EventLocation.On(map, anchor);

            for (int i = 0; i < pack.Count; i++)
            {
                IntVec3 at = ScatterNear(anchor, map, rand);
                GenSpawn.Spawn(pack[i], at, map);
                pack[i].mindState.manhunterUntilTick = until;
                location.AddAffected(at);
            }
            return location;
        }

        /// <summary>
        /// Where the pack turns: on somebody. Anchoring on a citizen rather than on a map edge is what keeps
        /// the pack inside <c>AI.JobGiver_AIFightEnemies</c>' acquire radius from its first tick — see the
        /// class doc on why an edge arrival would produce a herd standing in a field. Falls back to the map's
        /// middle on the empty map a test can build.
        /// </summary>
        private static IntVec3 AnchorAmongCitizens(Map.Map map, RandomStream rand)
        {
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            var humanlikes = new List<Pawn>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].RaceProps.Humanlike && !all[i].Dead) humanlikes.Add(all[i]);
            }

            if (humanlikes.Count == 0) return new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
            return humanlikes[rand.Range(0, humanlikes.Count)].Position;
        }

        /// <summary>A standable cell near <paramref name="root"/>, falling back to it. The sibling of
        /// <c>IncidentWorker_RaidEnemy</c>'s <c>RandomClosewalkCellNear</c> and kept separate from it: the two
        /// scatter around different things for different reasons, and the raid worker's version is bound up
        /// with an edge arrival this incident deliberately does not do.</summary>
        private static IntVec3 ScatterNear(IntVec3 root, Map.Map map, RandomStream rand)
        {
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            int inRadius = GenRadial.NumCellsInRadius(ScatterRadius);
            for (int i = 0; i < ScatterTries; i++)
            {
                IntVec3 candidate = root + pattern[rand.Range(0, inRadius)];
                if (GenGrid.InBounds(candidate, map) && GenGrid.Standable(candidate, map)) return candidate;
            }
            return root;
        }

        // ---- shared with the raid worker in rule, not in code ----

        /// <summary>Whether the god currently has this settlement open. The same one-line question
        /// <c>IncidentWorker_RaidEnemy</c> asks, of the same authority, so "which settlement is being watched"
        /// keeps having exactly one definition.</summary>
        private static bool IsWatched(SimWorld.World.Settlement settlement) =>
            Find.God.Attention.FocusedTile == settlement.tile;

        /// <summary>
        /// The player is told either way. An unwatched settlement's mauling that produced no letter would be
        /// indistinguishable from nothing happening, and a threat the player never hears about cannot teach
        /// them anything about where to look next time — which is the entire loop this incident exists to
        /// feed.
        /// </summary>
        private static void SendLetter(SimWorld.World.Settlement? settlement, PawnKindDef kind, int count, bool watched, Letters.EventLocation location,
            IReadOnlyList<Pawn>? present, bool first, string? outcome = null)
        {
            string where = string.IsNullOrEmpty(settlement?.name) ? "a settlement" : settlement!.name;
            string text = watched
                ? $"A pack of {count} {kind.LabelFor(count)} has been driven mad at {where}."
                : Letters.Letter.LatePrefix + $"a pack of {count} {kind.LabelFor(count)} was driven mad at {where}.";
            if (!string.IsNullOrEmpty(outcome)) text += " " + outcome;
            if (first) text += FirstLesson(settlement, where, watched);

            Letters.Letter? letter = Find.LetterStack?.ReceiveLetter("Maddened beasts: " + where, text, LetterDefOf.ThreatBig,
                IncidentWorker_RaidEnemy.LoadIdsOf(present));
            if (letter != null)
            {
                letter.location = location;
                letter.reportedLate = !watched;
                letter.subjectDefName = kind.defName;
            }
        }

        /// <summary>
        /// What the first letter of the game about a maddened pack adds (backlog 86, "the first 20 days teach before
        /// they punish"). The storyteller's intro sends this pack on day 4 of every game as the first lesson, and the
        /// letter used to be one line naming the animals. A first lesson says what is happening, what the people
        /// will do and what the player can do, and that it ends.
        ///
        /// <para/><b>Real-life analogue.</b> A rabid wolf or dog, or a herd panicked by fire or storm, attacks
        /// anyone in its way and does not stop to feed or flee; villages met it with whoever had a spear or a gun,
        /// kept the children in, and waited for it to drop. Rabies runs its course in days, a stampede in hours.
        ///
        /// <para/>Everything said is what this port does: armed citizens engage on their own and the unarmed fight
        /// only when cornered (<see cref="AI.CombatPostureUtility"/>), the take-up-arms edict sends everyone, and
        /// the pack's madness ends after <see cref="ManhunterDurationTicks"/>. Nobody flees here, so the letter
        /// does not tell the player to send people indoors.
        /// </summary>
        public static string FirstLesson(SimWorld.World.Settlement? settlement, string where, bool watched)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("\n\nWhat this is: animals maddened by sickness or terror, as a rabid dog is or a herd bolting from a fire, "
                + "go for anyone near them and do not stop to feed or run.");

            int grown = 0;
            int armed = 0;
            if (settlement != null)
            {
                foreach (Pawn p in settlement.Citizens)
                {
                    if (p.Dead || !p.RaceProps.Humanlike || AI.TurnOut.IsChild(p)) continue;
                    grown++;
                    if (AI.AttackVerbUtility.HasEquippedWeapon(p)) armed++;
                }
            }

            // Unwatched, the pack has already been reckoned with, so the lesson speaks of what happens when beasts turn.
            sb.Append(watched ? "\n\nWhat the people will do: " : "\n\nWhat the people do when beasts turn: ");
            string n = armed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (armed == 0) sb.Append("nobody at ").Append(where).Append(" carries a weapon, so each person fights only when a beast reaches them.");
            else sb.Append(n).Append(armed == 1 ? " person at " : " people at ").Append(where)
                .Append(armed == 1 ? " carries a weapon and will go out to meet them" : " carry weapons and will go out to meet them")
                .Append("; the rest fight only when a beast reaches them.");

            God.EdictDef? takeUpArms = AI.CombatAIDefOf.TakeUpArms;
            if (takeUpArms != null && Find.God != null && Find.God.CanActivate(takeUpArms) && grown > armed)
            {
                sb.Append(" An edict to ").Append(takeUpArms.label).Append(watched ? " sends" : " would send")
                    .Append(" everyone at them, armed or not, and it weighs on their spirits while it holds.");
            }

            int days = Math.Max(1, (int)Math.Round((float)ManhunterDurationTicks / GenDate.TicksPerDay));
            sb.Append(watched ? " Or wait it out: the madness passes within about " : " The madness passes within about ").Append(days == 1 ? "a day" : days.ToString(System.Globalization.CultureInfo.InvariantCulture) + " days")
                .Append(", and a beast that lives that long calms and wanders off.");

            if (!watched)
            {
                sb.Append("\n\nA settlement you are watching meets a pack with everyone on hand; one you are not watching is reckoned without you, and fares worse.");
            }
            return sb.ToString();
        }
    }
}
