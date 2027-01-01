using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>
    /// Outlaws steal from a small town by night instead of attacking it (Doug, Dec 28: outlaws do night theft
    /// instead of attacks against towns under about 15 people).
    ///
    /// <para/><b>What was wrong.</b> An outlaw band is never fewer than three (<see cref="OutlawBand.TopUp"/>), the
    /// quiet-roads rule brings one for certain after a quiet spell (<see cref="OutlawBand.RoadsQuiet"/>), and a band
    /// kept to the roads only when the town's fighters outnumbered it four to one (since two to one)
    /// (<see cref="OutlawRoads.KeepToTheRoads"/>). A camp of three to eight therefore had three armed outlaws storming
    /// it by about day 50: a fight to the death over a handful of sacks.
    ///
    /// <para/><b>The real-world shape.</b> Frontier homesteads and small hamlets lost stores and livestock to thieves
    /// in the night far more often than they were stormed: horse and cattle stealing in the American West and on the
    /// Australian frontier, the reivers lifting cattle off border farms, grain taken from an unwatched barn. Thieves
    /// wanted the goods, not a fight with a family defending its home, and a place of a dozen people could not keep a
    /// watch awake all night. So a band that would come for a town under <see cref="SmallTownBelow"/> people steals
    /// instead (<see cref="Steal"/>): a head of livestock or a load of food for each thief, and some silver, with nobody
    /// hurt. The take is held to <see cref="MaxTownDays"/> of the town's eating and <see cref="MaxShareOfStores"/> of
    /// the food it holds, so a theft hurts without starving the town outright.
    ///
    /// <para/>It counts for the outlaw systems as a road robbery does: the band has got away with it
    /// (<see cref="OutlawBoldness.Notify_Robbed(int, int)"/>), so it is loose and the town can send a posse, post a watch,
    /// pay or pardon it. A watch on the roads may turn the thieves back before they reach the town
    /// (<see cref="RoadWatch.TryTurnBack(CoreSettlement, int, bool)"/>). The chronicle line counts as a robbery, never
    /// as a raid met or beaten off (<see cref="CountsAsRobbery"/>). SimWorld's own rule; <see cref="SmallTownBelow"/>
    /// is the owner's figure, the rest is judgement (UNSOURCED), pinned by tests on behaviour. No random draw.
    /// </summary>
    public static class OutlawNightTheft
    {
        /// <summary>A town with fewer living townspeople than this is stolen from by night rather than attacked. The
        /// owner's figure (Doug, Dec 28: "towns under about 15 people").</summary>
        public const int SmallTownBelow = 15;

        /// <summary>A night theft takes no more food than this many days of the whole town's eating.</summary>
        public const float MaxTownDays = 2f;

        /// <summary>A night theft takes no more than this share of the food the town holds: the rest is in the houses,
        /// in a second store, or simply more than a few thieves can carry off unseen.</summary>
        public const float MaxShareOfStores = 0.25f;

        /// <summary>One head of livestock for every this many in the herd may be driven off: a few beasts, quietly, not
        /// the whole herd.</summary>
        public const int HerdPerHeadTaken = 3;

        /// <summary>The chronicle line's prefix.</summary>
        public const string ChroniclePrefix = "Thieves in the night: ";

        /// <summary>The living townspeople of <paramref name="town"/>, enemy captives left out
        /// (<see cref="GameEnder.LivingTownspeople"/>).</summary>
        public static int People(CoreSettlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            return GameEnder.LivingTownspeople(new[] { town });
        }

        /// <summary>Whether a band coming for <paramref name="town"/> steals by night rather than attacks: fewer than
        /// <see cref="SmallTownBelow"/> people live there.</summary>
        public static bool StealsAtNight(CoreSettlement town) => People(town) < SmallTownBelow;

        /// <summary>Whether a band of <paramref name="band"/> would attack <paramref name="town"/> itself: it neither keeps
        /// to the roads nor steals by night.</summary>
        public static bool AttacksTown(CoreSettlement town, int band) =>
            !OutlawRoads.KeepToTheRoads(town, band) && !StealsAtNight(town);

        /// <summary>Whether a chronicle headline is an outlaw firing that did not come at the town as a raid: a road
        /// robbery or a night theft. The raid incident is recorded beside it, and the counts take one from the other.</summary>
        public static bool CountsAsRobbery(string? head) =>
            head != null && (head.StartsWith(OutlawRoads.ChroniclePrefix, StringComparison.Ordinal)
                || head.StartsWith(ChroniclePrefix, StringComparison.Ordinal));

        /// <summary>What a night theft took.</summary>
        public readonly struct Theft
        {
            public Theft(int band, float nutrition, int silver, IReadOnlyList<(string Label, string Plural)> livestock)
            {
                Band = band;
                Nutrition = nutrition;
                Silver = silver;
                Livestock = livestock;
            }

            /// <summary>How many thieves came.</summary>
            public int Band { get; }

            /// <summary>Food taken, in nutrition.</summary>
            public float Nutrition { get; }

            /// <summary>Silver taken.</summary>
            public int Silver { get; }

            /// <summary>The kind of each beast driven off, for one and for more, one entry a head.</summary>
            public IReadOnlyList<(string Label, string Plural)> Livestock { get; }

            /// <summary>Food taken, in days of one person's eating.</summary>
            public float PersonDays => Nutrition / PunitiveStrike.NutritionPerHeadPerDay;

            /// <summary>The food and silver as a road robbery, for the wording the two share.</summary>
            public OutlawRoads.Robbery AsRobbery => new OutlawRoads.Robbery(Band, Nutrition, Silver);
        }

        /// <summary>The most food a night theft may take from <paramref name="town"/>, in nutrition:
        /// <see cref="MaxTownDays"/> of its eating and <see cref="MaxShareOfStores"/> of what it holds, whichever is less.</summary>
        public static float FoodCap(CoreSettlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            float held = 0f;
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(town)) held += count * food.ingestible!.nutrition;
            float eating = MaxTownDays * Math.Max(1, People(town)) * PunitiveStrike.NutritionPerHeadPerDay;
            return Math.Max(0f, Math.Min(eating, MaxShareOfStores * held));
        }

        /// <summary>
        /// A band of <paramref name="band"/> outlaws (<paramref name="outlaws"/>) steals from <paramref name="town"/> by
        /// night: a few head of livestock (<see cref="HerdPerHeadTaken"/>, one a thief at most, the most valuable first),
        /// a load of food for each thief left (<see cref="OutlawRoads.DaysOfFoodPerRobber"/>, held to
        /// <see cref="FoodCap"/>), and silver (<see cref="OutlawRoads.SilverPerRobber"/> a thief). Nobody is hurt. Counts
        /// as a robbery for the band, tells the town, and offers a posse. Costs no random draw.
        /// </summary>
        public static Theft Steal(CoreSettlement town, int band, Faction? outlaws)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            band = Math.Max(1, band);

            var livestock = new List<(string Label, string Plural)>();
            Map.Map? map = town.InteriorMap;
            if (map != null && town.faction != null)
            {
                List<Pawn> herd = RaidSpoils.HerdWithinReach(map, town.faction, outlaws);
                int heads = Math.Min(band, herd.Count / HerdPerHeadTaken);
                // Most valuable first, ties by id, as raiders drive them (RaidSpoils.DriveOffLivestock).
                herd.Sort((a, b) =>
                {
                    int byValue = RaidSpoils.ValueOfHead(b).CompareTo(RaidSpoils.ValueOfHead(a));
                    return byValue != 0 ? byValue : a.thingIDNumber.CompareTo(b.thingIDNumber);
                });
                for (int i = 0; i < heads; i++)
                {
                    Pawn beast = herd[i];
                    PawnKindDef? kind = beast.kindDef ?? DefDatabase<PawnKindDef>.GetNamedSilentFail(beast.def.defName);
                    string label = kind?.label ?? beast.def.label ?? beast.def.defName;
                    livestock.Add((label, kind != null ? kind.LabelFor(2) : LabelPlural.Of(label)));
                    beast.jobs?.EndCurrentJob(AI.JobCondition.InterruptForced, startNewJob: false);
                    beast.SetFaction(outlaws);
                    beast.DeSpawn();
                }
            }

            // Each thief not driving a beast carries a load of food, never past what the town can lose.
            int carriers = band - livestock.Count;
            float wanted = Math.Min(carriers * OutlawRoads.DaysOfFoodPerRobber * PunitiveStrike.NutritionPerHeadPerDay, FoodCap(town));
            float took = 0f;
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(town))
            {
                if (took >= wanted) break;
                float each = food.ingestible!.nutrition;
                if (each <= 0f) continue;
                // Rounded down, so the take never passes the cap.
                int units = Math.Min(count, (int)Math.Floor((wanted - took) / each + 1e-4f));
                if (units <= 0) continue;
                town.AddStore(food, -units);
                took += units * each;
            }

            int silver = 0;
            ThingDef? silverDef = EconomyThingDefOf.Silver;
            // Coin behind a strongroom's whole walls is out of a thief's reach (Building.Strongroom, buildings lane B5).
            if (silverDef != null && !Building.Strongroom.Protects(town, silverDef))
            {
                silver = Math.Min(town.StoreCountOf(silverDef), band * OutlawRoads.SilverPerRobber);
                if (silver > 0) town.AddStore(silverDef, -silver);
            }
            var theft = new Theft(band, took, silver, livestock);

            string place = RefugeeTerms.PlaceLabel(town);
            int people = People(town);
            OutlawBoldness boldness = Find.Storyteller.raidAftermath.Outlaws;
            string grown = boldness.GrownSentence(band);
            boldness.Notify_Robbed(band, town.tile);
            string lost = Lost(theft);
            Find.Storyteller.RecordChronicle(ChroniclePrefix + "a band of " + Num(band) + " outlaws stole into " + place
                + " by night" + (lost.Length > 0 ? " and made off with " + lost : " and found little worth taking") + ".");
            string text = "In the night a band of about " + Num(band) + " outlaws slipped into " + place + ". "
                + (people == 1 ? "One person alone" : "A town of " + Num(people)) + " could not keep watch all night, and the thieves knew it."
                + (lost.Length > 0
                    ? " They made off with " + lost + OutlawRoads.TownShare(theft.AsRobbery, people) + "."
                    : " They found little worth taking.")
                + " Nobody was hurt." + grown + " They will be back while they are loose."
                + " You can send a posse after them, post a watch on the roads, pay them to stay away, or offer them a pardon.";
            Find.LetterStack.ReceiveLetter("Thieves in the night", text, LetterDefOf.NegativeEvent);

            OutlawRoads.OfferPosse(town, band, byNight: true);
            return theft;
        }

        /// <summary>What a theft took, in words: "a horse, about 12 days of one person's food and 36 silver"; "" when
        /// nothing.</summary>
        public static string Lost(Theft theft)
        {
            var parts = new List<string>();
            foreach (IGrouping<(string Label, string Plural), (string Label, string Plural)> kind
                in theft.Livestock.GroupBy(l => l).OrderBy(g => g.Key.Label, StringComparer.Ordinal))
            {
                int n = kind.Count();
                parts.Add(n == 1 ? Article(kind.Key.Label) + " " + kind.Key.Label : Num(n) + " " + kind.Key.Plural);
            }
            int days = (int)Math.Round(theft.PersonDays, MidpointRounding.AwayFromZero);
            if (days > 0) parts.Add("about " + Num(days) + (days == 1 ? " day" : " days") + " of one person's food");
            if (theft.Silver > 0) parts.Add(Num(theft.Silver) + " silver");
            if (parts.Count <= 1) return parts.Count == 0 ? "" : parts[0];
            return string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        private static string Article(string word) =>
            word.Length > 0 && "aeiou".IndexOf(char.ToLowerInvariant(word[0])) >= 0 ? "an" : "a";

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
