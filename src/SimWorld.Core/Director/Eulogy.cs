using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Who was lost, in a sentence (engagement lane L4; stories blueprint B, feedback blueprint B).
    ///
    /// <para/><b>Why.</b> Ninety-seven death letters in the Dec 11 runs read "Vesterling has died of infection
    /// (extreme)." Twenty of them came on one day with nothing to say the town had just lost two thirds of
    /// itself, or to whom. The simulation knew the age, the office, the household and which raid the wound
    /// came from (<see cref="WoundProvenance"/>); the letter threw it all away.
    ///
    /// <para/><b>What it says, and the record behind it.</b> Parish burial registers and the London bills of
    /// mortality recorded name, age, calling and household; coroners' inquests recorded the occasion. So a
    /// death letter now carries, where the simulation holds them: the occasion ("the wounds were taken in the
    /// Steel Vale raid of day 70"), the age for adults too, the office, whether they were one of the band who
    /// founded the town or its eldest, and who survives them. Nothing is said that the simulation does not
    /// hold, and nothing is guessed: a band is named only when one of its people is found.
    ///
    /// <para/>Deterministic: no random draw, no clock but the game's.
    /// </summary>
    public static class Eulogy
    {
        /// <summary>Below this age a death letter speaks of a child (a parent's child, not an adult with a
        /// household): thirteen, the line most places have long drawn between a child and a young person.</summary>
        public const int ChildUntilYears = 13;

        /// <summary>
        /// "Ivo was 34, the steward of Bramblemarsh and one of the band who founded it, and leaves Wren and
        /// two children." Never empty for a humanlike pawn.
        /// </summary>
        public static string Of(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            Dictionary<int, Pawn> living = LivingKin(pawn);
            int years = pawn.ageTracker?.AgeBiologicalYears ?? 0;
            bool baby = pawn.health?.LifeStageForcesDowned ?? false;

            if (baby || years < ChildUntilYears)
            {
                string age = baby ? "a baby" : Num(years) + (years == 1 ? " year old" : " years old");
                string parents = ParentsText(pawn, living);
                return pawn.Label + " was " + age + (parents.Length > 0 ? ", the child of " + parents : "") + ".";
            }

            var roles = new List<string>();
            string? office = OfficeText(pawn);
            if (office != null) roles.Add(office);
            if (IsFounder(pawn)) roles.Add("one of the band who founded the town");
            if (IsEldest(pawn, living)) roles.Add("the eldest of your people");

            string text = pawn.Label + " was " + Num(years);
            if (roles.Count > 0) text += ", " + JoinAnd(roles);
            string survivors = SurvivorsText(pawn, living);
            if (survivors.Length > 0) text += (roles.Count > 0 ? ", and leaves " : " and leaves ") + survivors;
            return text + ".";
        }

        /// <summary>
        /// The occasion behind a death, as a noun phrase: "the Steel Vale raid of day 70", "the earthquake of day
        /// 2", "the attack of maddened beasts on day 4". Null when nothing set the death in motion (age, hunger, a
        /// brawl). <paramref name="source"/> is an incident defName (<see cref="StorytellerDeathEvents.SourceOf"/>).
        /// </summary>
        public static string? OccasionPhrase(string? source, Pawn pawn, Pawn? killer)
        {
            if (string.IsNullOrEmpty(source)) return null;
            IncidentDef? def = DefDatabase<IncidentDef>.GetNamedSilentFail(source!);
            string label = def?.label ?? source!;
            int day = GameDay.Number(FiringTick(source!));
            string band = BandOf(source!, pawn, killer);

            if (IsRaid(source!, label))
            {
                return band.Length > 0
                    ? "the " + (band == "outlaws" ? "outlaws'" : band) + " raid of day " + Num(day)
                    : "the raid of day " + Num(day);
            }
            if (label.EndsWith("s", StringComparison.Ordinal) && !label.EndsWith("ss", StringComparison.Ordinal))
            {
                return "the attack of " + label + " on day " + Num(day);
            }
            return "the " + label + " of day " + Num(day);
        }

        /// <summary>
        /// The sentence that ties a death to its occasion, or "" when there is none: "Ivo fell to Kel in the
        /// Steel Vale raid of day 70." for a blow, "The wounds were taken in the Steel Vale raid of day 70." for a
        /// death that came later of them, "The sickness came with the flu outbreak of day 120." for an illness.
        /// </summary>
        public static string ProvenanceSentence(Pawn pawn, DamageInfo? dinfo, Hediff? culprit)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (dinfo != null && dinfo.Def == Building.RoofCollapseDefOf.Crush) return ""; // the letter already says when
            Pawn? killer = dinfo?.Instigator as Pawn;
            string? phrase = OccasionPhrase(StorytellerDeathEvents.SourceOf(dinfo, culprit), pawn, killer);
            if (phrase == null)
            {
                // An animal with no raid or pack behind it: a hunt that turned, or a beast met on the way. Name it, so a
                // steward "bitten to death" is not a death with no cause (round 6 blind review, rusher seed 101, d53/d60).
                if (killer != null && !ReferenceEquals(killer, pawn) && killer.RaceProps != null && !killer.RaceProps.Humanlike)
                    return "It was " + KillerText(killer) + " that killed " + pawn.Label + ".";
                return "";
            }

            if (killer != null && !ReferenceEquals(killer, pawn))
            {
                return pawn.Label + " fell to " + KillerText(killer) + " in " + phrase + ".";
            }
            if (dinfo != null) return pawn.Label + " was killed in " + phrase + ".";
            if (culprit != null && IsIllness(culprit)) return "The sickness came with " + phrase + ".";
            return "The wounds were taken in " + phrase + ".";
        }

        /// <summary>A short tag for a casualty list: "Ivo, the steward, 34", "Quill, a founder, 51", "Wren, 7".</summary>
        public static string Tag(Pawn pawn)
        {
            int years = pawn.ageTracker?.AgeBiologicalYears ?? 0;
            bool baby = pawn.health?.LifeStageForcesDowned ?? false;
            string? office = Offices.OfficeManager.OfficeOf(pawn)?.role?.label;
            string text = pawn.Label;
            if (!string.IsNullOrEmpty(office)) text += ", the " + office;
            else if (IsFounder(pawn)) text += ", a founder";
            return text + ", " + (baby ? "a baby" : Num(years));
        }

        /// <summary>
        /// How much a casualty list should put this person first: an office holder, then a founder, then the
        /// rest by age, eldest first (chronicles list the notable dead first: Anglo-Saxon Chronicle, 793).
        /// </summary>
        public static int Notability(Pawn pawn)
        {
            int score = pawn.ageTracker?.AgeBiologicalYears ?? 0;
            if (Offices.OfficeManager.OfficeOf(pawn) != null) score += 1000;
            if (IsFounder(pawn)) score += 500;
            return score;
        }

        // ---- the parts ----

        private static bool IsIllness(Hediff culprit)
        {
            string name = culprit.def.defName;
            return name != "BloodLoss" && name != "WoundInfection" && !(culprit is Hediff_Injury)
                && culprit.def.label != null && culprit.sourceIncident != null
                && culprit.sourceIncident.StartsWith("Disease", StringComparison.Ordinal);
        }

        private static string KillerText(Pawn killer)
        {
            if (killer.RaceProps != null && !killer.RaceProps.Humanlike)
            {
                string kind = killer.kindDef?.label ?? killer.def?.label ?? "an animal";
                return ("aeiou".IndexOf(char.ToLowerInvariant(kind[0])) >= 0 ? "an " : "a ") + kind;
            }
            return killer.Label;
        }

        private static bool IsRaid(string source, string label) =>
            source.IndexOf("Raid", StringComparison.Ordinal) >= 0 || label.IndexOf("raid", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>When the incident behind <paramref name="source"/> last fired at or before now: the day the
        /// raid came, not the day the wound finally killed. Today when the chronicle has lost it.</summary>
        private static int FiringTick(string source)
        {
            int now = Find.TickManager.TicksGame;
            // An incident killing inside its own firing (a quake's falling roofs) has no chronicle line yet: the
            // storyteller writes it once the worker returns. The last line of that kind is an earlier one, and the
            // dead of today's quake were put down to "the earthquake of day 336" (round 6 review, rusher seed 101,
            // day 588).
            if (string.Equals(Health.WoundProvenance.Ambient, source, StringComparison.Ordinal)) return now;
            Storyteller? st = Find.Storyteller;
            if (st == null) return now;
            IReadOnlyList<ChronicleEntry> chronicle = st.Chronicle;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                ChronicleEntry e = chronicle[i];
                if (e.tick <= now && e.deathCause == null && string.Equals(e.incidentDefName, source, StringComparison.Ordinal))
                    return e.tick;
            }
            return now;
        }

        /// <summary>The people behind an incident's pawns: the killer's own, else anyone on the dead person's map
        /// that incident brought. "" when no one is found; never guessed.</summary>
        private static string BandOf(string source, Pawn pawn, Pawn? killer)
        {
            string? name = NamedFaction(killer?.Faction);
            if (name != null) return name;
            Map.Map? map = pawn.Map;
            if (map == null) return "";
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawns;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (!string.Equals(p.spawnedByIncident, source, StringComparison.Ordinal)) continue;
                name = NamedFaction(p.Faction);
                if (name != null) return name;
            }
            return "";
        }

        private static string? NamedFaction(Faction? faction)
        {
            if (faction?.def == null || faction.def.isPlayer || !faction.def.humanlikeFaction) return null;
            return string.IsNullOrEmpty(faction.name) ? null : faction.name;
        }

        private static string? OfficeText(Pawn pawn)
        {
            Offices.OfficeDef? office = Offices.OfficeManager.OfficeOf(pawn);
            string? title = office?.role?.label;
            if (office == null || string.IsNullOrEmpty(title)) return null;
            string? place = office.scope == Offices.OfficeScope.Civilization
                ? NamedFactionOrNull(pawn.Faction)
                : SettlementOf(pawn)?.name;
            return string.IsNullOrEmpty(place) ? "the " + title : "the " + title + " of " + place;
        }

        private static string? NamedFactionOrNull(Faction? faction) =>
            faction == null || string.IsNullOrEmpty(faction.name) ? null : faction.name;

        private static World.Settlement? SettlementOf(Pawn pawn)
        {
            World.World? world = Find.World;
            if (world == null) return null;
            IReadOnlyList<World.WorldObject> objects = world.worldObjects;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is World.Settlement s && Contains(s.Citizens, pawn)) return s;
            }
            return null;
        }

        private static bool Contains(IReadOnlyList<Pawn> list, Pawn pawn)
        {
            for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], pawn)) return true;
            return false;
        }

        internal static bool IsFounder(Pawn pawn) =>
            Find.Storyteller?.moments.Arc.IsFounder(pawn.thingIDNumber) ?? false;

        /// <summary>Older than every living member of their people, and at least one other is living.</summary>
        private static bool IsEldest(Pawn pawn, Dictionary<int, Pawn> living)
        {
            if (living.Count == 0) return false;
            float age = pawn.ageTracker?.AgeBiologicalYearsFloat ?? 0f;
            foreach (Pawn p in living.Values)
            {
                if ((p.ageTracker?.AgeBiologicalYearsFloat ?? 0f) >= age) return false;
            }
            return true;
        }

        /// <summary>The living members of the dead person's people, by id.</summary>
        internal static Dictionary<int, Pawn> LivingKin(Pawn pawn)
        {
            var byId = new Dictionary<int, Pawn>();
            Faction? faction = pawn.Faction;
            if (faction == null) return byId;
            foreach (Pawn p in TownNames.LivingMembers(faction))
            {
                if (!ReferenceEquals(p, pawn)) byId[p.thingIDNumber] = p;
            }
            return byId;
        }

        private static string SurvivorsText(Pawn pawn, Dictionary<int, Pawn> living)
        {
            var parts = new List<string>();
            if (living.TryGetValue(pawn.relations.spouseId, out Pawn? spouse)) parts.Add(spouse.Label);
            int children = 0;
            foreach (int id in pawn.relations.childIds) if (living.ContainsKey(id)) children++;
            if (children > 0) parts.Add(children == 1 ? "a child" : CountWord(children) + " children");
            return JoinAnd(parts);
        }

        private static string ParentsText(Pawn pawn, Dictionary<int, Pawn> living)
        {
            var parts = new List<string>();
            if (living.TryGetValue(pawn.relations.parentIdA, out Pawn? a)) parts.Add(a.Label);
            if (living.TryGetValue(pawn.relations.parentIdB, out Pawn? b)) parts.Add(b.Label);
            return JoinAnd(parts);
        }

        private static readonly string[] Words = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };

        internal static string CountWord(int n) => n >= 0 && n < Words.Length ? Words[n] : Num(n);

        internal static string JoinAnd(List<string> parts)
        {
            if (parts.Count == 0) return "";
            if (parts.Count == 1) return parts[0];
            return string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
