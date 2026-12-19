using System.Collections.Generic;
using System.Linq;

using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>The three ways to answer an ally's call to arms (<see cref="AllianceObligation"/>).</summary>
    public enum AllyCallAnswer
    {
        /// <summary>Send the fighters asked for, for the time asked.</summary>
        SendFighters,

        /// <summary>Pay silver or goods in their place: the Delian League's ships-or-silver, feudal scutage.</summary>
        PayInLieu,

        /// <summary>Refuse, and break faith: the alliance ends and the refusal is remembered.</summary>
        Refuse,
    }

    /// <summary>
    /// One call to arms from an ally, open until the player answers or <see cref="deadlineTick"/> passes. Values and
    /// references only; the terms are fixed when the call is made, so the letter and the answer read the same figures.
    /// </summary>
    public sealed class AllyCall : IExposable
    {
        /// <summary>The ally calling.</summary>
        public Faction? ally;

        /// <summary>Who the ally is fighting.</summary>
        public Faction? foe;

        /// <summary>True when <see cref="foe"/> declared (or was declared) a war on the ally; false for a raiding band.</summary>
        public bool declaredWar;

        /// <summary>The choice letter carrying the call; its choices map, by position, onto <see cref="answers"/>.</summary>
        public string letterID = "";

        public int issuedTick;

        /// <summary>Silence until this tick is a refusal.</summary>
        public int deadlineTick;

        /// <summary>Fighters asked for.</summary>
        public int fighters;

        /// <summary>Days of march each way to the ally's nearest town.</summary>
        public float marchDays;

        /// <summary>Days of service in the field, beside the march.</summary>
        public float serviceDays;

        /// <summary>Silver's worth asked for in place of the fighters.</summary>
        public int lieuValue;

        /// <summary>The ally's town the fighters march to; empty when the ally holds no placed town.</summary>
        public string allyTownName = "";

        /// <summary>The answers offered, in the order the letter lists them.</summary>
        public List<AllyCallAnswer> answers = new List<AllyCallAnswer>();

        /// <summary>The whole time a contingent is away: the march out and back, and the service.</summary>
        public float DaysAway => marchDays * 2f + serviceDays;

        public void ExposeData()
        {
            Scribe_References.Look(ref ally, "ally");
            Scribe_References.Look(ref foe, "foe");
            Scribe_Values.Look(ref declaredWar, "declaredWar");
            Scribe_Values.Look(ref letterID, "letterID", "");
            Scribe_Values.Look(ref issuedTick, "issuedTick");
            Scribe_Values.Look(ref deadlineTick, "deadlineTick");
            Scribe_Values.Look(ref fighters, "fighters");
            Scribe_Values.Look(ref marchDays, "marchDays");
            Scribe_Values.Look(ref serviceDays, "serviceDays");
            Scribe_Values.Look(ref lieuValue, "lieuValue");
            Scribe_Values.Look(ref allyTownName, "allyTownName", "");
            List<AllyCallAnswer>? a = answers;
            Scribe_Collections.Look(ref a, "answers", LookMode.Value);
            answers = a ?? new List<AllyCallAnswer>();
        }
    }

    /// <summary>
    /// Fighters away serving an ally (<see cref="AllianceObligation"/>). They stay on their town's roster, suspended,
    /// as a war party's marchers do (<see cref="Director.StrikeParty"/>), so the town keeps counting and saving them;
    /// this holds references to them.
    /// </summary>
    public sealed class AllyContingent : IExposable
    {
        public Faction? ally;
        public Faction? foe;
        public int homeTile = -1;
        public string homeName = "";
        public string allyTownName = "";
        public List<Pawn> members = new List<Pawn>();
        public int sent;
        public int departTick;

        /// <summary>When the contingent meets the ally's foe: the march out and half the service.</summary>
        public int fightTick;

        public int returnTick;
        public float provisioned = 1f;
        public bool fought;
        public bool hardFight;
        public int ourDead;
        public int wounded;
        public List<string> deadNames = new List<string>();

        /// <summary>Silver's worth the ally owes in help for this service, credited once the contingent is home.</summary>
        public int serviceValue;

        public IReadOnlyList<Pawn> Living => members.Where(p => p != null && !p.Dead).ToList();

        public void ExposeData()
        {
            Scribe_References.Look(ref ally, "ally");
            Scribe_References.Look(ref foe, "foe");
            Scribe_Values.Look(ref homeTile, "homeTile", -1);
            Scribe_Values.Look(ref homeName, "homeName", "");
            Scribe_Values.Look(ref allyTownName, "allyTownName", "");

            // References, not deep: the fighters are their town's citizens and the town saves them. Only the living are
            // written, as StrikeParty writes its marchers.
            List<Pawn>? list = Scribe.mode == LoadSaveMode.Saving ? members.Where(p => p != null && !p.Dead).ToList() : null;
            Scribe_Collections.Look(ref list, "members", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs && list != null)
            {
                members = list.Where(p => p != null).ToList();
            }

            Scribe_Values.Look(ref sent, "sent");
            Scribe_Values.Look(ref departTick, "departTick");
            Scribe_Values.Look(ref fightTick, "fightTick");
            Scribe_Values.Look(ref returnTick, "returnTick");
            Scribe_Values.Look(ref provisioned, "provisioned", 1f);
            Scribe_Values.Look(ref fought, "fought");
            Scribe_Values.Look(ref hardFight, "hardFight");
            Scribe_Values.Look(ref ourDead, "ourDead");
            Scribe_Values.Look(ref wounded, "wounded");
            List<string>? names = deadNames;
            Scribe_Collections.Look(ref names, "deadNames", LookMode.Value);
            deadNames = names ?? new List<string>();
            Scribe_Values.Look(ref serviceValue, "serviceValue");
        }
    }

    /// <summary>What the player's people and one ally remember of each other's calls (<see cref="AllianceObligation"/>).</summary>
    public sealed class AllyStanding : IExposable
    {
        public Faction? ally;

        /// <summary>When this ally last called on us, or -1.</summary>
        public int lastCallTick = -1;

        /// <summary>Silver's worth of help this ally owes us for fighters we sent; 0 when it owes nothing.</summary>
        public int aidOwed;

        /// <summary>The debt is remembered until this tick.</summary>
        public int aidOwedUntilTick = -1;

        public int callsAnswered;
        public int callsPaid;

        public void ExposeData()
        {
            Scribe_References.Look(ref ally, "ally");
            Scribe_Values.Look(ref lastCallTick, "lastCallTick", -1);
            Scribe_Values.Look(ref aidOwed, "aidOwed");
            Scribe_Values.Look(ref aidOwedUntilTick, "aidOwedUntilTick", -1);
            Scribe_Values.Look(ref callsAnswered, "callsAnswered");
            Scribe_Values.Look(ref callsPaid, "callsPaid");
        }
    }
}
