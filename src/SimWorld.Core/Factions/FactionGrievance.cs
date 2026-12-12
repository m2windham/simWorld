using System;
using System.Globalization;

using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>The kinds of wrong a civilization remembers against the player. Only acts the simulation can
    /// name plainly are kept; slow drift in standing is not a wrong anybody did.</summary>
    public enum GrievanceKind
    {
        None,

        /// <summary>The player refused a tribute they demanded (<c>Quests.QuestPart_Tribute</c>).</summary>
        TributeRefused,

        /// <summary>The player declared war on them.</summary>
        YouDeclaredWar,

        /// <summary>They declared war on the player.</summary>
        TheyDeclaredWar,

        /// <summary>Close neighbours whose people kept quarrelling over the same land (<see cref="BorderFriction"/>).
        /// Not one act but a run of them, so it is dated from the first.</summary>
        BorderQuarrels,
    }

    /// <summary>
    /// What turned a civilization against the player: the single largest wrong since the two were last on
    /// good terms (goodwill at or above zero), with when it happened. Kept on both sides of the
    /// <see cref="FactionRelation"/> between the player and that civilization and saved with it.
    ///
    /// <para/>SimWorld's own, with no RimWorld counterpart: RimWorld's goodwill is a bare number and a raid
    /// never says what earned it. Here a raid letter and the diplomacy panel can say "since you refused their
    /// tribute, 3 days ago", which turns a number the player did not watch into a consequence of a choice they
    /// made (or one made against them).
    ///
    /// <para/>Rules (<see cref="Grievances"/> applies them):
    /// <list type="bullet">
    /// <item>Only a goodwill loss with a reason it can name is a grievance. Natural drift is not.</item>
    /// <item>A larger loss replaces a smaller one; an equal one replaces it too, so the latest of two equal
    /// wrongs is named.</item>
    /// <item>A declaration of war is always kept, and nothing smaller replaces it while the war lasts.</item>
    /// <item>It is forgotten once goodwill climbs back to zero or above: what is past is past.</item>
    /// </list>
    /// </summary>
    public sealed class FactionGrievance : IExposable
    {
        public GrievanceKind kind;

        /// <summary>Goodwill the act actually cost, positive. Compared to decide which wrong is the larger.</summary>
        public int goodwillLost;

        /// <summary><see cref="TickManager.TicksGame"/> it happened.</summary>
        public int tick;

        /// <summary>For Scribe's deep-load construction.</summary>
        public FactionGrievance()
        {
        }

        public FactionGrievance(GrievanceKind kind, int goodwillLost, int tick)
        {
            this.kind = kind;
            this.goodwillLost = goodwillLost;
            this.tick = tick;
        }

        public bool IsWar => kind == GrievanceKind.YouDeclaredWar || kind == GrievanceKind.TheyDeclaredWar;

        /// <summary>The act, from the player's side: "you refused their tribute".</summary>
        public string Act => kind switch
        {
            GrievanceKind.TributeRefused => "you refused their tribute",
            GrievanceKind.YouDeclaredWar => "you declared war on them",
            GrievanceKind.TheyDeclaredWar => "they declared war on you",
            GrievanceKind.BorderQuarrels => "your people and theirs began quarrelling over the same land",
            _ => "",
        };

        /// <summary>How long ago, at <paramref name="now"/>: "3 days ago", "a day ago", "under a day ago".</summary>
        public string Ago(int now)
        {
            int days = Math.Max(0, now - tick) / GenDate.TicksPerDay;
            if (days == 0) return "under a day ago";
            if (days == 1) return "a day ago";
            return days.ToString(CultureInfo.InvariantCulture) + " days ago";
        }

        /// <summary>"you refused their tribute, 3 days ago".</summary>
        public string ActAndWhen(int now) => Act + ", " + Ago(now);

        public void ExposeData()
        {
            Scribe_Values.Look(ref kind, "kind", GrievanceKind.None);
            Scribe_Values.Look(ref goodwillLost, "goodwillLost");
            Scribe_Values.Look(ref tick, "tick");
        }

        public override string ToString() => kind + " (-" + goodwillLost + " at " + tick + ")";
    }

    /// <summary>Keeps <see cref="FactionRelation.grievance"/> on the player's relations. Called from
    /// <see cref="Faction"/>'s own goodwill and war paths; reads nothing random and writes nothing else.</summary>
    public static class Grievances
    {
        /// <summary>The reason <see cref="Faction"/>'s natural drift carries. Drift is not a wrong.</summary>
        public const string DriftReason = "NaturalGoodwillDrift";

        /// <summary>The grievance <paramref name="them"/> hold against <paramref name="player"/>, or null.</summary>
        public static FactionGrievance? Against(Faction player, Faction them)
        {
            if (player == null || them == null || ReferenceEquals(player, them)) return null;
            FactionGrievance? g = player.RelationWith(them, allowNull: true)?.grievance;
            return g != null && g.kind != GrievanceKind.None ? g : null;
        }

        /// <summary>The kind of wrong a goodwill change with this reason is, or <see cref="GrievanceKind.None"/>
        /// when it is not one this remembers.</summary>
        public static GrievanceKind KindOf(string? reason) =>
            reason == Quests.QuestPart_Tribute.RefusedReason ? GrievanceKind.TributeRefused
            : reason == BorderFriction.Reason ? GrievanceKind.BorderQuarrels
            : GrievanceKind.None;

        /// <summary>After <paramref name="actor"/>'s goodwill with <paramref name="other"/> moved by
        /// <paramref name="actualChange"/> to <paramref name="goodwillAfter"/>.</summary>
        internal static void NoteGoodwillChange(Faction actor, Faction other, int actualChange, string? reason, int goodwillAfter)
        {
            if (!InvolvesPlayer(actor, other)) return;

            if (goodwillAfter >= 0)
            {
                Forget(actor, other);
                return;
            }
            if (actualChange >= 0) return;

            GrievanceKind kind = KindOf(reason);
            if (kind == GrievanceKind.None) return;

            FactionGrievance? held = actor.RelationWith(other, allowNull: true)?.grievance;
            if (held != null && held.kind != GrievanceKind.None)
            {
                if (held.IsWar && actor.WarWith(other)) return;
                // The quarrels are one grievance however many days they run: keep it dated from the first.
                if (kind == GrievanceKind.BorderQuarrels && held.kind == GrievanceKind.BorderQuarrels) return;
                if (-actualChange < held.goodwillLost) return;
            }
            Set(actor, other, new FactionGrievance(kind, -actualChange, Find.TickManager.TicksGame));
        }

        /// <summary>After <paramref name="declarer"/> declared war on <paramref name="target"/>, having lost
        /// <paramref name="goodwillLost"/> goodwill by it (zero when already at the floor).</summary>
        internal static void NoteWarDeclared(Faction declarer, Faction target, int goodwillLost)
        {
            if (!InvolvesPlayer(declarer, target)) return;
            GrievanceKind kind = declarer.def.isPlayer ? GrievanceKind.YouDeclaredWar : GrievanceKind.TheyDeclaredWar;
            Set(declarer, target, new FactionGrievance(kind, Math.Max(0, goodwillLost), Find.TickManager.TicksGame));
        }

        /// <summary>After goodwill was set outright, bypassing the day-to-day flow.</summary>
        internal static void NoteGoodwillSet(Faction a, Faction b, int goodwill)
        {
            if (goodwill >= 0 && InvolvesPlayer(a, b)) Forget(a, b);
        }

        private static bool InvolvesPlayer(Faction a, Faction b) => a.def != null && b.def != null && (a.def.isPlayer || b.def.isPlayer);

        private static void Set(Faction a, Faction b, FactionGrievance g)
        {
            a.GetOrAddRelation(b).grievance = g;
            b.GetOrAddRelation(a).grievance = new FactionGrievance(g.kind, g.goodwillLost, g.tick);
        }

        private static void Forget(Faction a, Faction b)
        {
            FactionRelation? ab = a.RelationWith(b, allowNull: true);
            if (ab != null) ab.grievance = null;
            FactionRelation? ba = b.RelationWith(a, allowNull: true);
            if (ba != null) ba.grievance = null;
        }
    }
}
