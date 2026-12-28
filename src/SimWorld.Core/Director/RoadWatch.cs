using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>
    /// A watch on the roads against the outlaws: a third way of dealing with a loose band without hunting it down
    /// (Doug, Dec 27: "Outlaws should become harder, but there should be methods of dealing without outright violence").
    ///
    /// <para/><b>The real-world shape.</b> Towns that could not or would not hunt their highwaymen guarded the roads
    /// instead: the watch and ward of English towns, the convoys and escorts on the roads into market, the mounted
    /// patrols kept on the Dover and Great North roads, the guarded wagon trains of the American West. A guarded cart
    /// is a poor target, so most bands let it pass and looked elsewhere; a band that came home empty-handed drew fewer
    /// recruits than one that got away with it. The cost was the men: every man riding with the carts was a man not in
    /// the fields, and the watch had to be kept up for as long as the band was loose.
    ///
    /// <para/><b>Here.</b> The town posts <see cref="SizeFor"/> watchmen, about one for every two outlaws
    /// (<see cref="Post"/>). They leave the map the way a posse does (<see cref="AwayFromHome"/>): they neither work nor
    /// eat from the town's table while out, and the town hands them food for each shift. Shifts change every
    /// <see cref="ShiftDays"/> days, so the watch takes its turn through the town's fighters rather than keeping the same
    /// people on the roads for a year. While the watch is posted, a band that would have robbed the carts is turned back
    /// with <see cref="TurnBackChance"/> (<see cref="TryTurnBack"/>): nothing is taken, and the band does not grow
    /// (<see cref="OutlawBoldness.Notify_TurnedBack"/> undoes a turn). A band that slips past robs as before. Ending the
    /// watch (<see cref="End"/>) brings everyone home, and the watch stands down by itself once the band it was guarding
    /// against is gone (<see cref="StandDownWhy"/>): broken by a posse or a pardon, spent on the town's walls, or paid
    /// to keep off the roads. A town did not keep its men on the roads for a band that was no longer there.
    ///
    /// <para/>RimWorld has nothing like it (its colonies have no roads to keep). The numbers are judgement (UNSOURCED),
    /// pinned by tests on behaviour. The turn-back roll is seeded from the town and the tick, never the ambient stream.
    /// </summary>
    public sealed class RoadWatch : IExposable
    {
        /// <summary>The smallest watch worth posting: two, so nobody rides the roads alone.</summary>
        public const int MinWatch = 2;

        /// <summary>The largest watch the roads need: past this the carts are as guarded as they get.</summary>
        public const int MaxWatch = 8;

        /// <summary>Days each shift of the watch stays out before the next one takes over.</summary>
        public const int ShiftDays = 5;

        /// <summary>How many outlaws each watchman covers, for <see cref="TurnBackChance"/>: a watch half the band's size
        /// turns back about three bands in five.</summary>
        public const float TurnBackPerWatchmanPerOutlaw = 1.2f;

        /// <summary>The best a watch ever does: some bands always find an unguarded cart.</summary>
        public const float MaxTurnBack = 0.85f;

        private int townTile = -1;
        private int postedTick = -1;
        private int shiftTick = -1;
        private int shifts;
        private int size;
        private int timesTurnedBack;
        private int timesSlipped;
        private bool facedBand;
        private List<int> memberIds = new List<int>();
        private List<string> memberNames = new List<string>();

        /// <summary>Whether a watch is out on the roads now.</summary>
        public bool Posted => postedTick >= 0;

        /// <summary>The tile of the town keeping the watch; -1 when none is posted.</summary>
        public int TownTile => Posted ? townTile : -1;

        /// <summary>How many are out on the roads now.</summary>
        public int Watchmen => Posted ? memberIds.Count : 0;

        /// <summary>The names of those out on the roads now.</summary>
        public IReadOnlyList<string> WatchmenNames => memberNames;

        /// <summary>The tick the watch was posted; -1 when none is.</summary>
        public int PostedTick => postedTick;

        /// <summary>Bands the watch has turned back, ever.</summary>
        public int TimesTurnedBack => timesTurnedBack;

        /// <summary>Bands that slipped past the watch and robbed anyway, ever.</summary>
        public int TimesSlipped => timesSlipped;

        /// <summary>How many watchmen a band of <paramref name="band"/> calls for: one for every two outlaws, at least
        /// <see cref="MinWatch"/> and at most <see cref="MaxWatch"/>. With no band known, the smallest watch.</summary>
        public static int SizeFor(int band) =>
            band <= 0 ? MinWatch : Math.Max(MinWatch, Math.Min(MaxWatch, (band + 1) / 2));

        /// <summary>The chance a watch of <paramref name="watchmen"/> turns back a band of <paramref name="band"/>.</summary>
        public static float TurnBackChance(int watchmen, int band)
        {
            if (watchmen <= 0) return 0f;
            if (band <= 0) return MaxTurnBack;
            return Math.Min(MaxTurnBack, TurnBackPerWatchmanPerOutlaw * watchmen / band);
        }

        /// <summary>Who in <paramref name="town"/> could be sent to watch the roads now: its able fighters fit to go on
        /// foot, best first.</summary>
        public static List<Pawn> Fit(CoreSettlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            var fit = new List<Pawn>();
            foreach (Pawn p in PunitiveStrike.AbleFighters(town))
            {
                if (AwayFromHome.CanGo(town, p)) fit.Add(p);
            }
            return fit;
        }

        /// <summary>Why <paramref name="town"/> cannot post a watch of <paramref name="wanted"/> now, or null when it can.
        /// Only the impossible: a watch already out, too few fit to go.</summary>
        public string? PostRefusal(CoreSettlement town, int wanted)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (Posted) return "A watch is already out on the roads.";
            int fit = Fit(town).Count;
            if (fit < wanted)
            {
                return "Only " + Num(fit) + " in " + town.name + " are fit to keep watch on the roads; the watch needs "
                    + Num(wanted) + ".";
            }
            return null;
        }

        /// <summary>Why the watch cannot be ended now, or null when it can.</summary>
        public string? EndRefusal() => Posted ? null : "No watch is out on the roads.";

        /// <summary>
        /// Posts a watch of <paramref name="wanted"/> from <paramref name="town"/>: they leave the map, with food for the
        /// first shift from the town's stores, and the town is told. False, with nothing changed, when
        /// <see cref="PostRefusal"/> refuses.
        /// </summary>
        public bool Post(CoreSettlement town, int wanted)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (PostRefusal(town, wanted) != null) return false;
            int now = Find.TickManager.TicksGame;
            townTile = town.tile;
            postedTick = now;
            size = wanted;
            shifts = 0;
            facedBand = BandOnTheRoads(now);
            SendShift(town, now);
            Find.Storyteller.RecordChronicle("Road watch: " + AwayFromHome.Names(memberNames) + " went out to guard the roads into "
                + town.name + ".");
            Find.LetterStack.ReceiveLetter("Watch on the roads",
                AwayFromHome.Names(memberNames) + " went out to guard the carts on the roads into " + town.name + ". They take"
                + " turns every " + Num(ShiftDays) + " days, and while they are out they do no work at home. The town feeds them."
                + " End the watch to bring them back.", LetterDefOf.NeutralEvent);
            return true;
        }

        /// <summary>Brings the watch home and ends it. False when none was out.</summary>
        public bool End(string why = "")
        {
            if (!Posted) return false;
            CoreSettlement? town = AwayFromHome.HomeOrRefuge(townTile);
            BringHome(town);
            string place = town?.name ?? "the town";
            postedTick = -1;
            shiftTick = -1;
            size = 0;
            facedBand = false;
            Find.Storyteller.RecordChronicle("Road watch: the watch on the roads into " + place + " came home" + why + ".");
            Find.LetterStack.ReceiveLetter("Road watch ended",
                "The watch on the roads into " + place + " came home" + why + ", and is back at work.", LetterDefOf.NeutralEvent);
            return true;
        }

        /// <summary>Whether the watch has had a band on the roads to guard against since it was posted. A watch posted
        /// before any band showed, or while the roads were quiet, is the town's own precaution and is kept until a band
        /// comes and goes.</summary>
        public bool FacedBand => Posted && facedBand;

        /// <summary>Whether a band is loose and free to rob the roads at <paramref name="now"/>: not broken, not spent,
        /// not paid or pardoned into quiet (<see cref="OutlawRoads.Cleared"/>).</summary>
        public static bool BandOnTheRoads(int now) =>
            Find.Storyteller.raidAftermath.Outlaws.BandLoose && !OutlawRoads.Cleared(now);

        /// <summary>Why the watch should come home at <paramref name="now"/> though nobody ended it: the band it faced is
        /// gone or paid off. Null while there is still a band to guard against, or the watch never faced one.</summary>
        public string? StandDownWhy(int now)
        {
            if (!Posted || !facedBand || BandOnTheRoads(now)) return null;
            OutlawBoldness b = Find.Storyteller.raidAftermath.Outlaws;
            if (b.BandLoose && now < b.QuietUntilTick && b.QuietPaid) return ", since the band is paid to keep off the roads";
            if (!b.BandLoose) return ", now that no outlaw band is loose on the roads";
            return ", now that the roads are clear";
        }

        /// <summary>Stands the watch down once the band it faced is gone (<see cref="StandDownWhy"/>), else changes shifts
        /// when one is due. Call once per storyteller interval.</summary>
        public void WatchTick(int now)
        {
            if (!Posted) return;
            string? standDown = StandDownWhy(now);
            if (standDown != null)
            {
                End(standDown);
                return;
            }
            if (BandOnTheRoads(now)) facedBand = true;
            if (now - shiftTick < ShiftDays * GenDate.TicksPerDay) return;
            CoreSettlement? town = AwayFromHome.HomeOrRefuge(townTile);
            BringHome(town);
            if (town == null || Fit(town).Count < size)
            {
                // Too few left to keep it up: the watch lapses rather than go out short.
                memberIds.Clear();
                memberNames.Clear();
                End(", with too few left fit to take the next shift");
                return;
            }
            shifts++;
            SendShift(town, now);
        }

        /// <summary>
        /// A band of <paramref name="band"/> is about to rob <paramref name="town"/>'s carts. True when the watch turns it
        /// back: nothing is taken, the band does not grow, and the town is told. False when no watch guards this town's
        /// roads or the band slips past it (and then robs as before).
        /// </summary>
        public bool TryTurnBack(CoreSettlement town, int band) => TryTurnBack(town, band, atNight: false);

        /// <summary>The same, for thieves coming for the town itself by night (<see cref="OutlawNightTheft"/>) when
        /// <paramref name="atNight"/>: the watch on the roads in meets them first, and the line is counted as a theft
        /// that came to nothing, not a raid.</summary>
        public bool TryTurnBack(CoreSettlement town, int band, bool atNight)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (!Posted || town.tile != townTile || memberIds.Count == 0) return false;
            int now = Find.TickManager.TicksGame;
            float chance = TurnBackChance(memberIds.Count, band);
            if (!RandomStream.ChanceSeeded(chance, MurmurHash.Combine(townTile, now, 0x52574154)))
            {
                timesSlipped++;
                return false;
            }
            timesTurnedBack++;
            Find.Storyteller.raidAftermath.Outlaws.Notify_TurnedBack();
            if (atNight)
            {
                Find.Storyteller.RecordChronicle(OutlawNightTheft.ChroniclePrefix + "a band of about " + Num(band)
                    + " outlaws came for " + town.name + " by night, met the watch on the roads and turned back.");
                Find.LetterStack.ReceiveLetter("The watch turned the thieves back",
                    "A band of about " + Num(band) + " outlaws came for " + town.name + " in the night, met the watch on the"
                    + " roads in and turned back empty-handed. Nothing was taken. Outlaws who come home with nothing draw fewer to them.",
                    LetterDefOf.PositiveEvent);
                return true;
            }
            Find.Storyteller.RecordChronicle("Road watch: a band of about " + Num(band) + " outlaws found the carts into "
                + town.name + " guarded and turned back.");
            Find.LetterStack.ReceiveLetter("The watch turned the outlaws back",
                "A band of about " + Num(band) + " outlaws came for the carts on the roads into " + town.name + ", found them"
                + " guarded by the watch and turned back empty-handed. Outlaws who come home with nothing draw fewer to them.",
                LetterDefOf.PositiveEvent);
            return true;
        }

        /// <summary>The watchmen out on <paramref name="town"/>'s roads now: they meet a band before it reaches the town.</summary>
        public int WatchmenFor(CoreSettlement town) => Posted && town != null && town.tile == townTile ? memberIds.Count : 0;

        private void SendShift(CoreSettlement town, int now)
        {
            List<Pawn> fit = Fit(town);
            memberIds.Clear();
            memberNames.Clear();
            if (fit.Count == 0) return;
            // Turns: each shift starts further down the list, so the watch goes round the town's fighters.
            int start = (shifts * size) % fit.Count;
            for (int i = 0; i < size && i < fit.Count; i++)
            {
                Pawn p = fit[(start + i) % fit.Count];
                AwayFromHome.Leave(p);
                memberIds.Add(p.thingIDNumber);
                memberNames.Add(p.Label);
            }
            AwayFromHome.TakeProvisions(town, memberIds.Count * PunitiveStrike.NutritionPerHeadPerDay * ShiftDays);
            shiftTick = now;
        }

        private void BringHome(CoreSettlement? town)
        {
            if (memberIds.Count == 0) return;
            var wanted = new HashSet<int>(memberIds);
            var places = new List<CoreSettlement>();
            if (town != null) places.Add(town);
            if (Find.World != null)
            {
                foreach (CoreSettlement s in Find.World.Settlements)
                {
                    if (!ReferenceEquals(s, town)) places.Add(s);
                }
            }
            foreach (CoreSettlement s in places)
            {
                IReadOnlyList<Pawn> roster = s.Citizens;
                bool any = false;
                for (int i = 0; i < roster.Count; i++)
                {
                    Pawn p = roster[i];
                    if (p != null && !p.Dead && wanted.Remove(p.thingIDNumber))
                    {
                        p.Suspended = false;
                        any = true;
                    }
                }
                if (any) s.SyncCitizenSpawns();
            }
            memberIds.Clear();
            memberNames.Clear();
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        public void ExposeData()
        {
            Scribe_Values.Look(ref townTile, "townTile", -1);
            Scribe_Values.Look(ref postedTick, "postedTick", -1);
            Scribe_Values.Look(ref shiftTick, "shiftTick", -1);
            Scribe_Values.Look(ref shifts, "shifts");
            Scribe_Values.Look(ref size, "size");
            Scribe_Values.Look(ref timesTurnedBack, "timesTurnedBack");
            Scribe_Values.Look(ref timesSlipped, "timesSlipped");
            Scribe_Values.Look(ref facedBand, "facedBand");
            List<int>? ids = memberIds;
            Scribe_Collections.Look(ref ids, "memberIds", LookMode.Value);
            memberIds = ids ?? new List<int>();
            List<string>? names = memberNames;
            Scribe_Collections.Look(ref names, "memberNames", LookMode.Value);
            memberNames = names ?? new List<string>();
        }
    }
}
