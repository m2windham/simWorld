using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Offices;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Work;

namespace SimWorld.Director
{
    /// <summary>
    /// The first time each thing a new player has to learn happens, one letter that says what happened, who it
    /// touches, the numbers and the lever (lane L7, onboarding C2 and C3). Played cold, a new player met a
    /// caravan that arrived in silence, an elder who died of a wound nobody had been set to tend, and edicts that
    /// lapsed into a cooldown nobody had mentioned; each of these is taught once, when it first happens, and
    /// never again. A raid's ending is not one of them: the raid account (lane L3) already tells it.
    ///
    /// <para/><b>The founding council.</b> The game's first letter is the scenario's opening line, sent before
    /// the band has a leader. Once the first office sweep seats an elder (day 1), this composes the band's first
    /// council from live state: who leads, what the age asks and how far the band is from it, how long until the
    /// season closes the roads, the decisions open right now, and any band sworn against them.
    ///
    /// <para/><b>Where it lives.</b> Ticked and saved by <see cref="RaidingSeason"/>, which the storyteller already
    /// ticks once per interval for the civilization and already saves, so no shared file changes to carry it.
    ///
    /// <para/><b>Analogue.</b> The first meetings at Jamestown and Plymouth set down who would lead, what had to be
    /// built before winter and who the neighbours were; the lessons are what the colonists' own letters home
    /// record learning the hard way (the first trade with the Powhatan, the first sickness, the first houses).
    /// </summary>
    public sealed class FirstLessons : IExposable
    {
        /// <summary>The founding council waits for an elder to be seated, at most this long into the game.</summary>
        public const int FoundingWaitTicks = GenDate.TicksPerDay * 3 / 2;

        /// <summary>Past this the game is not a new one (a save from before these letters, or a scenario that
        /// starts late), and there is no founding council to hold.</summary>
        public const int FoundingLatestTicks = GenDate.TicksPerDay * 5;

        /// <summary>A wound infection taught once it reaches the severity of its first serious stage (RimWorld's
        /// WoundInfection "major" stage, 0.33): early enough to save the patient, late enough to be real.</summary>
        public const float WoundLessonSeverity = 0.33f;

        /// <summary>The unhoused lesson waits this many days: the band makes camp first, and nobody has a roof on
        /// the first night.</summary>
        public const int UnhousedLessonDay = 3;

        public const string FoundingLabel = "The first council";
        public const string CaravanLabel = "Traders have come";
        public const string WoundLabel = "A wound has gone bad";
        public const string WoundMendedLabel = "A bad wound has mended";
        public const string UnhousedLabel = "Most of the band sleeps in the open";
        public const string EdictLabel = "An edict has run its course";

        private const string EdictLapsePrefix = "Edict ran its course: ";

        private const int CurrentVersion = 1;

        private int version = CurrentVersion;
        private bool foundingDone;
        private bool caravanDone;
        private bool woundDone;
        private bool unhousedDone;
        private bool edictDone;

        /// <summary>The person the wound lesson warned about, while the infection runs; null once it is settled. A
        /// letter that says "kills within a few days" and is never followed told the player nothing of how it ended
        /// (round 4, rusher seed 101: Quarrymore, day 27). A death has its own letter, so only a mending is told here.</summary>
        private Pawn? woundPatient;
        private string woundPart = string.Empty;
        private bool woundWasTended;
        private int woundWarnedTick;

        /// <summary>The soonest a mending is told after the warning. An infection does not clear in hours, and a town read
        /// at the coarse tier settles one in a single step (AbstractDiseaseResolver), so "gone bad" and "has mended"
        /// once arrived on the same day (round 5, hands-off seed 101, day 69).</summary>
        public const int MinMendTicks = 2 * GenDate.TicksPerDay;

        /// <summary>The tick of the last chronicle line read for a lapsed edict.</summary>
        private int edictCursorTick = -1;

        public bool FoundingDone => foundingDone;
        public bool CaravanDone => caravanDone;
        public bool WoundDone => woundDone;
        public bool UnhousedDone => unhousedDone;
        public bool EdictDone => edictDone;

        /// <summary>Called once per storyteller interval with the player's civilization.</summary>
        public void Tick(IIncidentTarget? target)
        {
            if (!(target is CivilizationTarget civ)) return;
            if (Find.LetterStack == null) return;
            int now = Find.TickManager.TicksGame;
            if (!foundingDone) TryFounding(civ, now);
            if (!caravanDone) TryCaravan(civ);
            if (!woundDone) TryWound(civ);
            if (woundPatient != null) FollowWound();
            if (!unhousedDone) TryUnhoused(civ, now);
            if (!edictDone) TryEdict();
        }

        // ---- C2: the founding council ----

        private void TryFounding(CivilizationTarget civ, int now)
        {
            if (now > FoundingLatestTicks) { foundingDone = true; return; }
            World.Settlement? seat = civ.Seat;
            if (seat == null) return;
            Pawn? elder = OfficeDefOf.Elder == null ? null : OfficeManager.HolderIn(OfficeDefOf.Elder, seat.Citizens);
            if (elder == null && now < FoundingWaitTicks) return;
            foundingDone = true;
            Find.LetterStack.ReceiveLetter(FoundingLabel, FoundingText(civ), LetterDefOf.NeutralEvent);
        }

        /// <summary>The founding council's text, from live state.</summary>
        public static string FoundingText(CivilizationTarget civ)
        {
            var sb = new StringBuilder();
            World.Settlement? seat = civ.Seat;
            int people = seat == null ? 0 : seat.Citizens.Count(p => !p.Dead);
            string place = seat == null || string.IsNullOrEmpty(seat.name) ? "this place" : seat.name;
            sb.Append(Num(people)).Append(" people have made camp at ").Append(place).Append('.');

            Pawn? elder = seat == null || OfficeDefOf.Elder == null ? null : OfficeManager.HolderIn(OfficeDefOf.Elder, seat.Citizens);
            Pawn? steward = seat == null || OfficeDefOf.Steward == null ? null : OfficeManager.HolderIn(OfficeDefOf.Steward, seat.Citizens);
            if (elder != null) sb.Append(' ').Append(elder.Label).Append(", the eldest, keeps what the band knows");
            if (steward != null && steward != elder) sb.Append(elder != null ? ", and " : " ").Append(steward.Label).Append(" speaks for the camp");
            if (elder != null || steward != null) sb.Append('.');

            string? asks = AgeAsks();
            if (asks != null) sb.Append("\n\nWhat this age asks: ").Append(asks);

            string? food = seat == null ? null : FoodAhead(seat);
            if (food != null) sb.Append("\n\n").Append(food);

            string? season = SeasonAhead(civ);
            if (season != null) sb.Append("\n\n").Append(season);

            string? enemies = SwornEnemies();
            if (enemies != null) sb.Append("\n\n").Append(enemies);

            sb.Append("\n\nWhat you can decide now: ");
            List<string> edicts = OpenEdicts();
            if (edicts.Count > 0) sb.Append("issue an edict (").Append(string.Join("; ", edicts)).Append("), ");
            sb.Append("choose what the band studies next, or set who does which work first.");
            return sb.ToString();
        }

        private static string? AgeAsks()
        {
            EraDef? era = Find.ResearchManager?.CurrentEra;
            if (era?.conditions == null || era.conditions.Count == 0) return null;
            EraConditionContext ctx = EraConditionContext.Now();
            var parts = new List<string>();
            foreach (EraCondition condition in era.conditions)
            {
                string line = condition.Label;
                if (condition is EraCondition_Housed && ctx.Citizens > 0)
                    line += " (" + Num(ctx.Housed) + " of " + Num(ctx.Citizens) + " do tonight)";
                parts.Add(line);
            }
            return string.Join("; ", parts) + ".";
        }

        /// <summary>How many times the wait for the harvest the stores must cover before the founding council says they
        /// last until then. Not sourced: room for births and spoilage over the first weeks.</summary>
        public const float FoodAheadMargin = 1.5f;

        /// <summary>
        /// The band's food, before anything goes wrong with it (backlog 86: a day-9 "Stores nearly empty" was the first a
        /// new player heard of food). What it carried, how far off the first harvest is, and what feeds it until then:
        /// the same numbers the stores letters later quote (<see cref="Economy.FoodForecast"/>), so the first of those
        /// reads as the lesson's sequel rather than out of nowhere. Null without a map to read.
        /// </summary>
        internal static string? FoodAhead(World.Settlement seat)
        {
            Map.Map? map = seat.InteriorMap;
            if (map == null) return null;
            float burn = AI.HuntingInitiative.NutritionEatenPerDay(seat, map);
            if (burn <= 0f) return null;
            int mouths = seat.Citizens.Count(p => !p.Dead);
            float days = AI.HuntingInitiative.NutritionAvailable(seat, map) / burn;
            ThingDef? crop = Building.FarmingInitiative.CropFor(map);
            float toHarvest = Building.HarvestCalendar.DaysToNextHarvest(map, crop, Weather.MapClimate.TryResolve(map));

            var sb = new StringBuilder("Food: ");
            sb.Append(Economy.FoodForecast.AboutDays(days)).Append(" in store for ").Append(Num(mouths)).Append(mouths == 1 ? " mouth. " : " mouths. ");
            if (float.IsInfinity(toHarvest))
            {
                sb.Append("Nothing will ripen here for now, so the band eats what its hunters and foragers bring in.");
                return sb.ToString();
            }
            string cropWord = Building.HarvestCalendar.CropWord(crop);
            sb.Append(char.ToUpperInvariant(cropWord[0])).Append(cropWord.Substring(1)).Append(" can first be cut in ")
                .Append(Economy.FoodForecast.AboutDays(toHarvest));
            if (days >= toHarvest * FoodAheadMargin)
            {
                sb.Append(", and the stores last until then.");
                return sb.ToString();
            }
            // A store about as long as the wait is no promise: mouths are born, meat spoils, and the seed-99 band that
            // held 11 days against an 11-day crop was down to one on day 12.
            sb.Append(days >= toHarvest
                ? "; the stores would only just last that long, so the band lives on what its hunters and foragers bring in."
                : "; until then the band eats what its hunters and foragers bring in.");
            EdictDef? hunt = DefDatabase<EdictDef>.GetNamedSilentFail("HuntersMandate");
            if (hunt != null && Find.God.CanActivate(hunt))
            {
                sb.Append(" If the stores run low first, a ").Append(hunt.label ?? hunt.defName).Append(" sends every able hand after game.");
            }
            return sb.ToString();
        }

        private static string? SeasonAhead(CivilizationTarget civ)
        {
            int ticks = RaidingSeason.TicksUntilLull(civ);
            RaidingSeason.LullKind? kind = RaidingSeason.NextLullKind(civ);
            if (ticks < 0 || kind == null) return null;
            int days = (int)Math.Round((float)ticks / GenDate.TicksPerDay);
            string what = kind switch
            {
                RaidingSeason.LullKind.Rains => "The rains",
                RaidingSeason.LullKind.HardMonths => "Cold rain and short days",
                RaidingSeason.LullKind.PolarNight => "The polar night",
                _ => "Snow",
            };
            if (days <= 0) return what + " already close the roads, so no raiders will come for now; the cold is the danger, and a roof is the answer.";
            return what + " will close the roads in about " + Num(days) + " days. Until then raiders can come, and when it comes "
                + "the band will want roofs and food laid by.";
        }

        private static string? SwornEnemies()
        {
            FactionManager? factions = Find.FactionManager;
            if (factions == null) return null;
            List<string> names = factions.AllFactionsVisible
                .Where(f => !f.def.isPlayer && f.IsPermanentEnemy && !string.IsNullOrEmpty(f.name))
                .Select(f => f.name).ToList();
            if (names.Count == 0) return null;
            string who = names.Count == 1 ? names[0] + " is a band" : JoinAnd(names) + " are bands";
            return who + " sworn against everyone. No treaty binds them, but when they demand tribute, paying buys a year "
                + "without their raids, and paying " + Num(Faction.TributesToSettle) + " times settles them as neighbours.";
        }

        private static List<string> OpenEdicts()
        {
            var lines = new List<string>();
            GodManager god = Find.God;
            foreach (EdictDef def in DefDatabase<EdictDef>.AllDefsListForReading)
            {
                if (!god.CanActivate(def)) continue;
                string line = def.label ?? def.defName;
                if (def.durationDays > 0f) line += ", for " + Num((int)Math.Round(def.durationDays)) + " days";
                lines.Add(line);
                if (lines.Count == 3) break;
            }
            return lines;
        }

        // ---- C3: the first caravan ----

        private void TryCaravan(CivilizationTarget civ)
        {
            foreach (World.Settlement settlement in civ.Settlements)
            {
                Economy.TraderCaravan? caravan = Economy.TraderArrival.At(settlement.tile);
                if (caravan == null) continue;
                caravanDone = true;
                Find.LetterStack.ReceiveLetter(CaravanLabel, CaravanText(caravan, settlement), LetterDefOf.PositiveEvent);
                return;
            }
        }

        public static string CaravanText(Economy.TraderCaravan caravan, World.Settlement settlement)
        {
            string who = caravan.Faction == null || string.IsNullOrEmpty(caravan.Faction.name) ? "Traders" : "Traders of " + caravan.Faction.name;
            int days = Math.Max(1, (int)Math.Round((float)caravan.TicksUntilDeparture / GenDate.TicksPerDay));
            return who + " have come to " + (string.IsNullOrEmpty(settlement.name) ? "the camp" : settlement.name) + " and will stay about "
                + Num(days) + (days == 1 ? " day" : " days") + ". They will buy what the band can spare, sell what they carry, or take "
                + "a gift, and a gift is remembered. When they leave, what they carried goes with them.";
        }

        // ---- C3: the first wound gone bad with nobody tending it ----

        private void TryWound(CivilizationTarget civ)
        {
            HediffDef? infection = HediffDefOf.WoundInfection;
            if (infection == null) return;
            foreach (World.Settlement settlement in civ.Settlements)
            {
                foreach (Pawn pawn in settlement.Citizens)
                {
                    if (pawn.Dead || pawn.health?.hediffSet == null) continue;
                    foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                    {
                        if (hediff.def != infection || hediff.IsTended || hediff.Severity < WoundLessonSeverity) continue;
                        woundDone = true;
                        woundPatient = pawn;
                        woundPart = hediff.Part?.Label ?? string.Empty;
                        woundWasTended = false;
                        woundWarnedTick = Find.TickManager.TicksGame;
                        Find.LetterStack.ReceiveLetter(WoundLabel, WoundText(pawn, hediff, settlement), LetterDefOf.NegativeEvent);
                        return;
                    }
                }
            }
        }

        /// <summary>Watches the infection the wound lesson warned about until it ends. A death is told by its own letter
        /// ("has died of infection"); a mending is told here, once, with whether anyone dressed it.</summary>
        private void FollowWound()
        {
            Pawn patient = woundPatient!;
            if (patient.Dead || patient.health?.hediffSet == null) { woundPatient = null; return; }
            HediffDef? infection = HediffDefOf.WoundInfection;
            bool stillInfected = false;
            foreach (Hediff hediff in patient.health.hediffSet.hediffs)
            {
                if (hediff.def != infection) continue;
                stillInfected = true;
                if (hediff.IsTended) woundWasTended = true;
            }
            if (stillInfected) return;
            if (Find.TickManager.TicksGame - woundWarnedTick < MinMendTicks) return;
            Find.LetterStack.ReceiveLetter(WoundMendedLabel, MendedText(patient.Label, woundPart, woundWasTended), LetterDefOf.PositiveEvent);
            woundPatient = null;
        }

        /// <summary>"Quarrymore's left leg has mended: the infection is gone. Someone dressed it in time."</summary>
        internal static string MendedText(string patient, string part, bool tended)
        {
            string what = part.Length > 0 ? patient + "'s " + part : patient + "'s wound";
            return what + " has mended: the infection is gone. "
                + (tended
                    ? "Someone cleaned and dressed it in time."
                    : patient + " came through it, as some do and many do not.");
        }

        public static string WoundText(Pawn patient, Hediff infection, World.Settlement settlement)
        {
            var sb = new StringBuilder();
            sb.Append(patient.Label).Append("'s wound");
            if (infection.Part != null) sb.Append(" on the ").Append(infection.Part.Label);
            sb.Append(" has gone bad, and nobody has tended it. Left alone an infection like this kills within a few days; "
                + "cleaned and dressed, most people recover.");

            WorkTypeDef? doctor = WorkTypeDefOf.Doctor;
            int doctorsFirst = 0;
            int doctorsAtAll = 0;
            if (doctor != null)
            {
                foreach (Pawn p in settlement.Citizens)
                {
                    if (!CanTend(p, patient, doctor)) continue;
                    int priority = p.workSettings.GetPriority(doctor);
                    if (priority > 0) doctorsAtAll++;
                    if (priority == 1) doctorsFirst++;
                }
            }
            string work = doctor?.gerundLabel ?? "doctoring";
            if (doctorsAtAll == 0) sb.Append("\n\nNobody in ").Append(Place(settlement)).Append(" will do ").Append(work).Append(" at all.");
            else if (doctorsFirst == 0) sb.Append("\n\n").Append(Num(doctorsAtAll)).Append(doctorsAtAll == 1 ? " person does " : " people do ")
                .Append(work).Append(", but none puts it first, so the sick wait behind every other job.");
            else sb.Append("\n\n").Append(Num(doctorsFirst)).Append(doctorsFirst == 1 ? " person puts " : " people put ")
                .Append(work).Append(" first, and still nobody has reached the wound.");

            int medicine = MedicineOnHand(settlement);
            sb.Append(medicine > 0 ? " There is medicine for " + Num(medicine) + (medicine == 1 ? " dressing" : " dressings") + " in the camp."
                                   : " There is no medicine in the camp; a dressing without it is a poorer one.");
            sb.Append(" Setting someone to put ").Append(work).Append(" first is how the sick get seen to.");
            return sb.ToString();
        }

        /// <summary>Whether <paramref name="p"/> could tend the wound at all: alive, up, past babyhood, and not barred
        /// from the work. The count once took in babies and the bedridden (round 4, builder seed 99 day 281: "46 people
        /// do doctoring" in a town with infants in it), which told the player the town had more hands than it did.</summary>
        internal static bool CanTend(Pawn p, Pawn patient, WorkTypeDef doctor) =>
            !p.Dead && p != patient && p.workSettings != null && p.workSettings.EverWork && !p.Downed
            && p.ageTracker?.CurLifeStage?.developmentalStage != DevelopmentalStage.Baby
            && !p.WorkTypeIsDisabled(doctor);

        private static int MedicineOnHand(World.Settlement settlement)
        {
            int count = 0;
            foreach (KeyValuePair<ThingDef, int> store in settlement.Stores)
            {
                if (store.Key.IsMedicine) count += store.Value;
            }
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return count;
            foreach (Things.Thing thing in map.listerThings.ThingsInGroup(Map.ThingRequestGroup.Item))
            {
                if (thing.def.IsMedicine) count += thing.stackCount;
            }
            return count;
        }

        // ---- C3: half the band unhoused ----

        private void TryUnhoused(CivilizationTarget civ, int now)
        {
            if (GenDate.DaysPassedAt(now) < UnhousedLessonDay) return;
            EraConditionContext ctx = EraConditionContext.Now();
            if (!ctx.Measurable || ctx.Citizens == 0 || ctx.Housed * 2 >= ctx.Citizens) return;
            unhousedDone = true;
            Find.LetterStack.ReceiveLetter(UnhousedLabel, UnhousedText(ctx.Housed, ctx.Citizens), LetterDefOf.NeutralEvent);
        }

        public static string UnhousedText(int housed, int citizens)
        {
            var sb = new StringBuilder();
            sb.Append(Num(citizens - housed)).Append(" of the band's ").Append(Num(citizens))
                .Append(" people still sleep in the open. Cold, rain and heat all reach a sleeper without a roof, and a run of bad "
                + "nights wears people down before anything else does.");
            EdictDef? roofs = DefDatabase<EdictDef>.GetNamedSilentFail("RaiseTheRoofs");
            if (roofs != null && Find.God.CanActivate(roofs))
            {
                sb.Append(" An edict to ").Append(roofs.label).Append(" puts building before every other job for ")
                    .Append(Num((int)Math.Round(roofs.durationDays))).Append(" days and sets the band to learn the pit house; ");
                sb.Append("the fields and the hunt wait while it holds.");
            }
            else
            {
                sb.Append(" Putting building first in the work each person does is how the roofs go up sooner.");
            }
            return sb.ToString();
        }

        // ---- C3: the first edict to run its course ----

        private void TryEdict()
        {
            Storyteller? teller = Find.Storyteller;
            if (teller == null) return;
            IReadOnlyList<ChronicleEntry> chronicle = teller.Chronicle;
            int newest = edictCursorTick;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                ChronicleEntry entry = chronicle[i];
                if (entry.tick < edictCursorTick) break;
                if (entry.tick > newest) newest = entry.tick;
                string text = entry.incidentDefName ?? "";
                if (!text.StartsWith(EdictLapsePrefix, StringComparison.Ordinal)) continue;
                EdictDef? def = DefDatabase<EdictDef>.AllDefsListForReading.FirstOrDefault(d => text == EdictLapsePrefix + d.LabelCap + ".");
                if (def == null) continue;
                edictDone = true;
                Find.LetterStack.ReceiveLetter(EdictLabel, EdictText(def), LetterDefOf.NeutralEvent);
                return;
            }
            edictCursorTick = newest;
        }

        public static string EdictText(EdictDef def)
        {
            var sb = new StringBuilder();
            sb.Append(def.LabelCap).Append(" has run its ").Append(Num((int)Math.Round(def.durationDays)))
                .Append(" days, and the band goes back to its usual work.");
            if (def.cooldownDays > 0f)
                sb.Append(" It cannot be called again for ").Append(Num((int)Math.Round(def.cooldownDays))).Append(" days.");
            sb.Append(" An edict with a set span ends on its own; one without stays in force until you rescind it.");
            return sb.ToString();
        }

        // ---- wording ----

        private static string Place(World.Settlement settlement) => string.IsNullOrEmpty(settlement.name) ? "the camp" : settlement.name;

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        private static string JoinAnd(List<string> items) =>
            items.Count <= 1 ? string.Join("", items) : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];

        /// <summary>The lessons of a game saved before they existed: all taught, so none arrives years late.</summary>
        public static FirstLessons AllTaught() => new FirstLessons
        {
            foundingDone = true, caravanDone = true, woundDone = true, unhousedDone = true, edictDone = true,
        };

        public void ExposeData()
        {
            // A save from before these letters has no version: it is past its first lessons, so none is sent late.
            Scribe_Values.Look(ref version, "version", 0);
            Scribe_Values.Look(ref foundingDone, "foundingDone");
            Scribe_Values.Look(ref caravanDone, "caravanDone");
            Scribe_Values.Look(ref woundDone, "woundDone");
            Scribe_Values.Look(ref unhousedDone, "unhousedDone");
            Scribe_Values.Look(ref edictDone, "edictDone");
            Scribe_Values.Look(ref edictCursorTick, "edictCursorTick", -1);
            if (Scribe.mode == LoadSaveMode.Saving && woundPatient != null && woundPatient.Dead) woundPatient = null;
            Scribe_References.Look(ref woundPatient, "woundPatient");
            Scribe_Values.Look(ref woundPart, "woundPart", string.Empty);
            Scribe_Values.Look(ref woundWasTended, "woundWasTended");
            Scribe_Values.Look(ref woundWarnedTick, "woundWarnedTick");
            if (Scribe.mode == LoadSaveMode.LoadingVars && version < CurrentVersion)
            {
                foundingDone = caravanDone = woundDone = unhousedDone = edictDone = true;
                version = CurrentVersion;
            }
        }
    }
}
