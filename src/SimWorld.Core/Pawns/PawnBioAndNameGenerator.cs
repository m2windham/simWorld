using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Sim;

namespace SimWorld.Pawns
{
    /// <summary>
    /// Tracks full names already given out this run so <see cref="PawnBioAndNameGenerator"/> never repeats one
    /// (RimWorld: <c>Verse.PawnBioAndNameGenerator</c> keeps an in-memory "used names" set too, alongside the
    /// disk-backed name banks). Process-wide by design; tests reset it with <see cref="Clear"/>.
    /// </summary>
    public static class NameUseChecker
    {
        private static readonly HashSet<string> usedFullNames = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> usedNicks = new HashSet<string>(StringComparer.Ordinal);

        public static bool NameWordIsUsed(string fullName) => usedFullNames.Contains(fullName);

        /// <summary>Whether a <see cref="NameTriple"/> already given out goes by <paramref name="nick"/> — the
        /// test RimWorld's <c>GeneratePawnName_Shuffled</c> retries its nick against
        /// (<c>NameUseChecker.AllPawnsNamesEverUsed</c>, any <c>NameTriple</c> whose <c>Nick</c> matches).</summary>
        public static bool NickIsUsed(string nick) => usedNicks.Contains(nick);

        public static void AddName(string fullName) => usedFullNames.Add(fullName);

        public static void AddName(NameTriple name)
        {
            usedFullNames.Add(name.ToStringFull);
            usedNicks.Add(name.nick);
        }

        public static void Clear()
        {
            usedFullNames.Clear();
            usedNicks.Clear();
            TownNames.Clear();
        }

        /// <summary>
        /// Saves and restores every name the game has handed out. RimWorld needs no such thing: its
        /// <c>NameUseChecker</c> asks every pawn the game still holds, the dead among them, because RimWorld keeps
        /// dead world pawns. This port keeps nobody it does not need, and the set lived only in memory, so a
        /// reloaded game had forgotten every name in it: the fourth playtest's band lost Rasmus to a roof and a
        /// later wanderer joined as a second Rasmus. Saved with the game; on load the names of everyone still
        /// in it are added as well, which is all an older save can recover.
        /// </summary>
        public static void ExposeData()
        {
            List<string>? full = Scribe.mode == LoadSaveMode.Saving ? usedFullNames.OrderBy(n => n, StringComparer.Ordinal).ToList() : null;
            List<string>? nicks = Scribe.mode == LoadSaveMode.Saving ? usedNicks.OrderBy(n => n, StringComparer.Ordinal).ToList() : null;
            Scribe_Collections.Look(ref full, "usedFullNames", LookMode.Value);
            Scribe_Collections.Look(ref nicks, "usedNicks", LookMode.Value);
            if (Scribe.mode != LoadSaveMode.LoadingVars) return;
            Clear();
            if (full != null) usedFullNames.UnionWith(full);
            if (nicks != null) usedNicks.UnionWith(nicks);
        }

        /// <summary>Marks <paramref name="name"/> used, whatever kind of name it is.</summary>
        public static void AddName(Name? name)
        {
            switch (name)
            {
                case NameTriple triple:
                    AddName(triple);
                    break;
                case NameSingle single:
                    AddName(single.name);
                    break;
            }
        }
    }

    /// <summary>
    /// Generates names for freshly generated pawns (RimWorld: <c>RimWorld.PawnBioAndNameGenerator</c>, minus the
    /// scenario-linked "fixed bio" half — nothing here reads a story file). Humanlike pawns get a
    /// <see cref="NameTriple"/> drawn from gendered <see cref="NameBankDef"/> pools; everything else gets a single
    /// name (RimWorld's <c>NameSingle</c>).
    /// </summary>
    public static class PawnBioAndNameGenerator
    {
        private const int MaxTries = 50;

        /// <summary>
        /// A first + last name from the loaded banks, retried until its full name has not been given yet this
        /// run, and the name the pawn goes by, which is what every readout shows
        /// (<see cref="NameTriple.ToStringShort"/>).
        /// <para/>
        /// <b>The nick is RimWorld's</b> (<c>PawnBioAndNameGenerator.GeneratePawnName_Shuffled</c>, recalled from
        /// the decompiled source): 15% a nickname from the nick bank, otherwise the first or the last name
        /// evenly. <b>It is kept unique among the living of the pawn's own people</b> (<see cref="TownNames"/>),
        /// not among every name the process ever handed out: raiders and traders draw from their own people's
        /// pool and no longer use up the town's, and a name frees again when its bearer dies. A drawn name whose
        /// first and last are both answered to is drawn again rather than kept (RimWorld kept its fiftieth try,
        /// which is how a town came to hold two Quinleys); when every draw is taken the pawn gets a byname
        /// (<see cref="TownNames.Byname"/>). A pawn of no people is checked against the process-wide set, as
        /// before. Pinned by behaviour in <c>PawnNameTests</c> and <c>TownNamesTests</c>, not by the constants.
        /// </para>
        /// </summary>
        public static NameTriple GeneratePawnName(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            // Naming draws from its own stream, seeded by exactly one draw from the caller's, so how many names
            // a crowded town has to try never shifts anything rolled after it (a pawn's lifespan, traits, gear):
            // the same seed makes the same people whatever names were already taken.
            Rand.PushState(Rand.Int);
            try
            {
                return GeneratePawnNameInner(pawn);
            }
            finally
            {
                Rand.PopState();
            }
        }

        private static NameTriple GeneratePawnNameInner(Pawn pawn)
        {
            Gender gender = pawn.gender == Gender.None ? Gender.Male : pawn.gender;

            // The names already answered to (TownNames): among the living of the pawn's own people when it has
            // one, so a raid party draws from its own pool and leaves the town's alone; the process-wide set
            // for a pawn of no people, as before.
            Factions.Faction? faction = pawn.Faction;
            HashSet<string>? living = faction != null ? TownNames.LivingNicks(faction, pawn) : null;
            bool Taken(string nick) => living != null ? living.Contains(nick) : NameUseChecker.NickIsUsed(nick);

            string first = RandomNameFromBank(gender, NameSlot.First) ?? "Ash";
            string last = RandomNameFromBank(Gender.None, NameSlot.Last) ?? "Colony";
            string? fallbackFirst = null;
            string fallbackLast = last;
            for (int tries = 0; tries < MaxTries; tries++)
            {
                if (tries > 0)
                {
                    first = RandomNameFromBank(gender, NameSlot.First) ?? first;
                    last = RandomNameFromBank(Gender.None, NameSlot.Last) ?? last;
                }
                string? nick = FreeNick(gender, first, last, Taken);
                if (nick == null)
                {
                    if (fallbackFirst == null)
                    {
                        fallbackFirst = first;
                        fallbackLast = last;
                    }
                    continue;
                }
                var candidate = new NameTriple(first, nick, last);
                if (!NameUseChecker.NameWordIsUsed(candidate.ToStringFull)) return Issue(pawn, candidate);
            }

            // Every draw left a living neighbour with the same name, or a full name already given: a byname, as
            // a village tells two of the same name apart (TownNames.Byname).
            if (fallbackFirst != null)
            {
                float age = pawn.ageTracker?.AgeBiologicalYearsFloat ?? 0f;
                var taken = living ?? new HashSet<string>(StringComparer.Ordinal);
                string by = TownNames.Byname(fallbackFirst, fallbackLast, age, taken,
                    f => faction != null ? TownNames.EldestBearerAge(faction, f) : null);
                var bynamed = new NameTriple(fallbackFirst, by, fallbackLast);
                if (!NameUseChecker.NameWordIsUsed(bynamed.ToStringFull)) return Issue(pawn, bynamed);
                first = fallbackFirst;
                last = fallbackLast;
            }

            // Every drawn combination collided (an exhausted or tiny name bank): number the surname so
            // generation never fails outright.
            for (int suffix = 2; ; suffix++)
            {
                var candidate = new NameTriple(first, first, last + suffix.ToString(CultureInfo.InvariantCulture));
                if (!NameUseChecker.NameWordIsUsed(candidate.ToStringFull)) return Issue(pawn, candidate);
            }
        }

        private static NameTriple Issue(Pawn pawn, NameTriple name)
        {
            NameUseChecker.AddName(name);
            pawn.Name = name;
            TownNames.NoteNamed(pawn);
            return name;
        }

        /// <summary>RimWorld's nick choice (see <see cref="GeneratePawnName"/>): 15% a nickname from the bank,
        /// otherwise the first or the last name evenly, retried against the names already answered to; then the
        /// first name, then the last, plainly. Null when all of them are taken, so the caller can draw another
        /// name rather than keep a taken one, which is what RimWorld did after its fiftieth try and what put two
        /// Quinleys in one town.</summary>
        private static string? FreeNick(Gender gender, string first, string last, Func<string, bool> taken)
        {
            for (int tries = 0; tries < NickTries; tries++)
            {
                string nick;
                if (Rand.Value < 0.15f)
                {
                    Gender nickGender = Rand.Value < 0.8f ? Gender.None : gender;
                    nick = RandomNameFromBank(nickGender, NameSlot.Nick) ?? first;
                }
                else
                {
                    nick = Rand.Value < 0.5f ? first : last;
                }
                if (!taken(nick)) return nick;
            }
            if (!taken(first)) return first;
            if (!taken(last)) return last;
            return null;
        }

        /// <summary>Random tries at a nick for one drawn name before falling back to the first and then the last
        /// name plainly. Few, because a taken name is better answered by drawing another than by retrying the
        /// same two words: this port's own number.</summary>
        private const int NickTries = 4;

        /// <summary>Non-humanlike pawns get one name from a name bank sharing the race's gender-less first-name
        /// pool if one is loaded, numbered to stay unique; else none, and they go by their kind ("muffalo"), as
        /// RimWorld's wild animals do. Numbering the race's label instead made tags like "muffalo17" that the
        /// second playtest read as names.</summary>
        public static Name? GenerateName(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            string? baseName = RandomNameFromBank(Gender.None, NameSlot.First);
            if (baseName == null) return null;

            string candidate = baseName;
            int suffix = 1;
            while (NameUseChecker.NameWordIsUsed(candidate))
            {
                suffix++;
                candidate = baseName + suffix.ToString(CultureInfo.InvariantCulture);
            }
            NameUseChecker.AddName(candidate);
            return new NameSingle(candidate);
        }

        /// <summary>
        /// A household surname, drawn from the same <see cref="NameSlot.Last"/> pools individual pawns use.
        /// Households are named at founding (<see cref="FamilyManager"/>); unlike pawn names these are not
        /// forced unique, because two unrelated houses sharing a name is ordinary rather than a bug.
        /// </summary>
        public static string GenerateSurname()
        {
            return RandomNameFromBank(Gender.None, NameSlot.Last) ?? "Nameless";
        }

        private static string? RandomNameFromBank(Gender gender, NameSlot slot)
        {
            List<string> pool = DefDatabase<NameBankDef>.AllDefsListForReading
                .Where(bank => bank.slot == slot && (bank.gender == gender || bank.gender == Gender.None))
                .SelectMany(bank => bank.names)
                .ToList();
            return pool.Count == 0 ? null : Rand.Element((IReadOnlyList<string>)pool);
        }
    }
}
