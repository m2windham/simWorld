using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>How a settlement puts strangers' dead away: earth over them in a common pit, or a pyre.</summary>
    public enum StrangersRite
    {
        /// <summary>A mass grave: the dump is a pit, and citizens cover each body in it (<see cref="WorkGiver_CoverDumpedBody"/>).</summary>
        Pit,

        /// <summary>A funeral pyre beside the dump: bodies are laid on it and burned (<see cref="Building_Pyre"/>).</summary>
        Pyre,
    }

    /// <summary>
    /// A funeral pyre: a stack of wood the bodies of strangers are laid on and burned (SimWorld's own; RimWorld's
    /// player burns bodies at a crematorium bench or a campfire by hand, and there is nothing of a pyre to port).
    /// <para/>
    /// <b>Why it exists.</b> A town that kills raiders has to do something with them, and across the ages there were two
    /// answers: a common pit, or fire. Which one was custom (<see cref="GraveyardInitiative.RiteFor"/>): Bronze Age
    /// Europe cremated (the urnfield cultures), and so did the Greeks and Romans, who burned the battlefield dead on
    /// pyres (the truce to burn the dead in the Iliad, Roman battlefield pyres). Before and after, the fight's dead
    /// went into a pit (medieval Towton and Visby, and every modern war's mass graves). Either way it was done within
    /// days and away from homes, for decency and for hygiene.
    /// <para/>
    /// <b>How it runs.</b> The settlement raises one beside its dump when strangers' dead lie about and its custom is
    /// fire. It is built like any building, from wood, by a citizen's work. Haulers lay strangers' bodies on it (it is
    /// storage, priority <see cref="StoragePriority.Important"/>, above the dump), up to <see cref="Capacity"/>. A
    /// citizen lights it (<see cref="WorkGiver_LightPyre"/>) once it is full, nobody else waits to be laid on it, or
    /// the first body on it has waited <see cref="PyreTuning.LongestWaitTicks"/>. It burns for
    /// <see cref="PyreTuning.BurnTicks"/>, and then the bodies and the pyre are gone. A body on a pyre is inside it, so
    /// nobody sees it rot (<see cref="Corpse.GiveObservedThought"/>).
    /// <para/>
    /// Not modelled: the fire spreading, smoke, ash, the wood a pyre burns beyond what it was built from.
    /// </summary>
    public class Building_Pyre : Building_Casket, IStoreSettingsParent, IHaulDestination
    {
        private StorageSettings storageSettings;

        /// <summary>The tick it was lit, or -1 while it stands unlit.</summary>
        private int litTick = -1;

        /// <summary>The tick the first body was laid on it, or -1 while it holds none.</summary>
        private int firstLaidTick = -1;

        public Building_Pyre()
        {
            storageSettings = new StorageSettings { Owner = this };
        }

        /// <summary>Bodies a pyre takes: six. A pyre for one body is about two metres by one of stacked wood; one this
        /// size burns a few at once. This port's own figure, pinned as "more than one, and a bound".</summary>
        public const int Capacity = 6;

        public int BodyCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < innerContainer.Count; i++)
                {
                    if (innerContainer[i] is Corpse) n++;
                }
                return n;
            }
        }

        public bool IsLit => litTick >= 0;

        public int LitTick => litTick;

        /// <summary>How far the burning has gone, 0 unlit to 1 burned out.</summary>
        public float BurnFraction
        {
            get
            {
                if (!IsLit) return 0f;
                int now = Find.TickManager?.TicksGame ?? litTick;
                float f = (now - litTick) / (float)PyreTuning.BurnTicks;
                return f < 0f ? 0f : f > 1f ? 1f : f;
            }
        }

        /// <summary>Unlit with room for another body.</summary>
        public bool HasRoom => !IsLit && BodyCount < Capacity;

        public bool StorageTabVisible => !IsLit;

        public StorageSettings GetStoreSettings() => storageSettings;

        public StorageSettings? GetParentStoreSettings() => def?.building?.fixedStorageSettings;

        public override string Label => IsLit ? "burning pyre" : base.Label;

        public override void PostMake()
        {
            base.PostMake();
            storageSettings = new StorageSettings(this);
            StorageSettings? defaults = def.building?.defaultStorageSettings;
            if (defaults != null) storageSettings.CopyFrom(defaults);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            StorageSettings? settings = storageSettings;
            Scribe_Deep.Look(ref settings, "storageSettings");
            storageSettings = settings ?? new StorageSettings();
            storageSettings.Owner = this;
            Scribe_Values.Look(ref litTick, "litTick", -1);
            Scribe_Values.Look(ref firstLaidTick, "firstLaidTick", -1);
        }

        /// <summary>A stranger's body (never one of the settlement's own: they go to graves), while it is unlit and
        /// has room.</summary>
        public override bool Accepts(Thing thing)
        {
            if (!base.Accepts(thing) || !HasRoom) return false;
            if (!(thing is Corpse body) || body.InnerPawn == null || !body.InnerPawn.RaceProps.Humanlike) return false;
            if (PawnUtility.IsColonist(body.InnerPawn)) return false;
            return storageSettings.AllowedToAccept(thing);
        }

        public override bool TryAcceptThing(Thing thing)
        {
            // The dead give up their arms and metal before the fire takes them (SpoilsOfBattle).
            if (Map != null && thing is Corpse body && Accepts(thing)) SpoilsOfBattle.Strip(body, thing.Spawned ? thing.Position : Position, Map);
            if (!base.TryAcceptThing(thing)) return false;
            if (firstLaidTick < 0) firstLaidTick = Find.TickManager?.TicksGame ?? 0;
            return true;
        }

        public override bool TryAcceptCarried(Pawn_CarryTracker hands)
        {
            if (Map != null && hands.CarriedThing is Corpse body && Accepts(body) && hands.Pawn.Spawned) SpoilsOfBattle.Strip(body, hands.Pawn.Position, Map);
            if (!base.TryAcceptCarried(hands)) return false;
            if (firstLaidTick < 0) firstLaidTick = Find.TickManager?.TicksGame ?? 0;
            return true;
        }

        /// <summary>Whether it is time to light it: bodies on it, and it is full, nobody else waits to be laid on it,
        /// or the first has waited long enough.</summary>
        public bool ReadyToLight()
        {
            if (IsLit || !Spawned || BodyCount == 0) return false;
            if (BodyCount >= Capacity) return true;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (firstLaidTick >= 0 && now - firstLaidTick >= PyreTuning.LongestWaitTicks) return true;
            return !AnyBodyAwaits();
        }

        /// <summary>A stranger's body lies on the map that this pyre would take.</summary>
        private bool AnyBodyAwaits()
        {
            Map.Map? map = Map;
            if (map == null) return false;
            IReadOnlyList<Thing> bodies = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse);
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i] is Corpse body && body.Spawned && Accepts(body)) return true;
            }
            return false;
        }

        /// <summary>Sets it alight.</summary>
        public bool Ignite()
        {
            if (IsLit || BodyCount == 0) return false;
            litTick = Find.TickManager?.TicksGame ?? 0;
            return true;
        }

        public override void TickRare()
        {
            base.TickRare();
            if (!IsLit || Destroyed) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now - litTick < PyreTuning.BurnTicks) return;
            BurnOut();
        }

        /// <summary>
        /// One chronicle line a day for the pyres: a second pyre burned the same day adds its dead to the day's line
        /// instead of writing another. After a raid several small pyres burn out within hours, and the chronicle read
        /// "the body of a stranger was burned on a pyre" three times on one day, 24 to 31 times a run (round 6 blind
        /// review, chaotic seeds 99 and 101). A town records the day it burned the raiders' dead, not each fire.
        /// </summary>
        internal static void Chronicle(int burned)
        {
            Storyteller teller = Find.Storyteller;
            int now = Find.TickManager?.TicksGame ?? 0;
            int today = now / GenDate.TicksPerDay;
            IReadOnlyList<ChronicleEntry> lines = teller.Chronicle;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                ChronicleEntry e = lines[i];
                if (e.tick / GenDate.TicksPerDay != today) break;
                string text = e.incidentDefName ?? "";
                if (!text.StartsWith(PyreTuning.ChroniclePrefix, StringComparison.Ordinal)) continue;
                e.incidentDefName = PyreTuning.ChroniclePrefix + Line(CountIn(text) + burned);
                return;
            }
            teller.RecordChronicle(PyreTuning.ChroniclePrefix + Line(burned));
        }

        private static string Line(int burned) => burned == 1
            ? "the body of a stranger was burned on a pyre."
            : "the bodies of " + burned.ToString(CultureInfo.InvariantCulture) + " strangers were burned on a pyre.";

        private static int CountIn(string text)
        {
            const string many = "the bodies of ";
            int at = text.IndexOf(many, StringComparison.Ordinal);
            if (at < 0) return 1;
            int start = at + many.Length, end = text.IndexOf(' ', start);
            return end > start && int.TryParse(text.Substring(start, end - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 1;
        }

        /// <summary>The fire has done its work: the bodies are ash and the pyre is gone.</summary>
        public void BurnOut()
        {
            int burned = BodyCount;
            innerContainer.ClearAndDestroyContents(DestroyMode.Vanish);
            if (burned > 0 && Find.Storyteller != null) Chronicle(burned);
            if (!Destroyed) Destroy(DestroyMode.Vanish);
        }
    }

    /// <summary>
    /// Sends a citizen to light a pyre that is ready (<see cref="Building_Pyre.ReadyToLight"/>). Hauling work, beside
    /// carrying the dead and covering them, since it is the end of the same task.
    /// </summary>
    public sealed class WorkGiver_LightPyre : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool ShouldSkip(Pawn pawn, bool forced = false) => pawn.Map == null;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            IReadOnlyList<Thing> pyres = map.listerThings.ThingsOfDef(PyreDefOf.FuneralPyre);
            for (int i = 0; i < pyres.Count; i++) yield return pyres[i];
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Building_Pyre pyre) || !pyre.ReadyToLight()) return false;
            if (!Reachability.CanReach(pawn, pyre, PathEndMode)) return false;
            return pawn.Map!.reservationManager.CanReserve(pawn, pyre);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            thing is Building_Pyre ? new Job(BurialJobDefOf.LightPyre, thing) : null;
    }

    /// <summary>Walks to a pyre, kindles it a while, and sets it alight.</summary>
    public sealed class JobDriver_LightPyre : JobDriver
    {
        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        private Building_Pyre? Pyre => job.GetTarget(TargetIndex.A).Thing as Building_Pyre;

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);

            Toil go = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            go.FailOn(Gone);
            yield return go;

            Toil kindle = Toils_General.Wait(PyreTuning.LightTicks);
            kindle.FailOn(Gone);
            yield return kindle;

            yield return Toils_General.Do(() => Pyre?.Ignite());
        }

        private bool Gone() => Pyre == null || Pyre.Destroyed || Pyre.IsLit || Pyre.BodyCount == 0;
    }

    /// <summary>Figures for the pyre; SimWorld's own, pinned by tests as behaviour, not as literals.</summary>
    public static class PyreTuning
    {
        /// <summary>An open-air pyre burns for six to eight hours before the bodies are ash: eight.</summary>
        public const int BurnTicks = GenDate.TicksPerHour * 8;

        /// <summary>Kindling a pyre and getting it to take: a quarter of an hour.</summary>
        public const int LightTicks = GenDate.TicksPerHour / 4;

        /// <summary>The longest a pyre waits for more bodies once the first is on it: half a day. The fight's dead are
        /// gathered the same day; nobody keeps a pyre waiting for a raid that has not come.</summary>
        public const int LongestWaitTicks = GenDate.TicksPerDay / 2;

        /// <summary>Chronicle prefix of a pyre's burning, the town's record of it.</summary>
        public const string ChroniclePrefix = "Pyre: ";
    }

    /// <summary>The pyre, bound by defName. Its own class (CLAUDE.md).</summary>
    [DefOf]
    public static class PyreDefOf
    {
        public static ThingDef FuneralPyre = null!;
    }
}
