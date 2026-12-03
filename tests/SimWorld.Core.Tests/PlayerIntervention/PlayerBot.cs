using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Crafting;
using SimWorld.Research;
using SimWorld.Work;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.PlayerIntervention
{
    /// <summary>
    /// A seeded stand-in for a careless, impatient or contrary player. Every action goes through the same two
    /// doors the host uses, <see cref="GodCommands"/> and <see cref="MapCommands"/>, with handles a host could
    /// hold: a defName, a thing id, a cell, a tile. It favours the awkward cases on purpose: cancelling what was
    /// just ordered, ordering a citizen at themselves, marking a zone of no cells, selling everything, flipping
    /// an edict back and forth, answering a letter with a choice that does not exist.
    ///
    /// <para/>It draws from its own <see cref="RandomStream"/>, never <c>Rand.Current</c>, so the bot's choices
    /// do not move the simulation's own stream except through what the commands themselves do. Two bots with the
    /// same seed against two games with the same seed take the same actions, which is what the determinism test
    /// relies on.
    /// </summary>
    internal sealed class PlayerBot
    {
        private readonly RandomStream rng;
        private readonly int homeTile;
        private readonly List<string> log = new List<string>();
        private readonly List<(string Name, Func<string> Act, int Weight)> actions;
        private readonly int totalWeight;

        public PlayerBot(int seed, int homeTile, IEnumerable<string>? only = null)
        {
            rng = new RandomStream(seed);
            this.homeTile = homeTile;
            var all = new List<(string, Func<string>, int)>
            {
                ("PlaceBlueprint", PlaceBlueprint, 10),
                ("CancelDesignation", CancelDesignation, 6),
                ("DesignateThing", DesignateThing, 6),
                ("DesignateCells", DesignateCells, 4),
                ("RemoveDesignations", RemoveDesignations, 3),
                ("ToggleInitiative", ToggleInitiative, 3),
                ("OrderJob", OrderJob, 8),
                ("OrderAnyJobDef", OrderAnyJobDef, 3),
                ("CancelOrder", CancelOrder, 4),
                ("QueueBill", QueueBill, 3),
                ("SuspendBill", SuspendBill, 2),
                ("MarkStockpile", MarkStockpile, 3),
                ("MarkGrowingZone", MarkGrowingZone, 3),
                ("UnmarkZone", UnmarkZone, 3),
                ("StockpileFilter", StockpileFilter, 2),
                ("HomeArea", HomeArea, 2),
                ("SnowClear", SnowClear, 1),
                ("BuildRoofArea", BuildRoofArea, 1),
                ("NoRoofArea", NoRoofArea, 1),
                ("ZonePlant", ZonePlant, 2),
                ("MedicalCare", MedicalCare, 1),
                ("Edict", Edict, 5),
                ("Research", Research, 2),
                ("Storyteller", Storyteller, 1),
                ("WorkPriority", WorkPriority, 4),
                ("Role", Role, 2),
                ("Letter", Letter, 4),
                ("Trade", Trade, 3),
                ("Diplomacy", Diplomacy, 2),
                ("Heritage", Heritage, 1),
                ("Attention", Attention, 1),
            };
            HashSet<string>? filter = only == null ? null : new HashSet<string>(only);
            actions = all.Where(a => filter == null || filter.Contains(a.Item1)).ToList();
            totalWeight = actions.Sum(a => a.Weight);
            if (totalWeight == 0) throw new ArgumentException("No action survives the filter.", nameof(only));
        }

        public IReadOnlyList<string> Log => log;

        /// <summary>How many of each action ran, and how many came back changed: the bot is only evidence
        /// about the cases it actually reached.</summary>
        public Dictionary<string, (int Tried, int Done)> Tally { get; } = new Dictionary<string, (int, int)>();

        /// <summary>Takes one action and returns its line for the log.</summary>
        public string Step()
        {
            int roll = Next(totalWeight);
            foreach (var a in actions)
            {
                if (roll < a.Weight)
                {
                    string line = a.Act();
                    Tally.TryGetValue(a.Name, out var t);
                    bool done = line.Contains("[Done]", StringComparison.Ordinal);
                    Tally[a.Name] = (t.Tried + 1, t.Done + (done ? 1 : 0));
                    string entry = Find.TickManager.TicksGame.ToString(CultureInfo.InvariantCulture) + " " + a.Name + ": " + line;
                    log.Add(entry);
                    return entry;
                }
                roll -= a.Weight;
            }
            throw new InvalidOperationException("unreachable");
        }

        // ---------------------------------------------------------------------------------------------------
        // Randomness and handles
        // ---------------------------------------------------------------------------------------------------

        private int Next(int bound) => bound <= 0 ? 0 : (int)((uint)rng.Int % (uint)bound);

        private bool Chance(float p) => rng.Value < p;

        private T Pick<T>(IReadOnlyList<T> list) => list[Next(list.Count)];

        private static CoreMap? Map => Find.God?.Attention?.FocusedSettlement?.InteriorMap;

        private Settlement? Home => AttentionManager.SettlementAt(homeTile);

        private List<Pawn> Citizens()
        {
            CoreMap? map = Map;
            Settlement? home = Home;
            if (map == null || home == null) return new List<Pawn>();
            return home.Citizens.Where(p => p.Spawned && p.Map == map).ToList();
        }

        private IntVec3 SomeCell()
        {
            CoreMap? map = Map;
            if (map == null) return new IntVec3(Next(50), 0, Next(50));
            // Mostly near people, where the consequences are; sometimes anywhere; rarely off the map.
            if (Chance(0.03f)) return new IntVec3(map.Size.x + Next(5), 0, -1 - Next(5));
            List<Pawn> people = Citizens();
            if (people.Count > 0 && Chance(0.7f))
            {
                IntVec3 c = Pick(people).Position + new IntVec3(Next(13) - 6, 0, Next(13) - 6);
                return new IntVec3(Math.Clamp(c.x, 0, map.Size.x - 1), 0, Math.Clamp(c.z, 0, map.Size.z - 1));
            }
            return new IntVec3(Next(map.Size.x), 0, Next(map.Size.z));
        }

        private List<IntVec3> SomeRect()
        {
            var cells = new List<IntVec3>();
            if (Chance(0.08f)) return cells; // zero-size
            IntVec3 origin = SomeCell();
            int w = 1 + Next(6), h = 1 + Next(6);
            for (int x = 0; x < w; x++)
                for (int z = 0; z < h; z++)
                    cells.Add(new IntVec3(origin.x + x, 0, origin.z + z));
            if (Chance(0.1f)) cells.AddRange(cells.Take(3).ToList()); // duplicated cells
            return cells;
        }

        private int SomeThingId()
        {
            CoreMap? map = Map;
            if (map == null || Chance(0.05f)) return Next(100000);
            IReadOnlyList<Thing> all = map.listerThings.AllThings;
            if (all.Count == 0) return Next(100000);
            // Prefer what a player would click: people, things people made, items, plants. Bare rock is most of
            // the map and almost never what anybody means.
            var interesting = all.Where(t => !t.def.mineable).ToList();
            if (Chance(0.5f))
            {
                var people = interesting.Where(t => t is Pawn || (t.def.category == ThingCategory.Building && t.Faction != null)).ToList();
                if (people.Count > 0) return Pick(people).thingIDNumber;
            }
            if (interesting.Count > 0 && Chance(0.9f)) return Pick(interesting).thingIDNumber;
            return Pick(all).thingIDNumber;
        }

        private int SomeCitizenId()
        {
            List<Pawn> people = Citizens();
            if (people.Count == 0 || Chance(0.05f)) return SomeThingId();
            return Pick(people).thingIDNumber;
        }

        private static string R(MapCommandResult r) => "[" + r.Outcome + "] " + r.Reason;

        private static string R(GodCommandResult r) => "[" + r.Outcome + "] " + r.Reason;

        private static string S(IntVec3 c) => "(" + c.x + "," + c.z + ")";

        // ---------------------------------------------------------------------------------------------------
        // Settlement-scale actions
        // ---------------------------------------------------------------------------------------------------

        private string PlaceBlueprint()
        {
            BuildCatalogue? cat = Map == null ? null : MapViewSnapshot.CaptureBuildables();
            string defName;
            string? stuff = null;
            if (cat != null && cat.Options.Count > 0 && Chance(0.9f))
            {
                var placeable = cat.Options.Where(x => x.CanPlace).ToList();
                BuildableOption o = placeable.Count > 0 && Chance(0.8f) ? Pick(placeable) : Pick(cat.Options);
                defName = o.DefName;
                if (Chance(0.25f)) stuff = Pick(new[] { "WoodLog", "BlocksGranite", "Steel", "Iron" });
                else if (Chance(0.05f)) stuff = Pick(DefDatabase<ThingDef>.AllDefsListForReading).defName;
            }
            else
            {
                defName = Chance(0.5f) ? "Wall" : Pick(DefDatabase<ThingDef>.AllDefsListForReading).defName;
            }
            IntVec3 cell = SomeCell();
            Rot4 rot = new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West }[Next(4)];
            return defName + "/" + (stuff ?? "-") + " at " + S(cell) + " " + R(MapCommands.PlaceBlueprint(defName, cell, rot, stuff));
        }

        private string CancelDesignation()
        {
            CoreMap? map = Map;
            IntVec3 cell = SomeCell();
            if (map != null && Chance(0.8f))
            {
                // Cancel mid-build: a blueprint or frame somebody may be working on right now.
                var plans = map.listerThings.AllThings
                    .Where(t => t is global::SimWorld.Building.Blueprint || t is global::SimWorld.Building.Frame).ToList();
                if (plans.Count > 0) cell = Pick(plans).Position;
            }
            return S(cell) + " " + R(MapCommands.CancelDesignation(cell));
        }

        private static IReadOnlyList<DesignationDef> PlayerDesignations() =>
            DefDatabase<DesignationDef>.AllDefsListForReading
                .Where(d => DesignatorUtility.IsPlayerDesignation(d)).ToList();

        private string DesignateThing()
        {
            var defs = PlayerDesignations().Where(d => d.targetType == TargetType.Thing).ToList();
            if (defs.Count == 0) return "no thing designations";
            DesignationDef def = Pick(defs);
            int id = SomeThingId();
            CoreMap? map = Map;
            if (map != null && def.defName == "Deconstruct" && Chance(0.6f))
            {
                // Load-bearing walls and beds people sleep in.
                var built = map.listerThings.AllThings
                    .Where(t => t.def.category == ThingCategory.Building && !(t is global::SimWorld.Building.Blueprint) && !(t is global::SimWorld.Building.Frame))
                    .ToList();
                if (built.Count > 0) id = Pick(built).thingIDNumber;
            }
            return def.defName + " #" + id + " " + R(MapCommands.Designate(def.defName, id));
        }

        private string DesignateCells()
        {
            var defs = PlayerDesignations();
            if (defs.Count == 0) return "no designations";
            DesignationDef def = Pick(defs);
            List<IntVec3> cells = SomeRect();
            return def.defName + " x" + cells.Count + " " + R(MapCommands.Designate(def.defName, cells));
        }

        private string RemoveDesignations()
        {
            var defs = PlayerDesignations();
            string? name = Chance(0.3f) || defs.Count == 0 ? null : Pick(defs).defName;
            if (Chance(0.5f)) return (name ?? "*") + " #" + R(MapCommands.RemoveDesignations(name, SomeThingId()));
            List<IntVec3> cells = SomeRect();
            return (name ?? "*") + " x" + cells.Count + " " + R(MapCommands.RemoveDesignations(name, cells));
        }

        private string ToggleInitiative()
        {
            var defs = PlayerDesignations();
            string name = defs.Count == 0 || Chance(0.05f) ? "NoSuchDesignation" : Pick(defs).defName;
            bool on = Chance(0.5f);
            return name + "=" + on + " " + R(MapCommands.SetSettlementInitiative(name, on));
        }

        private string OrderJob()
        {
            int who = SomeCitizenId();
            IReadOnlyList<OrderableJob> jobs = LeverCatalogue.OrderableJobs();
            if (jobs.Count == 0) return "no orderable jobs";
            string job = Pick(jobs).DefName;
            if (Chance(0.5f))
            {
                int target = Chance(0.1f) ? who : SomeThingId(); // sometimes at themselves
                return who + " " + job + " #" + target + " " + R(MapCommands.OrderJob(who, job, target));
            }
            IntVec3 cell = SomeCell();
            return who + " " + job + " " + S(cell) + " " + R(MapCommands.OrderJob(who, job, cell));
        }

        /// <summary>The core takes any JobDef, not only the ones the host offers; this reaches the rest.</summary>
        private string OrderAnyJobDef()
        {
            int who = SomeCitizenId();
            string job = Pick(DefDatabase<SimWorld.AI.JobDef>.AllDefsListForReading).defName;
            if (Chance(0.5f))
            {
                int target = SomeThingId();
                return who + " " + job + " #" + target + " " + R(MapCommands.OrderJob(who, job, target));
            }
            IntVec3 cell = SomeCell();
            return who + " " + job + " " + S(cell) + " " + R(MapCommands.OrderJob(who, job, cell));
        }

        private string CancelOrder()
        {
            int who = SomeCitizenId();
            return who + " " + R(MapCommands.CancelOrder(who));
        }

        private IntVec3 SomeBenchCell()
        {
            CoreMap? map = Map;
            if (map != null && Chance(0.85f))
            {
                var benches = map.listerThings.AllThings.Where(t => t is ThingWithComps tw && tw.GetComp<CompBillGiver>() != null).ToList();
                if (benches.Count > 0) return Pick(benches).Position;
            }
            return SomeCell();
        }

        private string QueueBill()
        {
            IntVec3 cell = SomeBenchCell();
            string recipe = Pick(DefDatabase<RecipeDef>.AllDefsListForReading).defName;
            CoreMap? map = Map;
            if (map != null && GenGrid.InBounds(cell, map) && Chance(0.7f))
            {
                Thing? bench = map.thingGrid.ThingsListAt(cell).FirstOrDefault(t => t is ThingWithComps tw2 && tw2.GetComp<CompBillGiver>() != null);
                if (bench != null)
                {
                    IReadOnlyList<DefOption> rs = LeverCatalogue.RecipesOf(bench.def.defName);
                    if (rs.Count > 0) recipe = Pick(rs).DefName;
                }
            }
            return recipe + " at " + S(cell) + " " + R(MapCommands.QueueBill(cell, recipe));
        }

        private string SuspendBill()
        {
            IntVec3 cell = SomeBenchCell();
            int index = Next(4) - 1; // -1 is out of range on purpose
            bool on = Chance(0.5f);
            return S(cell) + "[" + index + "]=" + on + " " + R(MapCommands.SetBillSuspended(cell, index, on));
        }

        private string MarkStockpile()
        {
            List<IntVec3> cells = SomeRect();
            return "x" + cells.Count + " " + R(MapCommands.MarkStockpile(cells));
        }

        private string MarkGrowingZone()
        {
            var crops = DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.plant != null).ToList();
            string crop = crops.Count == 0 || Chance(0.1f) ? Pick(DefDatabase<ThingDef>.AllDefsListForReading).defName : Pick(crops).defName;
            List<IntVec3> cells = SomeRect();
            return crop + " x" + cells.Count + " " + R(MapCommands.MarkGrowingZone(crop, cells));
        }

        private string UnmarkZone()
        {
            CoreMap? map = Map;
            List<IntVec3> cells = SomeRect();
            if (map != null && Chance(0.6f))
            {
                // Pull the rug from under a zone that exists, the settlement's own granary and fields included.
                var zones = map.zoneManager.AllZones.ToList();
                if (zones.Count > 0) cells = Pick(zones).Cells.ToList();
            }
            return "x" + cells.Count + " " + R(MapCommands.UnmarkZone(cells));
        }

        private string StockpileFilter()
        {
            CoreMap? map = Map;
            IntVec3 cell = SomeCell();
            if (map != null)
            {
                var piles = map.zoneManager.AllZones.OfType<global::SimWorld.Building.Zone_Stockpile>().Where(z => z.CellCount > 0).ToList();
                if (piles.Count > 0) cell = Pick(piles).Cells.First();
            }
            IReadOnlyList<DefOption> storable = LeverCatalogue.StorableThings();
            var allowed = new List<string>();
            if (!Chance(0.3f)) // 30%: allow nothing at all
            {
                int n = Next(6);
                for (int i = 0; i < n && storable.Count > 0; i++) allowed.Add(Pick(storable).DefName);
            }
            return S(cell) + " allow " + allowed.Count + " " + R(MapCommands.SetStockpileFilter(cell, allowed));
        }

        private string HomeArea()
        {
            List<IntVec3> cells = SomeRect();
            bool inc = Chance(0.4f);
            return "x" + cells.Count + "=" + inc + " " + R(MapCommands.SetHomeArea(cells, inc));
        }

        private string SnowClear()
        {
            List<IntVec3> cells = SomeRect();
            bool inc = Chance(0.5f);
            return "x" + cells.Count + "=" + inc + " " + R(MapCommands.SetSnowClearArea(cells, inc));
        }

        private string BuildRoofArea()
        {
            List<IntVec3> cells = SomeRect();
            bool inc = Chance(0.6f);
            return "x" + cells.Count + "=" + inc + " " + R(MapCommands.SetBuildRoofArea(cells, inc));
        }

        private string NoRoofArea()
        {
            CoreMap? map = Map;
            List<IntVec3> cells = SomeRect();
            if (map != null && Chance(0.5f))
            {
                // Open up roof the settlement already put on, to make the builders take it down.
                var roofed = map.AllCells.Where(c => map.roofGrid.Roofed(c)).ToList();
                if (roofed.Count > 0) cells = new List<IntVec3> { Pick(roofed) };
            }
            bool inc = Chance(0.7f);
            return "x" + cells.Count + "=" + inc + " " + R(MapCommands.SetNoRoofArea(cells, inc));
        }

        private string ZonePlant()
        {
            CoreMap? map = Map;
            IntVec3 cell = SomeCell();
            if (map != null && Chance(0.7f))
            {
                // The settlement's own fields included: the player takes one over.
                var fields = map.zoneManager.AllZones.OfType<Zone_Growing>().Where(z => z.CellCount > 0).ToList();
                if (fields.Count > 0) cell = Pick(fields).Cells.First();
            }
            var crops = DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.plant != null).ToList();
            string crop = crops.Count == 0 || Chance(0.1f) ? Pick(DefDatabase<ThingDef>.AllDefsListForReading).defName : Pick(crops).defName;
            return S(cell) + " " + crop + " " + R(MapCommands.SetZonePlant(cell, crop));
        }

        private string MedicalCare()
        {
            var values = (MedicalCareCategory[])Enum.GetValues(typeof(MedicalCareCategory));
            MedicalCareCategory c = Chance(0.05f) ? (MedicalCareCategory)99 : values[Next(values.Length)];
            return c + " " + R(MapCommands.SetMedicalCare(c));
        }

        // ---------------------------------------------------------------------------------------------------
        // Civilization-scale actions
        // ---------------------------------------------------------------------------------------------------

        private string Edict()
        {
            var edicts = DefDatabase<EdictDef>.AllDefsListForReading;
            if (edicts.Count == 0) return "no edicts";
            string name = Pick(edicts).defName;
            if (Chance(0.5f)) return "issue " + name + " " + R(GodCommands.IssueEdict(name));
            return "rescind " + name + " " + R(GodCommands.RescindEdict(name));
        }

        private string Research()
        {
            var all = DefDatabase<ResearchProjectDef>.AllDefsListForReading;
            string name = all.Count == 0 || Chance(0.05f) ? "Nothing" : Pick(all).defName;
            return name + " " + R(GodCommands.SetResearchProject(name));
        }

        private string Storyteller()
        {
            if (Chance(0.5f))
            {
                var all = DefDatabase<StorytellerDef>.AllDefsListForReading;
                string n = all.Count == 0 ? "x" : Pick(all).defName;
                return "storyteller " + n + " " + R(GodCommands.SetStoryteller(n));
            }
            var ds = DefDatabase<DifficultyDef>.AllDefsListForReading;
            string d = ds.Count == 0 ? "x" : Pick(ds).defName;
            return "difficulty " + d + " " + R(GodCommands.SetDifficulty(d));
        }

        private string WorkPriority()
        {
            var types = DefDatabase<WorkTypeDef>.AllDefsListForReading;
            if (types.Count == 0) return "no work types";
            if (Chance(0.25f))
            {
                // Everybody on one job, and nothing else.
                string only = Pick(types).defName;
                int done = 0;
                foreach (Pawn p in Citizens())
                {
                    foreach (WorkTypeDef w in types)
                    {
                        if (GodCommands.SetWorkPriority(p.thingIDNumber, w.defName, w.defName == only ? 1 : 0).Changed) done++;
                    }
                }
                return "everyone on " + only + " (" + done + " changes) [Done]";
            }
            int who = SomeCitizenId();
            string wt = Pick(types).defName;
            int pr = Next(7) - 1;
            return who + " " + wt + "=" + pr + " " + R(GodCommands.SetWorkPriority(who, wt, pr));
        }

        private string Role()
        {
            var roles = DefDatabase<RoleDef>.AllDefsListForReading;
            string? name = roles.Count == 0 || Chance(0.2f) ? null : Pick(roles).defName;
            if (Chance(0.5f)) return "civ " + (name ?? "null") + " " + R(GodCommands.ApplyRoleToCivilization(name));
            int tile = Chance(0.9f) ? homeTile : Next(1000);
            return tile + " " + (name ?? "null") + " " + R(GodCommands.ApplyRoleToSettlement(tile, name));
        }

        private string Letter()
        {
            IReadOnlyList<Letter> letters = Find.LetterStack.LettersListForReading;
            var choices = letters.OfType<ChoiceLetter>().ToList();
            if (choices.Count == 0 || Chance(0.1f))
            {
                if (letters.Count > 0 && Chance(0.5f))
                {
                    Letter l = Pick(letters);
                    return "dismiss " + l.GetType().Name + " " + R(GodCommands.DismissLetter(LetterIdOf(l)));
                }
                return "answer missing " + R(GodCommands.ResolveLetterChoice("no-such-letter", 0));
            }
            ChoiceLetter c = Pick(choices);
            // Refuse when we can (the last choice is usually the refusal), sometimes pick out of range.
            int index = Chance(0.6f) ? c.choices.Count - 1 : Chance(0.3f) ? c.choices.Count : Next(Math.Max(1, c.choices.Count));
            if (Chance(0.15f)) return "dismiss choice " + R(GodCommands.DismissLetter(c.letterID));
            return "answer " + c.letterID + "[" + index + "/" + c.choices.Count + "] " + R(GodCommands.ResolveLetterChoice(c.letterID, index));
        }

        private static string LetterIdOf(Letter l) => l.letterID;

        private string Trade()
        {
            List<TraderCaravan> present = TraderArrival.PresentNow();
            int tile = present.Count > 0 && Chance(0.9f) ? Pick(present).tile : homeTile;
            Settlement? home = Home;
            string def;
            int count;
            int mode = Next(3);
            if (mode == 1 && home != null && home.Stores.Count > 0)
            {
                // Sell, often everything of something.
                KeyValuePair<ThingDef, int> held = home.Stores.ElementAt(Next(home.Stores.Count));
                def = held.Key.defName;
                count = Chance(0.5f) ? held.Value : Next(held.Value + 3) - 1;
                return "sell " + count + " " + def + " " + R(GodCommands.SellToTrader(tile, def, count));
            }
            TraderCaravan? caravan = TraderArrival.At(tile);
            var stock = caravan == null ? new List<string>() : caravan.Goods.Select(g => g.def.defName).Distinct().ToList();
            def = stock.Count > 0 ? Pick(stock) : "Silver";
            count = Chance(0.1f) ? int.MaxValue : Chance(0.1f) ? -5 : 1 + Next(40);
            if (mode == 2 && home != null && home.Stores.Count > 0)
            {
                KeyValuePair<ThingDef, int> held = home.Stores.ElementAt(Next(home.Stores.Count));
                return "gift " + count + " " + held.Key.defName + " " + R(GodCommands.GiftToTrader(tile, held.Key.defName, count));
            }
            return "buy " + count + " " + def + " " + R(GodCommands.BuyFromTrader(tile, def, count));
        }

        private string Diplomacy()
        {
            var factions = Find.FactionManager.AllFactionsListForReading;
            string id = factions.Count == 0 || Chance(0.05f) ? "nobody" : Pick(factions).loadID;
            switch (Next(3))
            {
                case 0: return "war " + id + " " + R(GodCommands.DeclareWar(id));
                case 1: return "peace " + id + " " + R(GodCommands.MakePeace(id));
                default:
                    var treaties = DefDatabase<TreatyDef>.AllDefsListForReading;
                    string t = treaties.Count == 0 ? "x" : Pick(treaties).defName;
                    return "treaty " + t + " " + id + " " + R(GodCommands.SignTreaty(id, t));
            }
        }

        private string Heritage()
        {
            int id = SomeThingId();
            bool on = Chance(0.6f);
            return "#" + id + "=" + on + " " + R(GodCommands.SetHeritage(id, on));
        }

        /// <summary>Look away and come back: map commands while nothing is open must say so, not act.</summary>
        private string Attention()
        {
            switch (Next(4))
            {
                case 0:
                    GodCommandResult clear = GodCommands.ClearSettlementFocus();
                    MapCommandResult blind = MapCommands.PlaceBlueprint("Wall", new IntVec3(1, 0, 1));
                    GodCommandResult back = GodCommands.OpenSettlement(homeTile);
                    return "away " + R(clear) + " / while away " + R(blind) + " / back " + R(back);
                case 1: return "focus " + R(GodCommands.FocusSettlement(homeTile));
                case 2: return "open " + R(GodCommands.OpenSettlement(homeTile));
                default: return "generate " + R(GodCommands.GenerateSettlementInterior(homeTile));
            }
        }
    }
}
