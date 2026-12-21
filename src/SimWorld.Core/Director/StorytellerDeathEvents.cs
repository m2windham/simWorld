using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// A death reaching the narrator: the letter the player gets, and the adaptation the storyteller pays.
    /// The death-side twin of <see cref="StorytellerPawnEvents"/>, which does the same job for a downing;
    /// its own file for the usual reason (<c>CLAUDE.md</c>), and split from it because the two ask different
    /// questions of the same pawn.
    ///
    /// <para/><b>Adaptation is charged for every death of ours, whatever it was.</b> That is RimWorld's rule,
    /// and it is simpler than the one this port had. <c>Verse.Pawn.Kill</c> raises
    /// <c>Find.Storyteller.Notify_PawnEvent(this, AdaptationEvent.Died)</c> with no <c>DamageInfo</c> at all,
    /// and <c>RimWorld.StoryWatcher_Adaptation.Notify_PawnEvent</c> filters only on who the pawn is
    /// (humanlike, <c>IsColonist</c>, not a prisoner) before charging
    /// <c>adaptDaysLossFromColonistLostByPostPopulation</c>. The one violence test in that method,
    /// <c>dinfo.Value.Def.ExternalViolenceFor(p)</c>, sits on the <c>Downed</c> branch and nowhere else.
    /// Read in two decompiles, of 1.0 (josh-m/RW-Decompile, where the call is inline in <c>Kill</c>) and of
    /// 1.6 (Dyyrlysh/RimworldDecompile, where it moved to <c>DoKillSideEffects</c>), and the same in both.
    ///
    /// <para/>This port used to charge only a death whose <see cref="DamageInfo"/> declared
    /// <see cref="DamageDef.externalViolence"/>, on the argument that a death from age is not a casualty. It
    /// was never recorded as a translation, and it cost more than it bought: most people a raid kills are
    /// not killed by the blow. They are downed, and they bleed out or die of the infected wound later, with
    /// <c>dinfo: null</c>, so a violence gate read them as natural deaths and the storyteller never paid for
    /// them. In the populated runs adaptation rose on the day six people bled out
    /// (<c>docs/perf/storyteller-populated</c>). RimWorld never had that hole because it never asks.
    ///
    /// <para/><b>One charging site.</b> A raid settled abstractly by <c>SettlementRaidResolver</c> kills
    /// through <c>FamilyManager.HandleDeath</c>, which reaches <c>Kill</c> and so reaches here like any other
    /// death. The resolver used to charge its own dead because the violence gate here turned them away; with
    /// the gate gone it does not, so no death is charged twice. The test suite pins that.
    ///
    /// <para/><b>The letter</b> says what happened, which needs <see cref="DamageDef.deathMessage"/>, content
    /// that had shipped since the damage module landed and that nothing read until the core had a letter
    /// stack.
    /// </summary>
    public static class StorytellerDeathEvents
    {
        /// <summary>
        /// Raised from <c>Pawn_HealthTracker.Kill</c> for every death in the port, however it happened.
        /// Returns whether the storyteller's adaptation was charged, which is exactly whether the pawn was one
        /// of ours. A test uses it to tell "not one of ours" from "counted".
        /// </summary>
        public static bool Notify_PawnDied(Pawn pawn, DamageInfo? dinfo, Hediff? culprit)
        {
            if (pawn == null) return false;

            bool ours = StorytellerPawnEvents.IsCivilizationMember(pawn, allowDead: true);

            // A raider held among our people (taken in a raid, kept on our roster) who dies of the wounds they came
            // with is not one of ours: a town that buries an enemy prisoner does not count it among its own dead
            // (backlog 101/103). Before this the year's worst day read "3 people died in a single day" while the raid
            // account beside it said "We lost nobody". Their death still goes in the chronicle, as what it is.
            if (ours && IsEnemyHeld(pawn))
            {
                ours = false;
                Find.Storyteller.RecordChronicle("Captive died: " + pawn.Label + " of " + pawn.Faction!.name + " died in our keeping.");
            }

            SendDeathLetter(pawn, dinfo, culprit);

            // The ledger takes every death of ours, whatever killed them, and takes it here because this is
            // the only place every death in the port passes through. Starvation and disease are exactly the
            // two causes that had no sink at all before (see DeathLedger and DeathCauseClassifier). Counted
            // once per body, because Pawn_HealthTracker.Kill returns early for a pawn already dead.
            if (ours)
            {
                Find.Storyteller.deaths.Record(pawn.health.CauseOfDeath);
                Find.Storyteller.deaths.RecordDiedOf(culprit?.def?.defName);

                // Second axis: not what they died of, but what killed them. An on-map violent death answers
                // this from its instigator; a raid or pack resolved abstractly has no instigator to read at
                // all, so the worker that resolved it attributes its own toll from the outcome it already
                // computes instead (see IncidentWorker_ManhunterPack). A disease death, and a wound that kills
                // later — bleeding out, or the infection it turned into — sit between the two: they reach here
                // through this exact funnel, but dinfo is null (nothing struck the pawn just now), so there is
                // no instigator to ask. SourceOf's second argument is that case's answer: the culprit hediff's
                // own provenance, stamped by the incident that caused it or carried down the wound chain from
                // the blow (Health.WoundProvenance).
                Find.Storyteller.deaths.RecordAttributed(SourceOf(dinfo, culprit));
            }

            // And the settlement mourns them. Here rather than in PawnDiedThoughtsUtility because that one
            // answers "who saw this", which an abstractly-resolved death has no answer to — no DamageInfo,
            // no map, no spawned witnesses. Being told is not being there, and a settlement that loses
            // people while nobody is watching has to be able to feel it. See Thoughts.BereavementUtility.
            if (ours) SimWorld.Thoughts.BereavementUtility.Notify_CitizenDied(pawn);

            // And the chronicle records it, once, whatever killed them — the history the god view reads. Before
            // this only FamilyManager.HandleDeath (old age, a raid resolved off the map) wrote a death line, so a
            // citizen who bled out, burned or starved on the map left a letter and no history. RecordDeath is
            // keyed on the dead citizen's id, so HandleDeath's own call afterwards does not count them twice.
            if (ours)
            {
                Find.Storyteller.RecordDeath(pawn, pawn.health.CauseOfDeath, DeathDetail(dinfo, culprit));
                // And why, in a sentence, while the blow, the wound and whoever struck it are still here to
                // read: once this returns, nothing keeps them (DeathReason).
                ChronicleEntry? entry = DeathEntryFor(pawn.thingIDNumber);
                if (entry != null && entry.reason == null) entry.reason = DeathReason.Describe(pawn, dinfo, culprit);

                // Lane L4: the dead are remembered by name for the children named after them, and the death of
                // somebody the town is built around is a moment of its own.
                Find.FamilyManager.RememberDead(pawn);
                NoteNotableDeath(pawn, entry);
            }

            if (!ours) return false;

            // RimWorld's AdaptationEvent.Died: every colonist death, with no question asked about the cause
            // (see the class doc for where that rule is read). A citizen who bleeds out a day after a raid, or
            // dies of the infected wound, is charged here exactly as one shot dead on the spot is.
            // Charged against the population the death leaves (RimWorld: Population - 1, the dead colonist
            // still being counted at that point). Here the pawn is already dead, so the living count is it.
            Find.Storyteller.adaptation.Notify_ColonistDied(pawn, StorytellerPawnEvents.LivingMemberCount());
            return true;
        }

        /// <summary>The chronicle's death entry for this thing id, from the newest end: it was written moments
        /// ago, and only the day's-toll line can have been added after it.</summary>
        private static ChronicleEntry? DeathEntryFor(int thingId)
        {
            IReadOnlyList<ChronicleEntry> chronicle = Find.Storyteller.Chronicle;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                ChronicleEntry e = chronicle[i];
                if (e.deathCause != null && e.involvedThingIds != null && e.involvedThingIds.Contains(thingId)) return e;
            }
            return null;
        }

        /// <summary>
        /// What killed them, as opposed to what they died of: the <c>defName</c> of the incident that put the
        /// killer — or the condition, or the wound — in the world, or null when nobody is to blame in that
        /// sense: a death by age or hunger, or a killer, illness or wound that was always here.
        ///
        /// <para/>Attribution is by <i>provenance</i> rather than by timing. An ambient "what was happening at
        /// the time" window would have been cheaper and would have been wrong: a citizen who starves while a
        /// threat is on the map did not die of the threat. Asking the corpse's killer where it came from
        /// cannot make that mistake, and neither can asking the hediff that finished them the same question.
        /// It also cuts the other way, and that is the case that was missed: a citizen downed in a raid who
        /// bleeds out the next day died long after the threat left, and was still killed by it.
        ///
        /// <para/><b>The instigator is asked first, and the hediff when there is no instigator to ask.</b>
        /// A death on the spot carries a <see cref="DamageInfo"/>, so its instigator's own
        /// <see cref="Pawns.Pawn.spawnedByIncident"/> answers it; the culprit there is the wound that blow just
        /// made, stamped from that same instigator, so the two cannot disagree. A disease death, a bleed-out and
        /// an infected wound carry no <see cref="DamageInfo"/> at all — <see cref="Pawn_HealthTracker.Kill"/> was
        /// called with <c>dinfo: null</c> — so they fall through to <paramref name="culprit"/>'s own
        /// <see cref="Hediff.sourceIncident"/>: the incident that started the illness, or, for blood loss and
        /// infection, the one behind the wound that caused them (<see cref="Health.WoundProvenance"/>). Either
        /// source, once read, is exactly what <see cref="DeathLedger.RecordAttributed"/> is handed.
        /// </summary>
        internal static string? SourceOf(DamageInfo? dinfo, Hediff? culprit) =>
            (dinfo?.Instigator is Pawn killer ? killer.spawnedByIncident : null) ?? culprit?.sourceIncident;

        /// <summary>
        /// One letter per death of somebody the player has a stake in
        /// (<see cref="PawnUtility.ShouldSendNotificationAbout"/>: their own people and the prisoners they
        /// hold). RimWorld's <c>Pawn_HealthTracker.NotifyPlayerOfKilled</c> composes the same three-way
        /// message and in the same order of preference — the damage's own
        /// <see cref="DamageDef.deathMessage"/> first, then the hediff that finished them, then a bare
        /// statement of the fact.
        /// </summary>
        /// <summary>
        /// What a death letter adds when the dead were a child: their age, as any notice of a child's death gives
        /// it, because "Eastwick has been beaten to death" reads the same for a raider-hardened elder and a
        /// four-year-old and the two are not the same news. A baby who starved with nobody left on their feet to
        /// feed them says so: a baby cannot feed itself, and without that sentence a town's last infants dying
        /// beside a full granary reads as the simulation losing the food rather than as the tragedy it is.
        /// Adults get their own sentence from <see cref="Eulogy.Of"/> in <see cref="DeathLetterText"/>.
        /// </summary>
        internal static string ChildNote(Pawn pawn, Hediff? culprit)
        {
            if (pawn.ageTracker == null || !pawn.RaceProps.Humanlike) return "";
            if (pawn.ageTracker.AgeBiologicalYears >= Eulogy.ChildUntilYears) return "";
            // Lane L4: the child's sentence is the eulogy's ("Pip was 6 years old, the child of Ines and Holt.").
            return " " + Eulogy.Of(pawn) + StarvedBabyNote(pawn, culprit);
        }

        private static bool AnyoneToFeed(Pawn baby)
        {
            Map.Map? map = baby.Map;
            if (map == null) return false;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (ReferenceEquals(p, baby) || p.Dead || p.Downed || !p.RaceProps.Humanlike) continue;
                if (p.Faction != baby.Faction) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Whether <paramref name="pawn"/> belongs to a people at enmity with the player's own, whatever roster it
        /// stands on. Read from the dead pawn's own faction, which a death leaves in place.
        /// </summary>
        internal static bool IsEnemyHeld(Pawn pawn)
        {
            Faction? theirs = pawn.Faction;
            Faction? player = Find.FactionManager?.OfPlayer;
            return theirs != null && player != null && !theirs.def.isPlayer && theirs.HostileTo(player);
        }

        private static void SendDeathLetter(Pawn pawn, DamageInfo? dinfo, Hediff? culprit)
        {
            if (!PawnUtility.ShouldSendNotificationAbout(pawn)) return;
            // RimWorld letters an animal's death only when the player has a stake in that one animal — it was
            // bonded, or the player named it. This port has neither bonds nor player naming yet (every animal
            // carries a generated name like "muffalo3", which is a tag, not a name anyone gave it), so no
            // animal's death is a letter. Recalled, not read: RimWorld's exact test in
            // Pawn_HealthTracker.NotifyPlayerOfKilled.
            if (!pawn.RaceProps.Humanlike) return;

            string text = DeathLetterText(pawn, dinfo, culprit);

            // Three or more dead of one occasion in a day are one casualty list, not twenty letters
            // (DeathCasualtyList). The first two still come as letters of their own, the moment they happen.
            string? source = SourceOf(dinfo, culprit);
            if (source != null && DeathCasualtyList.TakeIntoList(pawn, source, Eulogy.OccasionPhrase(source, pawn, dinfo?.Instigator as Pawn)))
                return;

            Letters.Letter letter = Find.LetterStack.ReceiveLetter(
                "Death: " + pawn.Label,
                text,
                DeathLetterDefOf.Death,
                new List<string> { pawn.GetUniqueLoadID() });
            // Read before the corpse is made: Kill notifies the narrator while the body is still where it fell.
            letter.location = Letters.EventLocation.Of(pawn);
        }

        /// <summary>The short tag a death line carries: the wound, or the blow where the wound is only how that blow
        /// shows on skin or bone. A crush lands on skin as a cut (the damage's <c>hediffSkin</c>), so a baby killed
        /// in an earthquake was chronicled "(cut)" beside a letter that said "crushed" (round 4 review, hands-off
        /// seed 101, day 78).</summary>
        internal static string DeathDetail(DamageInfo? dinfo, Hediff? culprit)
        {
            if (dinfo?.Def != null && !string.IsNullOrEmpty(dinfo.Def.label) && culprit?.def != null
                && culprit.def != dinfo.Def.hediff
                && (culprit.def == dinfo.Def.hediffSkin || culprit.def == dinfo.Def.hediffSolid))
            {
                return dinfo.Def.label!;
            }
            return culprit?.Label ?? dinfo?.Def.label ?? "";
        }

        /// <summary>
        /// The whole death letter: what killed them, the occasion behind it, and who they were (lane L4). The
        /// first sentence is the one this letter always had, less the severity tag a hediff's own label carries
        /// ("blood loss (extreme)" is a reading on a gauge, not a cause of death).
        /// </summary>
        internal static string DeathLetterText(Pawn pawn, DamageInfo? dinfo, Hediff? culprit)
        {
            string text;
            if (dinfo != null && dinfo.Def == RoofCollapseDefOf.Crush && RoofCollapseCause.Describe() is string why)
            {
                // The damage's own message says how, not why; under a collapse the cause is known.
                text = pawn.Label + " was crushed to death when " + why + ".";
            }
            else if (dinfo != null && !string.IsNullOrEmpty(dinfo.Def.deathMessage))
            {
                text = PawnUtility.FormatWithPawn(dinfo.Def.deathMessage, pawn);
            }
            else if (culprit != null)
            {
                text = pawn.Label + " has died of " + (culprit.def?.label ?? culprit.Label) + ".";
            }
            else
            {
                // No wound and no illness: the cause the killing site declared, where it said one. "Cecily has died."
                // was a mother lost in childbirth (round 4 review, hands-off seed 101, day 105), and an old life's end
                // read the same.
                text = pawn.health.CauseOfDeath switch
                {
                    Pawns.DeathCause.Childbirth => pawn.Label + " died in childbirth.",
                    Pawns.DeathCause.Age => pawn.Label + " has died of old age.",
                    // Killed off the map, where no blow is read: the strike, the raid or the battle the killing
                    // site named. Round 6 review, militarist seed 101, day 61: "Gareth has died." was a fighter
                    // lost burning an enemy camp, and the letter beside it said so only in a count.
                    _ when DeathReason.Occasion is string during => pawn.Label + " was killed " + during + ".",
                    _ => pawn.Label + " has died.",
                };
            }

            string provenance = Eulogy.ProvenanceSentence(pawn, dinfo, culprit);
            if (provenance.Length > 0) text += " " + provenance;
            string child = ChildNote(pawn, culprit);
            text += child.Length > 0 ? child : " " + Eulogy.Of(pawn);
            return text;
        }

        /// <summary>A baby who starved with nobody left on their feet to feed them says so: a baby cannot feed
        /// itself, and without the sentence a town's last infants dying beside a full granary reads as the
        /// simulation losing the food rather than as the tragedy it is.</summary>
        private static string StarvedBabyNote(Pawn pawn, Hediff? culprit)
        {
            bool baby = pawn.health?.LifeStageForcesDowned ?? false;
            return baby && culprit?.def == HediffDefOf.Malnutrition && !AnyoneToFeed(pawn)
                ? " No one was left on their feet to feed them."
                : "";
        }

        /// <summary>
        /// A death the town is built around (lane L4, stories blueprint E, "notable death"): an office holder's
        /// death is a moment, and when the last of the band that founded the town dies, the chronicle says so
        /// once. Both are bounded: one person holds a seat at a time, and there is one last founder.
        /// </summary>
        private static void NoteNotableDeath(Pawn pawn, ChronicleEntry? entry)
        {
            if (entry != null && Offices.OfficeManager.OfficeOf(pawn) != null) Find.Storyteller.moments.MarkNotable(entry);

            ArcWatch arc = Find.Storyteller.moments.Arc;
            if (!arc.IsFounder(pawn.thingIDNumber)) return;
            Dictionary<int, Pawn> living = Eulogy.LivingKin(pawn);
            if (arc.FoundersLiving(id => living.ContainsKey(id)) > 0) return;
            int years = pawn.ageTracker?.AgeBiologicalYears ?? 0;
            Find.Storyteller.RecordChronicle(MomentCurator.LastFounderCategory + ": " + pawn.Label + ", " +
                years.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                ", the last of the band who walked here on day 1, is gone.");
        }
    }
}
