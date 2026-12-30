using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.Sim;

namespace SimWorld.Conditions
{
    /// <summary>
    /// One condition currently in force (RimWorld: <c>RimWorld.GameCondition</c>): it starts, it offsets what
    /// it offsets for a while, and it ends. A condition is owned by exactly one
    /// <see cref="GameConditionManager"/> and never moves between them.
    ///
    /// <para/><b>Two tick hooks, not one — and why this port pulls where RimWorld pushes.</b> RimWorld gives a
    /// condition a single <c>GameConditionTick</c> and lets it reach out through <c>GameCondition.AffectedMaps</c>
    /// (its owner map, or <c>Find.Maps</c> for a world-scale condition) whenever it needs to touch a map. That
    /// needs a live registry of open maps. This port has one — <c>Sim.Game.Maps</c> — but it exists only while
    /// a <c>Game</c> does, and a condition is not allowed to quietly stop working when it does not.
    /// So the direction is reversed: <see cref="GameConditionTick"/> runs once per game tick from the owning
    /// manager and owns everything scope-wide (the clock, expiry, scheduling), and
    /// <see cref="GameConditionTickOnMap"/> is called by each map's own manager, for that map, walking up its
    /// parent chain — so a map pulls the conditions that reach it instead of the condition pushing at a list
    /// of maps. A map already ticks and already walks that chain for
    /// <see cref="GameConditionManager.AggregateTemperatureOffset"/>, so this costs nothing new and needs no
    /// registry at all.
    ///
    /// <para/>The consequence to keep in mind when writing one: anything that must happen exactly once per
    /// tick (a countdown, a random draw) belongs in <see cref="GameConditionTick"/>, because
    /// <see cref="GameConditionTickOnMap"/> runs once per open map. <see cref="GameCondition_Flashstorm"/> is
    /// the worked example.
    /// </summary>
    public abstract class GameCondition : IExposable
    {
        /// <summary>A <see cref="duration"/> of this means "until something removes it" (RimWorld:
        /// <c>GameCondition.Permanent</c>, which it carries as a separate bool).</summary>
        public const int PermanentDuration = -1;

        public GameConditionDef def = null!;

        /// <summary>Tick this condition started (RimWorld: <c>GameCondition.startTick</c>).</summary>
        public int startTick;

        /// <summary>How many ticks it runs for, or <see cref="PermanentDuration"/>.</summary>
        public int duration = PermanentDuration;

        /// <summary>The manager holding this condition; set by <see cref="GameConditionManager.RegisterCondition"/>
        /// and re-linked on load. Null only between construction and registration.</summary>
        public GameConditionManager? manager;

        public bool Permanent => duration < 0;

        public int TicksPassed => Find.TickManager.TicksGame - startTick;

        /// <summary>Ticks until this condition ends; <see cref="int.MaxValue"/> while it is permanent.</summary>
        public int TicksLeft => Permanent ? int.MaxValue : startTick + duration - Find.TickManager.TicksGame;

        public bool Expired => !Permanent && TicksLeft <= 0;

        /// <summary>Called once, when the condition is registered — after <see cref="def"/>,
        /// <see cref="startTick"/>, <see cref="duration"/> and <see cref="manager"/> are all set, and never
        /// again on load (RimWorld: <c>GameCondition.Init</c>).</summary>
        public virtual void Init()
        {
            MarkImpactBaseline();
        }

        /// <summary>Nutrition already laid at this condition's def's door when it began, so its end can say
        /// what this one spell cost; -1 when never taken (a subclass whose <see cref="Init"/> skips the base, or
        /// a save from before this field), read as nothing denied.</summary>
        public float nutritionDeniedAtStart = -1f;

        /// <summary>Deaths of <see cref="HarmHediff"/> already counted when this spell began, so its end can say how
        /// many it killed; -1 when never taken (a save from before this field), read as nobody.</summary>
        public int harmDeathsAtStart = -1;

        /// <summary>Takes the baselines <see cref="nutritionDeniedAtStart"/> and <see cref="harmDeathsAtStart"/> from the
        /// storyteller's ledgers.</summary>
        public void MarkImpactBaseline()
        {
            string? source = def?.defName;
            nutritionDeniedAtStart = Find.Storyteller.resourceImpact.NutritionDeniedBy(source);
            harmDeathsAtStart = Find.Storyteller.deaths.DiedOf(HarmHediff?.defName);
        }

        /// <summary>
        /// What this spell of weather kills with: hypothermia for one that cools the air (a cold snap), heatstroke for
        /// one that heats it (a heat wave), nothing for any other. Read off the def's <see
        /// cref="GameConditionDef.temperatureOffset"/>, so a new spell of cold or heat is covered without a list.
        /// </summary>
        public Health.HediffDef? HarmHediff =>
            def == null || def.temperatureOffset == 0f ? null
            : def.temperatureOffset < 0f ? Health.TemperatureDefOf.Hypothermia : Health.TemperatureDefOf.Heatstroke;

        /// <summary>Whether this spell has warned that it is hurting our people (<see cref="WeatherHarmWatch"/>): once per spell.</summary>
        public bool harmWarned;

        /// <summary>Names of our people this spell was seen to kill (<see cref="WeatherHarmWatch"/>), in order of death.</summary>
        public List<string> harmDeadNames = new List<string>();

        /// <summary>How many of <see cref="harmDeadNames"/> were small children or babies.</summary>
        public int harmDeadChildren;

        /// <summary>Who this spell has seen in danger and not yet seen die. Not saved: after a load the ledger still counts
        /// the dead (<see cref="HarmDeathsSinceStart"/>), and the watch picks up whoever is still in danger at its next look.</summary>
        private List<Pawns.Pawn>? endangered;

        /// <summary>Keeps <paramref name="p"/> among those this spell has put in danger.</summary>
        public void Endanger(Pawns.Pawn p)
        {
            endangered ??= new List<Pawns.Pawn>();
            if (!endangered.Contains(p)) endangered.Add(p);
        }

        /// <summary>Moves anyone this spell put in danger who has since died into <see cref="harmDeadNames"/>.</summary>
        public void NoteHarmDead()
        {
            if (endangered == null) return;
            for (int i = 0; i < endangered.Count; i++)
            {
                Pawns.Pawn p = endangered[i];
                // Only a death of the air is the spell's: a freezing child who was carried off by a fever is not.
                if (!p.Dead || p.health?.CauseOfDeath != Pawns.DeathCause.Exposure) continue;
                harmDeadNames.Add(p.Label);
                if (WeatherHarmWatch.IsSmallChild(p)) harmDeadChildren++;
            }
            endangered.RemoveAll(p => p.Dead);
        }

        /// <summary>Our people who have died of <see cref="HarmHediff"/> since this spell began.</summary>
        public int HarmDeathsSinceStart =>
            harmDeathsAtStart < 0 || HarmHediff == null ? 0
                : System.Math.Max(0, Find.Storyteller.deaths.DiedOf(HarmHediff.defName) - harmDeathsAtStart);

        /// <summary>Nutrition this spell has kept off the harvest so far (<see cref="Director.ResourceImpactLedger"/>).</summary>
        public float NutritionDeniedSinceStart =>
            nutritionDeniedAtStart < 0f ? 0f
                : System.Math.Max(0f, Find.Storyteller.resourceImpact.NutritionDeniedBy(def?.defName) - nutritionDeniedAtStart);

        /// <summary>A spell that cost less than this many days of the town's food ends without a letter.</summary>
        public const float LetterWorthyFoodDays = 0.5f;

        /// <summary>
        /// Called once, as the condition is removed — by expiry or by hand (RimWorld:
        /// <c>GameCondition.End</c>, which sends <see cref="GameConditionDef.endMessage"/> as a transient
        /// message). This port has no message channel, and a letter that says only "the heat wave has passed"
        /// tells the player nothing they can use: the Dec 11 playtest had 18 of them in a run, none saying what
        /// the weather cost. So the end is told one of two ways:
        /// <list type="bullet">
        /// <item>When the spell kept a real amount off the harvest (half a day of the town's food or more), a
        /// letter of the start's own <see cref="GameConditionDef.letterDef"/> says how long it lasted and what
        /// it cost, in days of food for the people there are.</item>
        /// <item>Otherwise it is one line in the season's dispatch (<see cref="Letters.SeasonDispatch"/>).</item>
        /// </list>
        /// Real-life analogue: nobody announced that a heat wave was over; the chroniclers of 1315 and 1846
        /// wrote down what the harvest came to.
        /// <para/>
        /// A spell of cold or heat that killed (<see cref="HarmDeathsSinceStart"/>) always ends in a letter that says how
        /// many died of it, and goes into the dispatch with its dead. Before, it went into the dispatch as weather that
        /// "passed without lasting harm" the week five babies froze in it (handsoff-99, days 236 and 240). The
        /// parish registers of the frost of 1709 and the Chicago heat of 1995 are remembered by their dead, not by
        /// their length.
        /// </summary>
        /// <summary>Whether this spell's harm is counted (its dead of <see cref="HarmHediff"/>, the harvest it kept back).
        /// One whose harm is not (a dry thunderstorm, whose fires nothing tallies) goes into the season's dispatch named,
        /// and is never said to have passed without lasting harm (backlog 128).</summary>
        protected virtual bool HarmIsCounted => true;

        public virtual void End()
        {
            if (def?.endMessage == null) return;
            if (HarmHediff != null) WeatherHarmWatch.Sample(this, WeatherHarmWatch.OurPeople());
            float days = TicksPassed / (float)GenDate.TicksPerDay;
            float denied = NutritionDeniedSinceStart;
            string? cost = denied > 0f ? CostSentence(denied, PeopleToFeed()) : null;
            int killed = HarmDeathsSinceStart;
            string? dead = DeadSentence(killed, HarmHediff, WeatherHarmWatch.DeadDetail(killed, harmDeadNames, harmDeadChildren));
            if ((cost != null || dead != null) && def.letterDef != null)
            {
                string text = def.endMessage + " It lasted " + DaysText(days) + "." + (dead != null ? " " + dead : "") + (cost != null ? " " + cost : "");
                Find.LetterStack.ReceiveLetter(def.LabelCap + " over", text, def.letterDef);
                // Its dead are the season's news too: the dispatch says so rather than leaving it out.
                if (dead != null) Find.Storyteller.seasonDispatch.NoteDeadlyWeather(DispatchLine(days) + ", in which " + DeadPhrase(killed, HarmHediff) + WeatherHarmWatch.ChildrenClause(killed, harmDeadChildren));
                return;
            }
            if (dead != null)
            {
                Find.Storyteller.seasonDispatch.NoteDeadlyWeather(DispatchLine(days) + ", in which " + DeadPhrase(killed, HarmHediff) + WeatherHarmWatch.ChildrenClause(killed, harmDeadChildren));
                return;
            }
            if (!HarmIsCounted)
            {
                Find.Storyteller.seasonDispatch.NoteWeatherSeen(DispatchLine(days));
                return;
            }
            Find.Storyteller.seasonDispatch.NoteWeather(DispatchLine(days));
        }

        /// <summary>"5 of our people died of the cold in it.", or null when nobody did; with <paramref name="detail"/>
        /// (<see cref="WeatherHarmWatch.DeadDetail"/>) "7 of our people died of the cold in it, all of them small children
        /// or babies: Hester, Verity, Yorick, Persephone and 3 more."</summary>
        public static string? DeadSentence(int killed, Health.HediffDef? harm, string detail = "")
        {
            if (killed <= 0) return null;
            string phrase = DeadPhrase(killed, harm);
            return char.ToUpperInvariant(phrase[0]) + phrase.Substring(1) + " in it" + detail + ".";
        }

        /// <summary>"5 of our people died of the cold", "one of our people died of the heat".</summary>
        public static string DeadPhrase(int killed, Health.HediffDef? harm)
        {
            string of = harm == Health.TemperatureDefOf.Hypothermia ? " of the cold"
                : harm == Health.TemperatureDefOf.Heatstroke ? " of the heat" : "";
            string who = killed == 1 ? "one of our people" : killed.ToString(CultureInfo.InvariantCulture) + " of our people";
            return who + " died" + of;
        }

        /// <summary>"It kept about 4 days of food for our 42 people off the harvest.", or null when the cost
        /// is under <see cref="LetterWorthyFoodDays"/> or there is nobody to feed.</summary>
        public static string? CostSentence(float nutritionDenied, int people)
        {
            if (nutritionDenied <= 0f || people <= 0) return null;
            float foodDays = nutritionDenied / (people * Needs.Need_Food.BaseFoodFallPerTick * GenDate.TicksPerDay);
            if (foodDays < LetterWorthyFoodDays) return null;
            return "It kept about " + DaysText(foodDays) + " of food for our " + people.ToString(CultureInfo.InvariantCulture)
                + (people == 1 ? " person" : " people") + " off the harvest.";
        }

        /// <summary>The civilization's living people: the measured settlements' citizens, else the storyteller's count.</summary>
        private static int PeopleToFeed()
        {
            int people = Research.EraConditionContext.Now().Citizens;
            return people > 0 ? people : Director.StorytellerPawnEvents.LivingMemberCount();
        }

        /// <summary>"a heat wave of 3 days", or "a dry thunderstorm" for a spell shorter than a day.</summary>
        public string DispatchLine(float days)
        {
            string label = def?.label ?? def?.defName ?? GetType().Name;
            string article = label.Length > 0 && "aeiouAEIOU".IndexOf(label[0]) >= 0 ? "an " : "a ";
            return days >= 1f ? article + label + " of " + DaysText(days) : article + label;
        }

        private static string DaysText(float days)
        {
            string n = days.ToString(days < 10f ? "0.#" : "0", CultureInfo.InvariantCulture);
            return n == "1" ? "1 day" : n + " days";
        }

        /// <summary>Once per game tick, from the manager that owns this condition. See the class doc.</summary>
        public virtual void GameConditionTick()
        {
        }

        /// <summary>Once per game tick <i>per open map this condition reaches</i>, from that map's own
        /// manager. See the class doc for why this is separate.</summary>
        public virtual void GameConditionTickOnMap(Map.Map map)
        {
        }

        /// <summary>°C this condition adds to the outdoor temperature of every map it reaches (RimWorld:
        /// <c>GameCondition.TemperatureOffset</c>). Summed with every other active condition's by
        /// <see cref="GameConditionManager.AggregateTemperatureOffset"/> and folded into the weather module's
        /// existing arithmetic — see <c>Weather.WeatherManager</c>.</summary>
        public virtual float TemperatureOffset() => 0f;

        /// <summary>Multiplier this condition applies to plant growth and off-map settlement production
        /// reaching every map/settlement it scopes over (RimWorld has no condition like this to port —
        /// <see cref="GameCondition_Drought"/> is the first and, so far, only override). 1 — the
        /// multiplicative identity, as 0 is <see cref="TemperatureOffset"/>'s additive one — so a condition
        /// with nothing to say about growth costs a caller nothing. Multiplied together by
        /// <see cref="GameConditionManager.AggregateGrowthFactor"/>, the same way <see cref="TemperatureOffset"/>
        /// is summed by <see cref="GameConditionManager.AggregateTemperatureOffset"/>.</summary>
        public virtual float GrowthFactor() => 1f;

        /// <summary>What a letter or the god view calls this condition.</summary>
        public virtual string Label => def?.LabelCap ?? GetType().Name;

        public virtual void ExposeData()
        {
            GameConditionDef? d = def;
            Scribe_Defs.Look(ref d, "def");
            def = d!;
            Scribe_Values.Look(ref startTick, "startTick");
            Scribe_Values.Look(ref duration, "duration", PermanentDuration);
            Scribe_Values.Look(ref nutritionDeniedAtStart, "nutritionDeniedAtStart", -1f);
            Scribe_Values.Look(ref harmDeathsAtStart, "harmDeathsAtStart", -1);
            Scribe_Values.Look(ref harmWarned, "harmWarned");
            List<string>? names = harmDeadNames;
            Scribe_Collections.Look(ref names, "harmDeadNames", LookMode.Value);
            harmDeadNames = names ?? new List<string>();
            Scribe_Values.Look(ref harmDeadChildren, "harmDeadChildren");
        }
    }

    /// <summary>
    /// Builds a condition from its def (RimWorld: <c>RimWorld.GameConditionMaker</c>). The one place
    /// <see cref="GameConditionDef.conditionClass"/> is instantiated, so every condition in the game is born
    /// with its def, its start tick and its duration already set — <see cref="GameCondition.Init"/> can rely
    /// on all three.
    /// </summary>
    public static class GameConditionMaker
    {
        /// <summary>A condition of <paramref name="def"/> running for <paramref name="duration"/> ticks
        /// (<see cref="GameCondition.PermanentDuration"/> for one that does not expire on its own).</summary>
        public static GameCondition MakeCondition(GameConditionDef def, int duration)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            var condition = (GameCondition)Activator.CreateInstance(def.conditionClass)!;
            condition.def = def;
            condition.startTick = Find.TickManager.TicksGame;
            condition.duration = duration;
            return condition;
        }

        /// <summary>A condition running for <paramref name="days"/> in-game days, rounded to whole ticks.</summary>
        public static GameCondition MakeConditionForDays(GameConditionDef def, float days) =>
            MakeCondition(def, (int)(days * GenDate.TicksPerDay));
    }

    /// <summary>
    /// A condition that is nothing but a standing temperature offset — a heat wave, a cold snap (RimWorld:
    /// <c>GameCondition_HeatWave</c> / <c>GameCondition_ColdSnap</c>, one class each with the number
    /// hardcoded in an override).
    ///
    /// <para/><b>It comes on and goes off over a few hours</b> (RimWorld: <c>GameConditionUtility.LerpInOutValue</c>
    /// with <c>GameCondition_HeatWave</c>'s 12,000 ticks, read from the 1.0 decompile): the offset climbs from
    /// nothing to the def's number over its first <see cref="LerpTicks"/> and falls back over its last, so a
    /// heat wave can be felt coming. A permanent one never falls back.
    ///
    /// <para/><b>One class, two defs.</b> The two RimWorld classes differ in exactly one number and nothing
    /// else, so this port keeps the class and moves the number to
    /// <see cref="GameConditionDef.temperatureOffset"/>. A third temperature condition — a long winter, a
    /// climate cycle — then needs content and no code.
    ///
    /// <para/><b>What it reuses rather than rebuilds.</b> Nothing here computes a temperature. The weather
    /// module already owns the outdoor-temperature arithmetic (<c>Weather.GenTemperature</c>) and already
    /// takes an offset argument; <c>Weather.WeatherManager.UpdateOutdoorTemperature</c> adds this condition's
    /// aggregate to the weather's own offset, and every consumer that already read
    /// <c>Map.outdoorTemperature</c> — rooms, plant growth, corpse rot — sees the heat wave without a line
    /// of change. <c>WeatherDef.temperatureOffset</c>'s own doc named this as the seam a real GameCondition
    /// system would plug into; this is that plug.
    /// </summary>
    public class GameCondition_TemperatureOffset : GameCondition
    {
        /// <summary>RimWorld: <c>GameCondition_HeatWave.LerpTicks</c>.</summary>
        public const int LerpTicks = 12000;

        /// <summary>Once an hour, looks at who the cold or heat is hurting (<see cref="WeatherHarmWatch"/>, backlog 128).</summary>
        public override void GameConditionTick()
        {
            if (HarmHediff == null || TicksPassed <= 0 || TicksPassed % WeatherHarmWatch.IntervalTicks != 0) return;
            WeatherHarmWatch.Sample(this, WeatherHarmWatch.OurPeople());
        }

        public override float TemperatureOffset()
        {
            if (def == null) return 0f;
            float strength = Math.Min(1f, Math.Min((float)TicksPassed / LerpTicks, (float)TicksLeft / LerpTicks));
            return def.temperatureOffset * Math.Max(0f, strength);
        }
    }
}
