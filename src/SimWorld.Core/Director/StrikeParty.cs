using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.World;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Director
{
    /// <summary>How a war party's strike went. <see cref="Pending"/> until it reaches the camp.</summary>
    public enum StrikeResult
    {
        /// <summary>Still marching out.</summary>
        Pending,

        /// <summary>The party carried the fight and burned the camp.</summary>
        CampBurned,

        /// <summary>The party was beaten off. The camp may still have broken up, if it was bled small enough.</summary>
        BeatenOff,

        /// <summary>The camp was gone when the party got there: abandoned, or broken up by other losses.</summary>
        CampGone,

        /// <summary>The band was no longer hostile when the party got there (peace was made), so it did not fight.</summary>
        StoodDown,

        /// <summary>Nobody of the party was left alive to fight by the time it arrived.</summary>
        NoneArrived,
    }

    /// <summary>
    /// A war party on the march from one of the player's towns to a raiders' camp and back (<see cref="PunitiveStrike"/>).
    ///
    /// <para/><b>Why a <see cref="WorldObject"/>.</b> The same reason <see cref="Economy.TraderCaravan"/> gives: a
    /// tile, a faction, and a save, because <see cref="World.World.worldObjects"/> is deep-saved polymorphically. It
    /// is also what a caravan is in RimWorld. Its marchers are not held here: they stay on their town's roster,
    /// suspended (<see cref="Pawn.Suspended"/>), so the town keeps counting them and saves them as its own; this
    /// holds references to them.
    ///
    /// <para/><b>It ticks, which a trader caravan does not, and it is placed at the front of the list for that.</b>
    /// Arrival can take the camp out of the world (<see cref="WarBand.Abandon"/>) from inside
    /// <see cref="World.World.WorldTick"/>, and removing an object behind the one ticking is harmless while removing
    /// one before it would skip the next object's tick. <see cref="PunitiveStrike.Launch"/> inserts at index zero, and
    /// a party that has come home never removes itself: it lingers inert (<see cref="Finished"/>) until the next
    /// launch sweeps it (<see cref="PunitiveStrike.PruneFinished"/>).
    /// </summary>
    public sealed class StrikeParty : WorldObject
    {
        /// <summary>How often a party on the march checks that its town still stands.</summary>
        private const int HomeCheckIntervalTicks = 250;

        private int fromTile = -1;
        private string fromName = "";
        private int campTile = -1;
        private string campName = "";
        private Faction? band;
        private List<Pawn> members = new List<Pawn>();
        private int sent;
        private int departTick;
        private int arriveTick;
        private int returnTick;
        private float provisioned = 1f;
        private bool arrived;
        private bool finished;
        private StrikeResult result = StrikeResult.Pending;
        private int ourDead;
        private int theirDead;
        private int wounded;
        private bool campBroken;

        /// <summary>Their fighters were out against us when the camp burned (<see cref="RaidForewarning.WarPartyOut"/>),
        /// so the letter does not promise that no raid comes (backlog 129).</summary>
        private bool theirPartyOut;

        /// <summary>The "Avenged" sentence the strike earned, told in its letter home; empty when it settled nothing.</summary>
        private string avengedLine = "";

        /// <summary>What the party took from the camp it burned (<see cref="Plunder"/>), carried home and put in the town's
        /// stores when it gets there. Kept as two lists so a save holds it.</summary>
        private List<ThingDef> spoilDefs = new List<ThingDef>();
        private List<int> spoilCounts = new List<int>();

        /// <summary>Who of ours fell in the fight, for the blood ledger. Not saved: it is read in the same tick.</summary>
        private readonly List<string> ourDeadNames = new List<string>();
        private bool homeLost;

        /// <summary>For Scribe's deep-load construction.</summary>
        public StrikeParty()
        {
        }

        internal StrikeParty(WorldObjectDef def, Faction ours, CoreSettlement town, CoreSettlement camp, List<Pawn> members,
            int departTick, int arriveTick, int returnTick, float provisioned)
            : base(def, town.tile, ours)
        {
            fromTile = town.tile;
            fromName = town.name;
            campTile = camp.tile;
            campName = camp.name;
            band = camp.faction;
            this.members = new List<Pawn>(members);
            sent = members.Count;
            this.departTick = departTick;
            this.arriveTick = arriveTick;
            this.returnTick = returnTick;
            this.provisioned = provisioned;
        }

        /// <summary>The tile of the town the party set out from (or the one it fell back to, if that town is gone).</summary>
        public int FromTile => fromTile;

        public string FromName => fromName;

        public int CampTile => campTile;

        public string CampName => campName;

        /// <summary>Whose camp it was sent against.</summary>
        public Faction? Band => band;

        /// <summary>How many marched out.</summary>
        public int Sent => sent;

        /// <summary>The marchers still alive, in the order they mustered.</summary>
        public IReadOnlyList<Pawn> Living => members.Where(p => p != null && !p.Dead).ToList();

        public int DepartTick => departTick;

        public int ArriveTick => arriveTick;

        public int ReturnTick => returnTick;

        /// <summary>The share of the round trip's food the party carried, 0 to 1.</summary>
        public float Provisioned => provisioned;

        /// <summary>True once the party has reached the camp, fought or not.</summary>
        public bool Arrived => arrived;

        /// <summary>True once the survivors are home. A finished party is inert and only waits to be swept.</summary>
        public bool Finished => finished;

        public StrikeResult Result => result;

        public int OurDead => ourDead;

        /// <summary>The spoil the party is carrying home, or brought home (<see cref="Plunder"/>).</summary>
        public IReadOnlyList<(ThingDef Def, int Count)> Spoil =>
            spoilDefs.Zip(spoilCounts, (d, c) => (d, c)).ToList();

        public int TheirDead => theirDead;

        public int Wounded => wounded;

        /// <summary>True when the camp was taken out of the world by this strike.</summary>
        public bool CampBroken => campBroken;

        public override void Tick(CoreWorld world)
        {
            if (finished) return;
            int now = Find.TickManager.TicksGame;
            if (now % HomeCheckIntervalTicks == 0 && HomeTown(world) == null) FallBack(world);
            if (!arrived && now >= arriveTick) Arrive(world);
            if (arrived && now >= returnTick) ComeHome(world);
        }

        // ---- arrival ----

        private void Arrive(CoreWorld world)
        {
            arrived = true;
            tile = campTile;
            List<Pawn> living = members.Where(p => p != null && !p.Dead).ToList();
            Faction? ours = faction;
            CoreSettlement? camp = CampNow(world);

            if (living.Count == 0)
            {
                result = StrikeResult.NoneArrived;
                return;
            }
            if (camp == null)
            {
                result = StrikeResult.CampGone;
                return;
            }
            if (ours == null || !PunitiveStrike.IsEnemyCamp(camp, ours))
            {
                result = StrikeResult.StoodDown;
                return;
            }

            Fight(world, camp, ours, living);
        }

        private void Fight(CoreWorld world, CoreSettlement camp, Faction ours, List<Pawn> living)
        {
            // Its own stream, seeded from the strike's own facts: the fight is the same however the rest of the world
            // drew in between, and it does not move the ambient stream anything else reads.
            var rand = new RandomStream(MurmurHash.Combine(fromTile, campTile, departTick));

            float ourStrength = PunitiveStrike.PartyStrength(living, provisioned);
            int defenders = PunitiveStrike.FightingMenAt(camp);
            float theirStrength = PunitiveStrike.CampStrength(camp);
            bool won = rand.Chance(PunitiveStrike.WinChance(ourStrength, theirStrength));

            int ourLosses = PunitiveStrike.Casualties(theirStrength, loser: !won,
                cap: won ? living.Count : PunitiveStrike.BeatenColumnCap(living.Count), rand: rand);
            int theirLosses = PunitiveStrike.Casualties(ourStrength, loser: won, cap: defenders, rand: rand);

            Faction theirs = camp.faction!;
            int campPeople = camp.TotalPopulation;
            ourDead = KillOurs(world, living, ourLosses, rand);
            theirDead = WarBand.TakeLosses(camp, theirLosses);

            // A band struck is not made friendlier. A truce it was paid for is broken by the strike itself; a people
            // that is not a permanent enemy (whose goodwill sits at the floor and does not move) loses goodwill.
            BreakTruce(ours, theirs);
            theirs.TryAffectGoodwillWith(ours, PunitiveStrike.GoodwillImpact, canSendMessage: false,
                canSendHostilityLetter: false, reason: "struck their camp");

            result = won ? StrikeResult.CampBurned : StrikeResult.BeatenOff;
            theirPartyOut = won && RaidForewarning.WarPartyOut(theirs);
            if (won || camp.TotalPopulation < WarBand.MinViableBand) campBroken = WarBand.Abandon(camp);

            List<Pawn> survivors = living.Where(p => !p.Dead).ToList();
            wounded = WoundSurvivors(survivors, Math.Min(survivors.Count, ourDead * PunitiveStrike.WoundedPerDeath), rand);

            if (won)
            {
                // Its own stream again, so what the camp held moves nothing else the fight drew.
                var spoilRand = new RandomStream(MurmurHash.Combine(MurmurHash.Combine(fromTile, campTile, departTick), SpoilSalt));
                foreach ((ThingDef def, int count) in Plunder.Take(theirs.def, campPeople, survivors.Count, spoilRand))
                {
                    spoilDefs.Add(def);
                    spoilCounts.Add(count);
                }
            }

            Find.Storyteller?.RecordChronicle(ChronicleLine(theirs));

            // The blood between us (BloodLedger, lane L3): their dead and ours, and a burned camp pays back what they owe.
            Factions.BloodLedger? blood = Find.Storyteller?.raidAftermath.Blood;
            if (blood != null)
            {
                int now = Find.TickManager.TicksGame;
                bool owed = blood.Owed(theirs) > 0;
                blood.CreditTheirDead(theirs, theirDead);
                blood.CreditOurDead(theirs, ourDead, ourDeadNames, now);
                if (won && owed)
                    avengedLine = blood.Avenge(theirs, "the burning of their camp at " + campName, now) ?? "";
            }
        }

        private int KillOurs(CoreWorld world, List<Pawn> living, int count, RandomStream rand)
        {
            if (count <= 0) return 0;
            CoreSettlement? home = HomeTown(world);
            var byId = new Dictionary<int, Pawn>();
            if (home != null)
            {
                IReadOnlyList<Pawn> roster = home.Citizens;
                for (int i = 0; i < roster.Count; i++)
                {
                    if (roster[i] != null && !roster[i].Dead) byId[roster[i].thingIDNumber] = roster[i];
                }
            }

            var candidates = new List<Pawn>(living);
            int killed = 0;
            using (DeathReason.During("in the strike on " + campName))
            {
                while (killed < count && candidates.Count > 0)
                {
                    int index = rand.Range(0, candidates.Count);
                    Pawn victim = candidates[index];
                    candidates.RemoveAt(index);
                    if (victim.Dead) continue;
                    victim.Suspended = false;
                    ourDeadNames.Add(victim.Label);
                    Find.FamilyManager.HandleDeath(victim, DeathCause.Injury, byId);
                    killed++;
                }
            }
            home?.SyncCitizenSpawns();
            return killed;
        }

        /// <summary>
        /// Gives <paramref name="count"/> survivors a cut to the body, dressed in the field (so it does not bleed on the
        /// way home), from the health system's own damage and tend: the wound heals, or festers, as any other does.
        /// </summary>
        private static int WoundSurvivors(List<Pawn> survivors, int count, RandomStream rand)
        {
            var candidates = new List<Pawn>(survivors);
            int done = 0;
            while (done < count && candidates.Count > 0)
            {
                int index = rand.Range(0, candidates.Count);
                Pawn p = candidates[index];
                candidates.RemoveAt(index);
                BodyPartRecord? torso = p.RaceProps.body?.corePart;
                if (torso == null) continue;
                var cut = new DamageInfo(DamageDefOf.Cut, rand.Range(PunitiveStrike.WoundDamage), hitPart: torso);
                // The damage worker reads the ambient stream (armour rolls); it reads the strike's own here, as the
                // earthquake shields its roof hits, so a fight far away moves nothing the town draws next.
                DamageResult hit;
                Rand.PushState(rand.Int);
                try
                {
                    hit = DamageDefOf.Cut.Worker.Apply(cut, p);
                }
                finally
                {
                    Rand.PopState();
                }
                // Turned by armour, or (never at these amounts, but the health system decides) worse than a cut.
                if (p.Dead || hit.totalDamageDealt <= 0f) continue;
                TendUtility.DoTend(p, PunitiveStrike.FieldDressingQuality);
                done++;
            }
            return done;
        }

        private static void BreakTruce(Faction ours, Faction theirs)
        {
            FactionRelation? mine = ours.RelationWith(theirs, allowNull: true);
            FactionRelation? yours = theirs.RelationWith(ours, allowNull: true);
            if (mine != null) mine.truceUntilTick = -1;
            if (yours != null) yours.truceUntilTick = -1;
        }

        // ---- return ----

        private void ComeHome(CoreWorld world)
        {
            finished = true;
            tile = fromTile;
            CoreSettlement? home = HomeTown(world);
            if (home == null)
            {
                FallBack(world);
                home = HomeTown(world);
            }

            List<Pawn> survivors = members.Where(p => p != null && !p.Dead).ToList();
            for (int i = 0; i < survivors.Count; i++) survivors[i].Suspended = false;
            // The spoil goes into the town's stores, as a caravan's goods do (Economy.MetalImport); with nobody left
            // to carry it, it stays where it fell.
            if (home != null && survivors.Count > 0)
            {
                for (int i = 0; i < spoilDefs.Count && i < spoilCounts.Count; i++) home.AddStore(spoilDefs[i], spoilCounts[i]);
            }
            else
            {
                spoilDefs.Clear();
                spoilCounts.Clear();
            }
            // Placed where every arriving citizen is placed, the town's own ground (Settlement.SyncCitizenSpawns),
            // when the town has an interior and they are Full; otherwise simply home on its roster.
            home?.SyncCitizenSpawns();

            SendLetter(survivors.Count);
        }

        /// <summary>The town fell or changed hands while the party was away: it falls back on our nearest other town,
        /// or, with none left, disperses.</summary>
        private void FallBack(CoreWorld world)
        {
            if (homeLost) return;
            Faction? ours = faction;
            CoreSettlement? refuge = null;
            float best = float.MaxValue;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (ours == null || !ReferenceEquals(s.faction, ours)) continue;
                float d = world.grid != null ? world.grid.ApproxDistanceInTiles(fromTile, s.tile) : 0f;
                if (refuge == null || d < best)
                {
                    refuge = s;
                    best = d;
                }
            }

            if (refuge == null)
            {
                homeLost = true;
                Find.Storyteller?.RecordChronicle("Strike: the war party from " + fromName
                    + " came back to find no town of ours standing, and scattered.");
                for (int i = 0; i < members.Count; i++)
                {
                    if (members[i] != null) members[i].Suspended = false;
                }
                members.Clear();
                finished = true;
                return;
            }

            for (int i = 0; i < members.Count; i++)
            {
                Pawn p = members[i];
                if (p != null && !p.Dead && !refuge.Citizens.Contains(p)) refuge.AddCitizen(p, SimWorld.World.Arrival.CameHome);
            }
            fromTile = refuge.tile;
            fromName = refuge.name;
        }

        private CoreSettlement? HomeTown(CoreWorld world)
        {
            foreach (CoreSettlement s in world.Settlements)
            {
                if (s.tile == fromTile && faction != null && ReferenceEquals(s.faction, faction)) return s;
            }
            return null;
        }

        private CoreSettlement? CampNow(CoreWorld world)
        {
            foreach (CoreSettlement s in world.Settlements)
            {
                if (s.tile == campTile && band != null && ReferenceEquals(s.faction, band) && s.TotalPopulation > 0) return s;
            }
            return null;
        }

        // ---- narration ----

        private string BandName => band?.name ?? "the band";

        private string ChronicleLine(Faction theirs)
        {
            string head = result == StrikeResult.CampBurned
                ? Count(sent) + " from " + fromName + " fell on " + theirs.name + "'s camp at " + campName + " and burned it"
                : Count(sent) + " from " + fromName + " struck " + theirs.name + "'s camp at " + campName + " and were beaten off";
            if (result == StrikeResult.BeatenOff && campBroken) head += ", but the band, bled too small, abandoned it";
            return "Strike: " + head + "; " + PunitiveStrike.Num(ourDead) + " of ours dead, "
                + PunitiveStrike.Num(theirDead) + " of theirs.";
        }

        private void SendLetter(int survivors)
        {
            LetterStack? letters = Find.LetterStack;
            if (letters == null) return;
            string home = fromName;
            string back = survivors == 0
                ? "None of them came home."
                : Count(survivors) + " came home to " + home + (wounded > 0 ? ", " + PunitiveStrike.Num(wounded) + " of them wounded." : ".");

            switch (result)
            {
                case StrikeResult.CampBurned:
                    letters.ReceiveLetter("Camp burned: " + campName,
                        "The war party of " + Count(sent) + " from " + home + " fell on " + BandName + "'s camp at " + campName
                        + " and burned it. " + RaidForewarning.NoMoreRaidsLine("The band has scattered", theirPartyOut) + " "
                        + Losses() + " " + back + SpoilLine() + (avengedLine.Length > 0 ? " " + avengedLine : ""),
                        LetterDefOf.PositiveEvent);
                    break;
                case StrikeResult.BeatenOff:
                    letters.ReceiveLetter("Strike beaten off: " + campName,
                        "The war party of " + Count(sent) + " from " + home + " struck " + BandName + "'s camp at " + campName
                        + " and was beaten off. " + Losses()
                        + (campBroken ? " The band, bled too small to hold it, has abandoned the camp all the same." : "")
                        + " " + back,
                        LetterDefOf.NegativeEvent);
                    break;
                case StrikeResult.CampGone:
                    letters.ReceiveLetter("Camp found empty: " + campName,
                        "The war party from " + home + " reached " + campName + " and found the camp gone. " + back,
                        LetterDefOf.NeutralEvent);
                    break;
                case StrikeResult.StoodDown:
                    letters.ReceiveLetter("Strike called off: " + campName,
                        "The war party from " + home + " reached " + campName + " to find " + BandName
                        + " no longer our enemies, and turned for home without a fight. " + back,
                        LetterDefOf.NeutralEvent);
                    break;
                default:
                    letters.ReceiveLetter("War party lost: " + campName,
                        "The war party from " + home + " never reached " + campName + ". " + back,
                        LetterDefOf.NegativeEvent);
                    break;
            }
        }

        private string SpoilLine()
        {
            string what = Plunder.Describe(Spoil);
            return what.Length == 0 ? "" : " They carried home " + what + " from the camp.";
        }

        /// <summary>Mixed into the strike's seed for the spoil's own stream.</summary>
        private const int SpoilSalt = 0x5370_6f69;

        private string Losses() =>
            "We lost " + PunitiveStrike.Num(ourDead) + (ourDead == 1 ? " man" : " men") + "; they lost "
            + PunitiveStrike.Num(theirDead) + ".";

        private static string Count(int n) => PunitiveStrike.Num(n) + (n == 1 ? " fighter" : " fighters");

        // ---- Scribe ----

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref fromTile, "fromTile", -1);
            Scribe_Values.Look(ref fromName, "fromName", "");
            Scribe_Values.Look(ref campTile, "campTile", -1);
            Scribe_Values.Look(ref campName, "campName", "");
            Scribe_References.Look(ref band, "band");

            // References, not deep: the marchers are their town's citizens and the town saves them. Only the living
            // are written, because a marcher who died is dropped from the roster and saved nowhere to point at.
            // The same shape Settlement uses for its spawned citizens: null outside saving, filled on cross-ref.
            List<Pawn>? list = Scribe.mode == LoadSaveMode.Saving ? members.Where(p => p != null && !p.Dead).ToList() : null;
            Scribe_Collections.Look(ref list, "members", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs && list != null)
            {
                members = list.Where(p => p != null).ToList();
            }

            Scribe_Values.Look(ref sent, "sent", 0);
            Scribe_Values.Look(ref departTick, "departTick", 0);
            Scribe_Values.Look(ref arriveTick, "arriveTick", 0);
            Scribe_Values.Look(ref returnTick, "returnTick", 0);
            Scribe_Values.Look(ref provisioned, "provisioned", 1f);
            Scribe_Values.Look(ref arrived, "arrived", false);
            Scribe_Values.Look(ref finished, "finished", false);
            Scribe_Values.Look(ref result, "result", StrikeResult.Pending);
            Scribe_Values.Look(ref ourDead, "ourDead", 0);
            Scribe_Values.Look(ref theirDead, "theirDead", 0);
            Scribe_Values.Look(ref wounded, "wounded", 0);
            Scribe_Values.Look(ref campBroken, "campBroken", false);
            Scribe_Values.Look(ref theirPartyOut, "theirPartyOut", false);
            Scribe_Values.Look(ref homeLost, "homeLost", false);
            Scribe_Values.Look(ref avengedLine, "avengedLine", "");
            List<ThingDef>? defs = spoilDefs;
            Scribe_Collections.Look(ref defs, "spoilDefs", LookMode.Def);
            spoilDefs = defs ?? new List<ThingDef>();
            List<int>? counts = spoilCounts;
            Scribe_Collections.Look(ref counts, "spoilCounts", LookMode.Value);
            spoilCounts = counts ?? new List<int>();
            while (spoilDefs.Count > spoilCounts.Count) spoilDefs.RemoveAt(spoilDefs.Count - 1);
            while (spoilCounts.Count > spoilDefs.Count) spoilCounts.RemoveAt(spoilCounts.Count - 1);
        }
    }
}
