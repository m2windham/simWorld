using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.GreatWorks
{
    /// <summary>Where the town's great work stands.</summary>
    public enum GreatWorkState
    {
        /// <summary>Not begun.</summary>
        NotStarted,

        /// <summary>Begun, a stage under way.</summary>
        Building,

        /// <summary>Every stage done.</summary>
        Finished,
    }

    /// <summary>What the work is waiting on this hour, if anything.</summary>
    public enum GreatWorkWait
    {
        /// <summary>Work went on this hour.</summary>
        None,

        /// <summary>The stage's materials are not all in hand.</summary>
        Materials,

        /// <summary>No builder had a free hand.</summary>
        Builders,

        /// <summary>The town is short of food.</summary>
        Hunger,

        /// <summary>Frost: mortar will not set.</summary>
        Frost,

        /// <summary>Raiders on the land or a war party coming.</summary>
        War,

        /// <summary>The town has no ground to build on (no map).</summary>
        NoTown,

        /// <summary>The materials are there, but the town keeps them for its fires and its building
        /// (<see cref="GreatWorkReserve"/>): the work takes only what is spare.</summary>
        Reserve,
    }

    /// <summary>
    /// The town's one great work in progress (<see cref="GreatWorkDef"/>): which stage, the materials handed over
    /// for it, the builder-hours put in, and what it waits on. Advanced once an hour by <see cref="Game"/>.
    ///
    /// <para/><b>How it is paid for.</b> Materials are levied: the stage takes what it needs from the town's
    /// stores and stockpiles, and work does not start on a stage until all of it is in hand, as masons waited on
    /// the stone. Labour is the town's spare hands: each hour, every builder with nothing else to do (the "idle"
    /// test the alerts use) puts in an hour at their building pace. So it never takes a hand from food, shelter or
    /// defence: it is the lowest-priority work in town, by construction.
    ///
    /// <para/><b>Hard times.</b> Hunger, frost and war stop it, as they stopped real ones. Nothing is lost: the
    /// work waits, and starts again when the times do.
    /// </summary>
    public sealed class GreatWorkProject : IExposable
    {
        private string defName = "";
        private GreatWorkState state = GreatWorkState.NotStarted;
        private int stage;
        private float hoursDone;
        private List<int> delivered = new List<int>();
        private int startedTick = -1;
        private int finishedTick = -1;
        private int siteX;
        private int siteZ;
        private GreatWorkWait wait = GreatWorkWait.None;
        private string waitingOn = "";

        /// <summary>The great work's defName, empty before one is begun.</summary>
        public string DefName => defName;

        public GreatWorkDef? Def => defName.Length == 0 ? null : DefDatabase<GreatWorkDef>.GetNamedSilentFail(defName);

        public GreatWorkState State => state;

        /// <summary>The stage under way, 0 for the first; equal to the stage count once finished.</summary>
        public int Stage => stage;

        /// <summary>Builder-hours put into the stage under way.</summary>
        public float HoursDone => hoursDone;

        public int StartedTick => startedTick;

        public int FinishedTick => finishedTick;

        /// <summary>The site's low corner on the town's map.</summary>
        public IntVec3 Site => new IntVec3(siteX, 0, siteZ);

        /// <summary>What held the work up at the last hourly read.</summary>
        public GreatWorkWait Wait => wait;

        /// <summary>For <see cref="GreatWorkWait.Materials"/>, the materials still short ("stone, wood").</summary>
        public string WaitingOn => waitingOn;

        /// <summary>Units of material <paramref name="index"/> of the stage under way already handed over.</summary>
        public int Delivered(int index) => index >= 0 && index < delivered.Count ? delivered[index] : 0;

        /// <summary>Items of <paramref name="def"/> the stage under way still lacks, counting only the materials it
        /// can stand in for (a rough stone as <see cref="GreatWorkTuning.BlocksPerChunk"/> blocks, rounded up). Zero when
        /// nothing is under way.</summary>
        public int StillNeeded(ThingDef def)
        {
            GreatWorkDef? gw = Def;
            if (state != GreatWorkState.Building || gw == null || stage >= gw.stages.Count) return 0;
            List<GreatWorkMaterial> materials = gw.stages[stage].materials;
            int items = 0;
            for (int i = 0; i < materials.Count; i++)
            {
                GreatWorkMaterial m = materials[i];
                int lack = m.count - Delivered(i);
                if (lack <= 0) continue;
                if (m.things.Contains(def)) items += lack;
                else if (m.rough.Contains(def)) items += (lack + GreatWorkTuning.BlocksPerChunk - 1) / GreatWorkTuning.BlocksPerChunk;
            }
            return items;
        }

        /// <summary>Builder-hours the stage under way needs in all.</summary>
        public float HoursNeeded
        {
            get
            {
                GreatWorkDef? def = Def;
                if (def == null || stage >= def.stages.Count) return 0f;
                return def.stages[stage].builderDays * GreatWorkTuning.HoursPerBuilderDay;
            }
        }

        // ---- Starting ----------------------------------------------------------------------------------------

        /// <summary>Why <paramref name="def"/> cannot be begun now, or null when it can.</summary>
        public string? StartRefusal(GreatWorkDef def, Map.Map? map)
        {
            if (state == GreatWorkState.Finished) return "Your town has already raised its great work.";
            if (state == GreatWorkState.Building) return "The great work is already under way.";
            if (map == null) return "Your town has no ground to build on.";
            EraDef? current = Find.ResearchManager.CurrentEra;
            if (def.minEra != null && (current == null || current.order < def.minEra.order))
            {
                return "Reach the " + YearReckoning.AgeName(RunStory.NameOf(def.minEra)) + " first.";
            }
            if (!TryFindSite(def, map, out _)) return "There is no clear ground big enough for it.";
            return null;
        }

        /// <summary>Begins <paramref name="def"/>: stakes out a site near the middle of town. Returns the refusal,
        /// or null when it began.</summary>
        public string? Start(GreatWorkDef def, Map.Map? map, int now)
        {
            string? refusal = StartRefusal(def, map);
            if (refusal != null) return refusal;
            TryFindSite(def, map!, out IntVec3 site);
            defName = def.defName;
            state = GreatWorkState.Building;
            stage = 0;
            hoursDone = 0f;
            delivered = new List<int>();
            startedTick = now;
            siteX = site.x;
            siteZ = site.z;
            wait = GreatWorkWait.None;
            waitingOn = "";
            if (def.siteDef != null) PutUp(map!, def.siteDef);
            Find.Storyteller.RecordChronicle(ChronicleStartPrefix + "the " + LabelOf(def) + " is begun.");
            return null;
        }

        private static bool TryFindSite(GreatWorkDef def, Map.Map map, out IntVec3 site)
        {
            bool found = GraveyardSiting.TryFindPlot(new[] { (def.width, def.height) }, map, 2, 2, null, 0,
                out IntVec3 origin, out int w, out int h);
            site = origin;
            return found && w >= def.width && h >= def.height;
        }

        // ---- The hourly read ---------------------------------------------------------------------------------

        /// <summary>
        /// One hour of the work: hard times stop it, then the stage's materials are levied, then the town's idle
        /// builders put in their hour. Finishes the stage when its hours are in, and the work with its last.
        /// </summary>
        public void Tick(int now, Settlement? settlement, Map.Map? map)
        {
            if (state != GreatWorkState.Building) return;
            GreatWorkDef? def = Def;
            if (def == null || stage >= def.stages.Count) return;
            if (map == null)
            {
                SetWait(GreatWorkWait.NoTown, "");
                return;
            }

            GreatWorkWait hard = HardTimes(settlement, map, now);
            if (hard != GreatWorkWait.None)
            {
                SetWait(hard, "");
                return;
            }

            GreatWorkStage s = def.stages[stage];
            string shortOf = Levy(s, settlement, map, out bool keptBack);
            if (shortOf.Length > 0)
            {
                SetWait(keptBack ? GreatWorkWait.Reserve : GreatWorkWait.Materials, shortOf);
                return;
            }

            float hours = SpareBuilderHours(map);
            if (hours <= 0f)
            {
                SetWait(GreatWorkWait.Builders, "");
                return;
            }
            SetWait(GreatWorkWait.None, "");
            AddHours(def, map, hours, now, settlement);
        }

        /// <summary>Puts <paramref name="hours"/> builder-hours into the stage under way, finishing it (and the
        /// work, at the last stage) when they are all in. Materials must already be in hand.</summary>
        internal void AddHours(GreatWorkDef def, Map.Map map, float hours, int now, Settlement? settlement)
        {
            if (state != GreatWorkState.Building || stage >= def.stages.Count) return;
            hoursDone += hours;
            if (hoursDone < HoursNeeded) return;

            GreatWorkStage done = def.stages[stage];
            if (done.building != null) PutUp(map, done.building);
            stage++;
            hoursDone = 0f;
            delivered = new List<int>();
            if (stage < def.stages.Count)
            {
                Find.Storyteller.RecordChronicle(ChronicleStagePrefix + "the " + done.label + " of the " + LabelOf(def)
                    + " are done.");
                return;
            }
            Finish(def, map, now, settlement);
        }

        private void Finish(GreatWorkDef def, Map.Map map, int now, Settlement? settlement)
        {
            state = GreatWorkState.Finished;
            finishedTick = now;
            string town = settlement != null && !string.IsNullOrEmpty(settlement.name) ? settlement.name : "the town";
            int days = Math.Max(1, (now - startedTick) / GenDate.TicksPerDay);
            string label = LabelOf(def);
            Find.Storyteller.RecordChronicle(ChronicleFinishedPrefix + "after " + Days(days) + ", " + town + " raised the "
                + label + ".");
            Find.LetterStack?.ReceiveLetter(RecapLabel(def) + " raised",
                "After " + Days(days) + " of work, " + town + " has finished the " + label
                + ". Everyone who carried a stone for it is proud, and people will come a long way to see it.",
                LetterDefOf.PositiveEvent);
            if (def.finishedThought != null)
            {
                IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn p = pawns[i];
                    if (p.Dead || !p.RaceProps.Humanlike || !PawnUtility.IsColonist(p)) continue;
                    p.needs?.mood?.thoughts?.memories?.TryGainMemory(def.finishedThought);
                }
            }
        }

        private static string Days(int days) =>
            days.ToString(CultureInfo.InvariantCulture) + (days == 1 ? " day" : " days");

        /// <summary>The work's name in a sentence: "monument".</summary>
        public static string LabelOf(GreatWorkDef def) => string.IsNullOrEmpty(def.label) ? def.defName : def.label!;

        /// <summary>The work's name as a headline: "Monument".</summary>
        public static string RecapLabel(GreatWorkDef def)
        {
            string l = LabelOf(def);
            return l.Length == 0 ? l : char.ToUpperInvariant(l[0]) + l.Substring(1);
        }

        /// <summary>Chronicle headline categories (the text before the colon, <see cref="Director.MomentCurator"/>).</summary>
        public const string ChronicleStartPrefix = "Great work begun: ";

        public const string ChronicleStagePrefix = "Great work stage: ";

        public const string ChronicleFinishedPrefix = "Great work raised: ";

        /// <summary>The finished work's chronicle category, which the recap shows as a highlight.</summary>
        public const string FinishedCategory = "Great work raised";

        private void SetWait(GreatWorkWait w, string on)
        {
            wait = w;
            waitingOn = on ?? "";
        }

        /// <summary>Whether hard times stop the work this hour: hunger first, then war, then frost.</summary>
        internal static GreatWorkWait HardTimes(Settlement? settlement, Map.Map map, int now)
        {
            int people = 0;
            bool raiders = false;
            Factions.Faction? player = Find.FactionManager.OfPlayer;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead) continue;
                if (PawnUtility.IsColonist(p))
                {
                    if (p.RaceProps.Humanlike) people++;
                }
                else if (IsEnemyOnTheLand(p, player))
                {
                    raiders = true;
                }
            }
            if (people > 0 && HuntingInitiative.NutritionAvailable(settlement, map) < GreatWorkTuning.HungryNutritionPerPerson * people)
            {
                return GreatWorkWait.Hunger;
            }
            if (raiders) return GreatWorkWait.War;
            if (settlement != null && Alerts.Alert_WarPartyComing.Coming(settlement.tile, now).Count > 0) return GreatWorkWait.War;
            if (map.outdoorTemperature < GreatWorkTuning.FrostCelsius) return GreatWorkWait.Frost;
            return GreatWorkWait.None;
        }

        /// <summary>
        /// Whether <paramref name="p"/> is an enemy loose on the town's land, which stops the work: of a faction
        /// hostile to the town, on its feet, nobody's prisoner, and not a band already on its way out. A captive in
        /// the town's keeping keeps its own faction, so the faction alone is not the test: masons do not down tools
        /// for the man locked in the cell, and a beaten band leaving the map is no longer a war on the site.
        /// </summary>
        internal static bool IsEnemyOnTheLand(Pawn p, Factions.Faction? player)
        {
            if (player == null || p.Dead || p.Downed || !p.Spawned || p.faction == null || !p.faction.HostileTo(player)) return false;
            if (PawnUtility.IsPrisoner(p)) return false;
            return !AI.Group.LordUtility.IsLeaving(p);
        }

        /// <summary>
        /// Takes what the stage still needs from what the town can spare (<see cref="GreatWorkReserve"/>): its stores,
        /// then unclaimed stacks in its stockpiles or home area, never below what it keeps for its fires and building.
        /// Returns the materials still short, by name ("stone, wood"), or empty when all of it is in hand.
        /// </summary>
        internal string Levy(GreatWorkStage s, Settlement? settlement, Map.Map map) => Levy(s, settlement, map, out _);

        /// <summary>As <see cref="Levy(GreatWorkStage, Settlement, Map.Map)"/>; <paramref name="keptBack"/> is true when
        /// every material still short is short with some of it there, held back by what the town keeps.</summary>
        internal string Levy(GreatWorkStage s, Settlement? settlement, Map.Map map, out bool keptBack)
        {
            while (delivered.Count < s.materials.Count) delivered.Add(0);
            var shortOf = new List<string>();
            bool allKept = true;
            for (int i = 0; i < s.materials.Count; i++)
            {
                GreatWorkMaterial m = s.materials[i];
                int need = m.count - delivered[i];
                int heldBack = 0;
                if (need > 0)
                {
                    for (int t = 0; t < m.things.Count && need > 0; t++) need -= Take(m.things[t], need, 1, settlement, map, ref heldBack);
                    for (int t = 0; t < m.rough.Count && need > 0; t++) need -= Take(m.rough[t], need, GreatWorkTuning.BlocksPerChunk, settlement, map, ref heldBack);
                    delivered[i] = m.count - Math.Max(0, need);
                }
                if (delivered[i] < m.count)
                {
                    shortOf.Add(m.label.Length > 0 ? m.label : m.things[0].label ?? m.things[0].defName);
                    if (heldBack <= 0) allKept = false;
                }
            }
            keptBack = shortOf.Count > 0 && allKept;
            return string.Join(", ", shortOf);
        }

        /// <summary>Takes up to <paramref name="need"/> units' worth of <paramref name="def"/>, each item worth
        /// <paramref name="worth"/> units, from what the town can spare of it: what it holds in its stores and its
        /// keeping, less <see cref="GreatWorkReserve.Keep"/>. Returns the units' worth taken (a rough stone is taken
        /// whole); adds to <paramref name="heldBack"/> the units' worth the reserve kept back of what was wanted.</summary>
        private static int Take(ThingDef def, int need, int worth, Settlement? settlement, Map.Map map, ref int heldBack)
        {
            var stacks = new List<Thing>();
            IReadOnlyList<Thing> things = map.listerThings.ThingsOfDef(def);
            int held = settlement?.StoreCountOf(def) ?? 0;
            for (int i = 0; i < things.Count; i++)
            {
                if (!GreatWorkReserve.MayTake(things[i], map)) continue;
                stacks.Add(things[i]);
                held += things[i].stackCount;
            }
            if (held <= 0) return 0;
            int wanted = (need + worth - 1) / worth;
            int spare = Math.Max(0, held - GreatWorkReserve.Keep(map, def));
            int left = Math.Min(wanted, spare);
            heldBack += (Math.Min(wanted, held) - left) * worth;
            int taken = 0;
            if (settlement != null && left > 0)
            {
                int items = Math.Min(settlement.StoreCountOf(def), left);
                if (items > 0)
                {
                    settlement.AddStore(def, -items);
                    left -= items;
                    taken += items * worth;
                }
            }
            for (int i = 0; i < stacks.Count && left > 0; i++)
            {
                Thing stack = stacks[i];
                int items = Math.Min(stack.stackCount, left);
                stack.stackCount -= items;
                if (stack.stackCount <= 0) stack.Destroy();
                left -= items;
                taken += items * worth;
            }
            return taken;
        }

        /// <summary>
        /// The hour the town's idle builders can give: every colonist on the map who is set to build and has
        /// nothing else to do this hour gives an hour at their building pace (the construction speed curve).
        /// </summary>
        internal static float SpareBuilderHours(Map.Map map)
        {
            float hours = 0f;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead || p.Downed || !p.RaceProps.Humanlike || !PawnUtility.IsColonist(p)) continue;
                if (p.workSettings == null || !p.workSettings.WorkIsActive(Work.WorkTypeDefOf.Construction)) continue;
                if (!Alerts.Alert_ColonistsIdle.IsIdle(p)) continue;
                hours += BuilderPace(p);
            }
            return hours;
        }

        /// <summary>A builder's pace against an ordinary one: the same construction speed curve frames use.</summary>
        internal static float BuilderPace(Pawn p)
        {
            int level = p.skills?.GetSkill(Work.SkillDefOf.Construction)?.Level ?? 0;
            return JobDriver_ConstructFinishFrame.WorkSpeedFactorFromConstructionLevel.Evaluate(level);
        }

        /// <summary>Clears the site and stands <paramref name="def"/> on it: the stage now finished, or staked
        /// ground at the start. The old stage's building, plants, filth, and any blueprint or frame on the site go;
        /// goods and bodies lying on it are set down beside it, not destroyed (<see cref="SetAsideOffSite"/>).</summary>
        private void PutUp(Map.Map map, ThingDef def)
        {
            var cell = new IntVec3(siteX + Width(def) / 2, 0, siteZ + Height(def) / 2);
            var doomed = new List<Thing>();
            var goods = new List<Thing>();
            GreatWorkDef? gw = Def;
            int w = gw?.width ?? 1;
            int h = gw?.height ?? 1;
            foreach (Thing t in map.listerThings.AllThings)
            {
                if (!t.Spawned || t is Pawn) continue;
                if (!OnSite(t.Position, w, h)) continue;
                if (t.def.category == ThingCategory.Item)
                {
                    goods.Add(t);
                }
                else if (t.def.category == ThingCategory.Building || t.def.category == ThingCategory.Plant
                    || t.def.category == ThingCategory.Blueprint
                    || t.def.category == ThingCategory.Frame || t.def.category == ThingCategory.Filth)
                {
                    doomed.Add(t);
                }
            }
            for (int i = 0; i < doomed.Count; i++)
            {
                if (doomed[i].Spawned) doomed[i].Destroy();
            }
            for (int i = 0; i < goods.Count; i++)
            {
                if (goods[i].Spawned) SetAsideOffSite(map, goods[i], w, h);
            }
            GenSpawn.Spawn(ThingMaker.MakeThing(def), cell, map);
            StepPeopleOffSite(map, w, h);
        }

        /// <summary>
        /// Moves <paramref name="item"/> (goods, a haul dropped mid-carry, a body) off the site to the nearest cell
        /// outside it that can be stood on and holds no other item, where a hauler can find it. A builder clearing a
        /// site carries the timber and the tools off it; nobody buries a stack of the town's logs under a monument.
        /// Only when the whole map has no such cell is it lost, which no real map comes near.
        /// </summary>
        private void SetAsideOffSite(Map.Map map, Thing item, int w, int h)
        {
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            for (int i = 1; i < pattern.Count; i++)
            {
                IntVec3 c = item.Position + pattern[i];
                if (!GenGrid.InBounds(c, map) || OnSite(c, w, h) || !GenGrid.Standable(c, map)) continue;
                if (AI.HaulAIUtility.ExistingStackAt(map, c) != null) continue;
                item.Position = c;
                return;
            }
            item.Destroy();
        }

        /// <summary>
        /// Moves anybody, person or beast, left standing inside a stage that cannot be walked (the walls, the finished
        /// work) to the nearest cell outside it they can stand on. Nobody is walled into a monument: the masons clear
        /// the site before the last stones go in, and a child asleep on the foundations is carried off them. The same
        /// step a frame takes for the hauler it rises around (<see cref="GenConstruct.StepOffUnwalkableCell"/>).
        /// </summary>
        private void StepPeopleOffSite(Map.Map map, int w, int h)
        {
            var inside = new List<Pawn>();
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (OnSite(pawns[i].Position, w, h)) inside.Add(pawns[i]);
            }
            for (int i = 0; i < inside.Count; i++) GenConstruct.StepOffUnwalkableCell(inside[i]);
        }

        private bool OnSite(IntVec3 c, int w, int h) =>
            c.x >= siteX && c.x < siteX + w && c.z >= siteZ && c.z < siteZ + h;

        private static int Width(ThingDef def) => Math.Max(1, def.size.x);

        private static int Height(ThingDef def) => Math.Max(1, def.size.z);

        public void ExposeData()
        {
            Scribe_Values.Look(ref defName, "def", "");
            Scribe_Values.Look(ref state, "state", GreatWorkState.NotStarted);
            Scribe_Values.Look(ref stage, "stage");
            Scribe_Values.Look(ref hoursDone, "hoursDone");
            List<int>? got = delivered;
            Scribe_Collections.Look(ref got, "delivered", LookMode.Value);
            delivered = got ?? new List<int>();
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref finishedTick, "finishedTick", -1);
            Scribe_Values.Look(ref siteX, "siteX");
            Scribe_Values.Look(ref siteZ, "siteZ");
            Scribe_Values.Look(ref wait, "wait", GreatWorkWait.None);
            Scribe_Values.Look(ref waitingOn, "waitingOn", "");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                defName ??= "";
                waitingOn ??= "";
            }
        }
    }
}
