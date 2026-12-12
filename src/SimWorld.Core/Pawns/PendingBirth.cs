using System.Globalization;

using SimWorld.Sim;

namespace SimWorld.Pawns
{
    /// <summary>
    /// A birth rolled at the yearly demography sweep and due on its own day within the year (backlog 88,
    /// <see cref="FamilyManager.DeliverDueBirths"/>). Everything about the birth is decided when it is rolled,
    /// including whether the child lives and whether the mother survives it, so delivering it later draws
    /// nothing and the yearly rate is the sweep's.
    /// </summary>
    public sealed class PendingBirth : IExposable
    {
        public int familyId = -1;
        public int parentIdA = Pawn_RelationsTracker.None;
        public int parentIdB = Pawn_RelationsTracker.None;
        public int dueTick;
        public bool stillborn;
        public bool motherLost;

        /// <summary>The parents as they were when the birth was rolled. Not saved: a settlement prunes its dead,
        /// and this is how a child whose father dies before the birth can still be born to him. After a load the
        /// living parents are found on the roster again by id.</summary>
        internal Pawn? parentA;

        internal Pawn? parentB;

        public void ExposeData()
        {
            Scribe_Values.Look(ref familyId, "familyId", -1);
            Scribe_Values.Look(ref parentIdA, "parentIdA", Pawn_RelationsTracker.None);
            Scribe_Values.Look(ref parentIdB, "parentIdB", Pawn_RelationsTracker.None);
            Scribe_Values.Look(ref dueTick, "dueTick");
            Scribe_Values.Look(ref stillborn, "stillborn");
            Scribe_Values.Look(ref motherLost, "motherLost");
        }
    }

    /// <summary>
    /// One of the civilization's dead, kept by name so a later child of the family can be named for them
    /// (<see cref="FamilyManager.RememberDead"/>). Only what naming needs: who they were, their sex, and when
    /// they died.
    /// </summary>
    public sealed class RememberedDead : IExposable
    {
        public const int Sibling = 0;
        public const int Grandparent = 1;

        public int id = Pawn_RelationsTracker.None;
        public string first = string.Empty;
        public string nick = string.Empty;
        public Gender gender;
        public int deathTick;

        /// <summary>Set while choosing a namesake; not saved.</summary>
        internal int relationToBaby;

        /// <summary>"sister", "grandfather": what the dead was to the baby being named.</summary>
        internal string Kin(Pawn baby)
        {
            _ = baby;
            bool female = gender == Gender.Female;
            return relationToBaby == Grandparent
                ? (female ? "grandmother" : "grandfather")
                : (female ? "sister" : "brother");
        }

        /// <summary>"on day 393", from a tick.</summary>
        internal static string WhenText(int tick) =>
            "on day " + GenDate.DaysPassedAt(tick).ToString(CultureInfo.InvariantCulture);

        public void ExposeData()
        {
            Scribe_Values.Look(ref id, "id", Pawn_RelationsTracker.None);
            Scribe_Values.Look(ref first, "first", string.Empty);
            Scribe_Values.Look(ref nick, "nick", string.Empty);
            Scribe_Values.Look(ref gender, "gender");
            Scribe_Values.Look(ref deathTick, "deathTick");
        }
    }
}
