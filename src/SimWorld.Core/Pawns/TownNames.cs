using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Pawns
{
    /// <summary>
    /// The names a people's living members go by, so that no two of them answer to the same one
    /// (engagement lane L4, stories blueprint A; backlog 89).
    ///
    /// <para/><b>Why the living, and why one's own people.</b> <see cref="NameUseChecker"/> kept one set of
    /// every name the process had ever handed out, raiders and traders included. A town's 160 names were spent
    /// by the bands that came to burn it, and once the pool ran dry the generator kept a name a neighbour
    /// already went by: builder-99 buried a Corrin, an Eastwick and an Ines twice each, and a chronicle line
    /// read "Quinley and Quinley became lovers". A village never minded a name being used by strangers over
    /// the hill, or by someone long buried; it minded two Johns at the same well, and that is the rule kept
    /// here: a name is taken while a living member of the same people goes by it.
    ///
    /// <para/><b>Who counts as living and ours.</b> The citizens of every settlement the people own, anyone of
    /// that people on a live map, anyone of it held away from every roster (a captive over the hills, a caravan on
    /// the road: <see cref="World.WorldObject.PeopleHeldHere"/>), and anyone named for that people in the last day
    /// who may not be on either roster yet (a founding band is named one by one before any of it is placed). Read live each time, so it
    /// cannot drift from the rosters it reads; nothing here is saved.
    ///
    /// <para/><b>When the name is still taken: a byname.</b> English villages full of Johns grew bynames
    /// ("John atte Wood", "John son of William", "young John"), which is where surnames came from between 1100
    /// and 1400. <see cref="Byname"/> does the same: "the Younger" when every other bearer is older, the full
    /// name when that is free, then "the Third", "the Fourth".
    /// </summary>
    public static class TownNames
    {
        /// <summary>How long a freshly named pawn holds its name before it has to be on a roster to keep
        /// it: long enough for a band, a raid party or a newborn to be placed, short enough that a raider who
        /// never arrived frees the name by the next day.</summary>
        public const int PendingTicks = GenDate.TicksPerDay;

        /// <summary>Per thread, as <see cref="Find"/>'s own services are: a test or a bench run on another
        /// thread has a game of its own.</summary>
        [ThreadStatic] private static List<(Pawn Pawn, int Tick)>? recentList;

        private static List<(Pawn Pawn, int Tick)> recent => recentList ??= new List<(Pawn, int)>();

        /// <summary>Forgets every pending name. <see cref="NameUseChecker.Clear"/> calls it, so a fresh game
        /// (or a fresh test) starts with nobody pending.</summary>
        public static void Clear() => recentList?.Clear();

        /// <summary>Records that <paramref name="pawn"/> was just named, so the next pawn named for the same
        /// people sees it before it reaches a roster.</summary>
        internal static void NoteNamed(Pawn pawn)
        {
            if (pawn?.Faction == null) return;
            int now = Now();
            recent.RemoveAll(e => e.Pawn.Dead || now - e.Tick > PendingTicks || e.Tick > now);
            recent.Add((pawn, now));
        }

        /// <summary>
        /// The names (<see cref="Name.ToStringShort"/>) the living humanlike members of
        /// <paramref name="faction"/> go by right now, <paramref name="except"/> left out. Empty, never null,
        /// for a people with nobody alive.
        /// </summary>
        public static HashSet<string> LivingNicks(Faction faction, Pawn? except = null)
        {
            var nicks = new HashSet<string>(StringComparer.Ordinal);
            foreach (Pawn p in LivingMembers(faction))
            {
                if (ReferenceEquals(p, except)) continue;
                string? nick = p.Name?.ToStringShort;
                if (!string.IsNullOrEmpty(nick)) nicks.Add(nick!);
            }
            return nicks;
        }

        /// <summary>How many living members of <paramref name="faction"/> share a name with another living
        /// member: 0 is the rule holding. For the bench's <c>namesDuplicateAlive=</c> reading.</summary>
        public static int DuplicateNicksAlive(Faction faction)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Pawn p in LivingMembers(faction))
            {
                string? nick = p.Name?.ToStringShort;
                if (string.IsNullOrEmpty(nick)) continue;
                counts.TryGetValue(nick!, out int n);
                counts[nick!] = n + 1;
            }
            int dup = 0;
            foreach (int n in counts.Values) if (n > 1) dup += n;
            return dup;
        }

        /// <summary>Every living humanlike member of <paramref name="faction"/> this process can see, each
        /// once: settlement rosters, live maps, and anyone named for it in the last
        /// <see cref="PendingTicks"/>.</summary>
        public static IEnumerable<Pawn> LivingMembers(Faction faction)
        {
            if (faction == null) yield break;
            var seen = new HashSet<Pawn>();

            World.World? world = Find.World;
            if (world != null)
            {
                IReadOnlyList<World.WorldObject> objects = world.worldObjects;
                for (int i = 0; i < objects.Count; i++)
                {
                    // Held away from every roster (a captive over the hills, a caravan on the road), and still ours.
                    foreach (Pawn held in objects[i].PeopleHeldHere)
                    {
                        if (ReferenceEquals(held.Faction, faction) && Counts(held) && seen.Add(held)) yield return held;
                    }
                    if (!(objects[i] is World.Settlement s) || !ReferenceEquals(s.faction, faction)) continue;
                    IReadOnlyList<Pawn> citizens = s.Citizens;
                    for (int c = 0; c < citizens.Count; c++)
                    {
                        Pawn p = citizens[c];
                        if (Counts(p) && seen.Add(p)) yield return p;
                    }
                }
            }

            Game? game = Find.CurrentGame;
            if (game != null)
            {
                foreach (Map.Map map in game.Maps)
                {
                    IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawns;
                    for (int i = 0; i < pawns.Count; i++)
                    {
                        Pawn p = pawns[i];
                        if (ReferenceEquals(p.Faction, faction) && Counts(p) && seen.Add(p)) yield return p;
                    }
                }
            }

            int now = Now();
            for (int i = 0; i < recent.Count; i++)
            {
                (Pawn p, int tick) = recent[i];
                if (tick > now || now - tick > PendingTicks) continue;
                if (ReferenceEquals(p.Faction, faction) && Counts(p) && seen.Add(p)) yield return p;
            }
        }

        private static bool Counts(Pawn? p) => p != null && !p.Dead && p.RaceProps.Humanlike;

        /// <summary>
        /// How long the town remembers one of its dead by name for a child's naming (backlog 105): twenty years, about
        /// a generation, the span over which most of the living knew them. A baby given the name of a neighbour buried
        /// last spring reads in every later line as the dead come back; one given the name of somebody nobody living
        /// remembers is simply a name. A child named on purpose for a dead grandparent or sibling is the exception
        /// (<see cref="FamilyManager.NamedForTheDeadChance"/>), and the birth line says whom they were named for.
        /// This port's own figure for "a generation".
        /// </summary>
        public const int RemembranceYears = 20;

        /// <summary>
        /// The names every living humanlike person this game holds goes by, of every people: on any settlement's roster
        /// or on any live map (<see cref="LivingMembers"/> over every people, plus anyone of no people on a map),
        /// <paramref name="except"/> left out. A baby born in the town avoids them all, so no child of ours takes the
        /// name of a raider in the yard, a captive in the stockade, or a neighbour people's chief (backlog 105).
        /// </summary>
        public static HashSet<string> EveryLivingNick(Pawn? except = null)
        {
            var nicks = new HashSet<string>(StringComparer.Ordinal);
            void Add(Pawn p)
            {
                if (ReferenceEquals(p, except) || !Counts(p)) return;
                string? nick = p.Name?.ToStringShort;
                if (!string.IsNullOrEmpty(nick)) nicks.Add(nick!);
            }

            World.World? world = Find.World;
            if (world != null)
            {
                IReadOnlyList<World.WorldObject> objects = world.worldObjects;
                for (int i = 0; i < objects.Count; i++)
                {
                    foreach (Pawn held in objects[i].PeopleHeldHere) Add(held);
                    if (!(objects[i] is World.Settlement s)) continue;
                    IReadOnlyList<Pawn> citizens = s.Citizens;
                    for (int c = 0; c < citizens.Count; c++) Add(citizens[c]);
                }
            }
            Game? game = Find.CurrentGame;
            if (game != null)
            {
                foreach (Map.Map map in game.Maps)
                {
                    IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawns;
                    for (int i = 0; i < pawns.Count; i++) Add(pawns[i]);
                }
            }
            int now = Now();
            for (int i = 0; i < recent.Count; i++)
            {
                (Pawn p, int tick) = recent[i];
                if (tick <= now && now - tick <= PendingTicks) Add(p);
            }
            return nicks;
        }

        /// <summary>
        /// The names a baby of <paramref name="faction"/> should not be given: every living person's
        /// (<see cref="EveryLivingNick"/>) and, for the player's own people, the names of its dead still remembered
        /// (<see cref="RemembranceYears"/>, read off <see cref="FamilyManager.RememberedDeadList"/>).
        /// </summary>
        public static HashSet<string> RememberedNicks(Faction? faction, Pawn? except = null)
        {
            HashSet<string> nicks = EveryLivingNick(except);
            Faction? player = Find.FactionManager?.OfPlayer;
            if (faction == null || !ReferenceEquals(faction, player)) return nicks;
            int now = Now();
            IReadOnlyList<RememberedDead> dead = Find.FamilyManager.RememberedDeadList;
            for (int i = 0; i < dead.Count; i++)
            {
                RememberedDead d = dead[i];
                if (now - d.deathTick > RemembranceYears * GenDate.TicksPerYear) continue;
                if (!string.IsNullOrEmpty(d.nick)) nicks.Add(d.nick);
            }
            return nicks;
        }

        /// <summary>
        /// A byname for <paramref name="first"/> when every plain choice is taken: "Corrin the Younger" when
        /// every living Corrin is older than <paramref name="ageYears"/>, else "Corrin Ashgrove" (the full name
        /// said in full, as a village tells two Corrins apart), else "Corrin the Third", "the Fourth" and on.
        /// Never null; falls back to a numbered name only when even the ordinals are spent.
        /// </summary>
        public static string Byname(string first, string last, float ageYears, IReadOnlyCollection<string> taken,
            Func<string, float?> eldestBearerAge)
        {
            if (taken == null) throw new ArgumentNullException(nameof(taken));
            bool Free(string n) => !Contains(taken, n);

            float? other = eldestBearerAge?.Invoke(first);
            string younger = first + " the Younger";
            if (other.HasValue && other.Value > ageYears && Free(younger)) return younger;

            if (last.Length > 0)
            {
                string full = first + " " + last;
                if (Free(full)) return full;
            }

            for (int i = 0; i < Ordinals.Length; i++)
            {
                string n = first + " the " + Ordinals[i];
                if (Free(n)) return n;
            }
            for (int i = 2; ; i++)
            {
                string n = first + " " + i.ToString(CultureInfo.InvariantCulture);
                if (Free(n)) return n;
            }
        }

        private static readonly string[] Ordinals = { "Third", "Fourth", "Fifth", "Sixth", "Seventh", "Eighth", "Ninth", "Tenth" };

        private static bool Contains(IReadOnlyCollection<string> set, string n)
        {
            if (set is HashSet<string> h) return h.Contains(n);
            foreach (string s in set) if (string.Equals(s, n, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>The age of the oldest living member of <paramref name="faction"/> whose own first name is
        /// <paramref name="first"/>, or null when nobody living has it.</summary>
        public static float? EldestBearerAge(Faction faction, string first)
        {
            float? best = null;
            foreach (Pawn p in LivingMembers(faction))
            {
                if (!(p.Name is NameTriple t) || t.first != first) continue;
                float age = p.ageTracker?.AgeBiologicalYearsFloat ?? 0f;
                if (!best.HasValue || age > best.Value) best = age;
            }
            return best;
        }

        private static int Now() => Find.TickManager?.TicksGame ?? 0;
    }
}
