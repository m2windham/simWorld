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

        /// <summary>
        /// The names (<see cref="Name.ToStringShort"/>) the player's own people have gone by, living or dead
        /// (backlog 133). A raider, refugee, wanderer or captive drawn later avoids them: chaotic-99 had a Red Horde
        /// raider "Ivorine" cut down a child while the town's own Ivorine lived, and builder-101 took in a refugee
        /// "Eastwick" fifty days after burying its elder Eastwick, so every letter after named one man for two. A
        /// real town tells same-named people apart by a byname; a stranger arriving with the name of the dead
        /// elder reads as the dead walking. A child born into the town is not held to it: naming a baby for a
        /// grandparent is ordinary. Per thread, as <see cref="TownNames"/> is, so one bench game's people never
        /// shape another's names.
        /// </summary>
        [ThreadStatic] private static HashSet<string>? playerNicksSet;

        private static HashSet<string> playerNicks => playerNicksSet ??= new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Every name the player's people have gone by, living or dead.</summary>
        public static IEnumerable<string> PlayerNicks => playerNicks;

        /// <summary>Whether one of the player's people, living or dead, has gone by <paramref name="nick"/>.</summary>
        public static bool PlayerNickIsUsed(string nick) => playerNicks.Contains(nick);

        /// <summary>Records that one of the player's people goes by <paramref name="nick"/>.</summary>
        public static void AddPlayerNick(string? nick)
        {
            if (!string.IsNullOrEmpty(nick)) playerNicks.Add(nick!);
        }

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
            playerNicksSet?.Clear();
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
            List<string>? ours = Scribe.mode == LoadSaveMode.Saving ? playerNicks.OrderBy(n => n, StringComparer.Ordinal).ToList() : null;
            Scribe_Collections.Look(ref full, "usedFullNames", LookMode.Value);
            Scribe_Collections.Look(ref nicks, "usedNicks", LookMode.Value);
            Scribe_Collections.Look(ref ours, "playerNicks", LookMode.Value);
            if (Scribe.mode != LoadSaveMode.LoadingVars) return;
            Clear();
            if (full != null) usedFullNames.UnionWith(full);
            if (nicks != null) usedNicks.UnionWith(nicks);
            if (ours != null) playerNicks.UnionWith(ours);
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
        public static NameTriple GeneratePawnName(Pawn pawn) => GeneratePawnName(pawn, newborn: false);

        /// <summary>As <see cref="GeneratePawnName(Pawn)"/>; a pawn that is not <paramref name="newborn"/> also
        /// avoids every name the player's people have gone by, living or dead
        /// (<see cref="NameUseChecker.PlayerNickIsUsed"/>), while the name bank allows.</summary>
        public static NameTriple GeneratePawnName(Pawn pawn, bool newborn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            // Naming draws from its own stream, seeded by exactly one draw from the caller's, so how many names
            // a crowded town has to try never shifts anything rolled after it (a pawn's lifespan, traits, gear):
            // the same seed makes the same people whatever names were already taken.
            Rand.PushState(Rand.Int);
            try
            {
                return GeneratePawnNameInner(pawn, newborn);
            }
            finally
            {
                Rand.PopState();
            }
        }

        private static NameTriple GeneratePawnNameInner(Pawn pawn, bool newborn)
        {
            Gender gender = pawn.gender == Gender.None ? Gender.Male : pawn.gender;

            // The names already answered to (TownNames): among the living of the pawn's own people when it has
            // one, so a raid party draws from its own pool and leaves the town's alone; the process-wide set
            // for a pawn of no people, as before.
            Factions.Faction? faction = pawn.Faction;
            HashSet<string>? living = faction != null ? TownNames.LivingNicks(faction, pawn) : null;

            // Anyone arriving from outside (a raider, a refugee, a wanderer, a captive) also keeps clear of the
            // player's people, the dead among them (backlog 133). The living are read in first, so a refugee who
            // joined and has since died is still remembered.
            Factions.Faction? player = newborn ? null : Find.FactionManager.OfPlayer;
            if (player != null)
            {
                foreach (string nick in TownNames.LivingNicks(player, pawn)) NameUseChecker.AddPlayerNick(nick);
                if (living != null) living.UnionWith(PlayerNicksExcept(pawn));
            }
            // Nor does anyone, born here or arriving, take the name of a living member of another people
            // (round 4 blind review: a town's newborn Katrine and Red Tribe's Katrine, who later took that people's
            // eldership, were both "Katrine" in every letter; earlier reviews found Gallow and Palewind shared across
            // peoples). Neighbouring peoples share a stock of names, and annals told them apart by where they came
            // from; letters here name a person by one word, so the one word has to be theirs among the living. The
            // dead are not held to it, so a large world does not run the name bank dry.
            if (living != null) living.UnionWith(OtherPeoplesNicks(faction!, player, pawn));
            // Nor is anyone who is or meets the town called by a surname a household of the town already carries
            // (round 4 blind review, handsoff-99: a wanderer called Meadowsweet joined a town with a Meadowsweet
            // household, wed, and "the Meadowsweet household is founded" a second time). A village tells its
            // families apart by surname, so a man known only as Meadowsweet reads as one of them.
            Factions.Faction? town = Find.FactionManager?.OfPlayer;
            if (living != null && town != null && (player != null || ReferenceEquals(faction, town)))
                living.UnionWith(TownSurnames(town, pawn));
            bool Taken(string nick) => living != null ? living.Contains(nick)
                : NameUseChecker.NickIsUsed(nick) || (player != null && NameUseChecker.PlayerNickIsUsed(nick));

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

        /// <summary>The names the living members of every visible people other than <paramref name="own"/> and
        /// <paramref name="player"/> (each already read) answer to, <paramref name="pawn"/> itself left out.</summary>
        private static IEnumerable<string> OtherPeoplesNicks(Factions.Faction own, Factions.Faction? player, Pawn pawn)
        {
            Factions.FactionManager? manager = Find.FactionManager;
            if (manager == null) yield break;
            IReadOnlyList<Factions.Faction> all = manager.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                Factions.Faction f = all[i];
                if (f == null || ReferenceEquals(f, own) || ReferenceEquals(f, player) || f.def == null || f.def.hidden) continue;
                foreach (string nick in TownNames.LivingNicks(f, pawn)) yield return nick;
            }
        }

        /// <summary>The surnames the living of the player's people carry, <paramref name="pawn"/>'s own record left
        /// out.</summary>
        private static IEnumerable<string> TownSurnames(Factions.Faction town, Pawn pawn)
        {
            foreach (Pawn p in TownNames.LivingMembers(town))
            {
                if (ReferenceEquals(p, pawn) || !(p.Name is NameTriple t) || string.IsNullOrEmpty(t.last)) continue;
                yield return t.last;
            }
        }

        /// <summary>The player's people's names, the one <paramref name="pawn"/> already bears left out (a
        /// pawn renamed keeps the right to its own name).</summary>
        private static IEnumerable<string> PlayerNicksExcept(Pawn pawn)
        {
            string? own = pawn.Name?.ToStringShort;
            foreach (string nick in NameUseChecker.PlayerNicks)
            {
                if (!string.Equals(nick, own, StringComparison.Ordinal)) yield return nick;
            }
        }

        private static NameTriple Issue(Pawn pawn, NameTriple name)
        {
            NameUseChecker.AddName(name);
            Factions.Faction? player = pawn.Faction != null ? Find.FactionManager.OfPlayer : null;
            if (player != null && ReferenceEquals(pawn.Faction, player)) NameUseChecker.AddPlayerNick(name.ToStringShort);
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

        /// <summary>A first name from the banks for <paramref name="gender"/> that nobody in <paramref name="taken"/> goes
        /// by, or null after <see cref="MaxTries"/> draws (an exhausted bank): the caller then gives a byname.</summary>
        internal static string? FreeFirstName(Gender gender, HashSet<string> taken)
        {
            Gender g = gender == Gender.None ? Gender.Male : gender;
            for (int tries = 0; tries < MaxTries; tries++)
            {
                string? first = RandomNameFromBank(g, NameSlot.First);
                if (first == null) return null;
                if (!taken.Contains(first)) return first;
            }
            return null;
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
