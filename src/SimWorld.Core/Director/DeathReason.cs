using System;
using System.Globalization;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Pawns;

namespace SimWorld.Director
{
    /// <summary>
    /// Why somebody died, as one plain sentence a player can read: who or what killed them, what finally
    /// finished them, and — where the simulation knows it — the event that set it in motion.
    ///
    /// <para/><b>Why this exists.</b> The chronicle already said <i>that</i> someone died and the death
    /// ledger counted <i>what of</i> (<see cref="DeathCause"/>), but the two halves never met in one place a
    /// player could read. "Death: Ash (blood loss)" is true and tells nobody that Ash was shot by a raider two
    /// days ago and bled out in a bed nobody tended. The pieces were all here at the moment of death —
    /// <see cref="DamageInfo.Instigator"/>, the culprit hediff, the incident stamped on the killer or the wound
    /// (<see cref="StorytellerDeathEvents.SourceOf"/>) — and were thrown away once the ledger had counted them.
    /// This composes them, once, at the death, and <see cref="StorytellerDeathEvents"/> keeps the sentence on
    /// the chronicle entry (<see cref="ChronicleEntry.reason"/>) where the god view reads it
    /// (<c>ChronicleLine.Reason</c>).
    ///
    /// <para/><b>An abstractly-settled raid has no blow to read.</b> <see cref="SettlementRaidResolver"/> kills
    /// with no <see cref="DamageInfo"/> and no hediff, so the resolver opens a <see cref="During"/> scope that
    /// names the raid, and a death inside it says so rather than "died of their injuries".
    ///
    /// <para/>Wording is SimWorld's own. Deterministic: no random draw, no clock.
    /// </summary>
    public static class DeathReason
    {
        [ThreadStatic] private static string? occasion;

        /// <summary>Restores what was set before it, so scopes nest (the outermost occasion wins).</summary>
        public readonly struct Scope : IDisposable
        {
            private readonly string? saved;

            internal Scope(string? saved)
            {
                this.saved = saved;
            }

            public void Dispose() => occasion = saved;
        }

        /// <summary>
        /// Every death inside this scope with no blow and no wound of its own to read happened
        /// <paramref name="phrase"/> — "in a raid by the Ashen Band". The phrase completes "was killed ...".
        /// </summary>
        public static Scope During(string phrase)
        {
            var saved = new Scope(occasion);
            occasion ??= phrase;
            return saved;
        }

        /// <summary>The occasion of the innermost open <see cref="During"/> scope's outermost phrase ("in the strike
        /// on Silverstead"), or null outside one. The death letter reads it too, so a fighter killed in a strike is
        /// not written up as "Gareth has died." with no cause (round 6 review, militarist seed 101, day 61).</summary>
        internal static string? Occasion => occasion;

        /// <summary>
        /// The sentence for a death that has just happened. <paramref name="dinfo"/> and
        /// <paramref name="culprit"/> are exactly what <see cref="Pawn_HealthTracker.Kill"/> was given.
        /// Never null or empty.
        /// </summary>
        public static string Describe(Pawn pawn, DamageInfo? dinfo, Hediff? culprit)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            string who = pawn.Label;
            DeathCause cause = pawn.health?.CauseOfDeath ?? DeathCause.Unknown;
            string from = FromPhrase(StorytellerDeathEvents.SourceOf(dinfo, culprit));

            // A roof coming down: the collapse already knows why, and that is the answer.
            if (dinfo != null && dinfo.Def == RoofCollapseDefOf.Crush)
            {
                string? why = RoofCollapseCause.Describe();
                return who + " was crushed when " + (why ?? "a roof fell in") + ".";
            }

            // A blow that killed on the spot: name the hand behind it.
            if (dinfo != null)
            {
                if (dinfo.Instigator is Pawn killer && !ReferenceEquals(killer, pawn))
                {
                    return who + " was killed by " + KillerPhrase(killer) + from + ".";
                }
                string how = string.IsNullOrEmpty(dinfo.Def.label) ? "their wounds" : dinfo.Def.label!;
                return who + " was killed by " + how + from + ".";
            }

            if (culprit?.def != null)
            {
                HediffDef def = culprit.def;
                string what = def.label ?? def.defName;
                if (def == HediffDefOf.Malnutrition) return who + " starved to death.";
                if (def == TemperatureDefOf.Hypothermia) return who + " froze to death.";
                if (def == TemperatureDefOf.Heatstroke) return who + " died of heatstroke.";
                if (def.defName == "BloodLoss") return who + " bled to death from wounds" + Taken(from) + ".";
                if (def.defName == "WoundInfection") return who + " died of an infected wound" + Taken(from) + ".";
                if (cause == DeathCause.Disease) return who + " died of " + what + Caught(from) + ".";
                return who + " died of " + what + from + ".";
            }

            switch (cause)
            {
                case DeathCause.Age:
                    int age = pawn.ageTracker?.AgeBiologicalYears ?? 0;
                    return age > 0
                        ? who + " died of old age at " + age.ToString(CultureInfo.InvariantCulture) + "."
                        : who + " died of old age.";
                case DeathCause.Starvation:
                    return who + " starved to death.";
                case DeathCause.Exposure:
                    return who + " died of exposure to the cold or heat.";
                case DeathCause.Disease:
                    return who + " died of illness" + Caught(from) + ".";
                case DeathCause.Childbirth:
                    return who + " died giving birth.";
                case DeathCause.Injury:
                    return occasion != null
                        ? who + " was killed " + occasion + "."
                        : who + " died of their injuries" + from + ".";
                default:
                    return occasion != null ? who + " was killed " + occasion + "." : who + " died; nobody saw how.";
            }
        }

        /// <summary>"a raider of the Ashen Band (Kel)", "a wolf", "Kel". A person is named with whoever they
        /// fought for; an animal by its kind, since an animal's generated name is a tag nobody gave it.</summary>
        internal static string KillerPhrase(Pawn killer)
        {
            if (killer.RaceProps != null && !killer.RaceProps.Humanlike)
            {
                string kind = killer.kindDef?.label ?? killer.def?.label ?? "an animal";
                return Article(kind) + kind;
            }

            Faction? faction = killer.Faction;
            if (faction == null || faction.def == null) return killer.Label;
            if (faction.def.isPlayer) return killer.Label + ", one of your own people";
            string side = string.IsNullOrEmpty(faction.name) ? (faction.def.label ?? "strangers") : faction.name;
            return OutlawWording.Member(faction, killer.Label, side);
        }

        /// <summary>" in the raid", " in the maddened beasts" read badly; so the incident's own label is put
        /// after "during the" for anything but a raid. Empty when nothing set the death in motion.</summary>
        private static string FromPhrase(string? incidentDefName)
        {
            if (string.IsNullOrEmpty(incidentDefName)) return "";
            IncidentDef? incident = DefDatabase<IncidentDef>.GetNamedSilentFail(incidentDefName!);
            string label = incident?.label ?? incidentDefName!;
            return " during the " + label;
        }

        private static string Taken(string from) => from.Length == 0 ? "" : " taken" + from;

        private static string Caught(string from) => from.Length == 0 ? "" : ", caught" + from;

        private static string Article(string noun) =>
            noun.Length > 0 && "aeiou".IndexOf(char.ToLowerInvariant(noun[0])) >= 0 ? "an " : "a ";
    }
}
