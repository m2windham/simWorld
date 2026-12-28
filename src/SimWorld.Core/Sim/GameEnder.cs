using System;
using System.Collections.Generic;

using SimWorld.Pawns;
using SimWorld.World;

namespace SimWorld.Sim
{
    /// <summary>
    /// Notices when the player's town has no one left alive and marks the town as lost (RimWorld:
    /// <c>RimWorld.GameEnder</c>, which counts the free colonists on every map and in every caravan, and once
    /// there are none starts a short countdown and then ends the game).
    ///
    /// <para/><b>What it counts.</b> The player's townspeople: every living person on the roll of each of the
    /// player's settlements (<see cref="Settlement.Citizens"/>), which holds the ones at home and the ones away
    /// on a march or a search alike, plus anyone counted only as a number (<see cref="Settlement.StatisticalPopulation"/>).
    /// A captive carried off by raiders has been struck from the roll, and so has anyone who left; they do not
    /// keep the town alive, just as RimWorld does not count a colonist held prisoner elsewhere.
    ///
    /// <para/><b>The countdown.</b> RimWorld waits <see cref="CountdownTicks"/> ticks after the last colonist goes
    /// before ending, so the death that did it is seen before the screen changes, and a person who turns up in
    /// that window (a newcomer joining) calls it off. The same here. Once the town is marked lost it stays lost:
    /// the story of that town is over, whatever wanders into its empty streets later.
    ///
    /// <para/><b>What it does not do.</b> It does not stop the world. RimWorld leaves the map running behind its
    /// game-over screen so the player can look around, and so does this: the host reads
    /// <see cref="Lost"/> and shows its own screen, and every system keeps ticking over an empty town. A judge
    /// of a won game is not here either; whether and how a town wins is the owner's decision, not this class's.
    /// </summary>
    public sealed class GameEnder : IExposable
    {
        /// <summary>RimWorld's <c>GameEnder.GameEndCountdownDuration</c>, in ticks: a few seconds at normal speed.</summary>
        public const int CountdownTicks = 400;

        /// <summary>How often the roll is counted. The count is a walk over the player's settlements' rolls,
        /// cheap, but nothing about a town dying needs it more often than once a game second.</summary>
        public const int CheckIntervalTicks = 60;

        private bool sawPeople;
        private int countdownEndsTick = -1;
        private int lostTick = -1;
        private string lostTownName = "";
        private string knownTownName = "";

        /// <summary>True once the town has been marked lost. It does not go back.</summary>
        public bool Lost => lostTick >= 0;

        /// <summary>The tick the town was marked lost, -1 while it is not.</summary>
        public int LostTick => lostTick;

        /// <summary>The day the town was marked lost as the player counts days (<see cref="GameDay"/>), 0 while
        /// it is not.</summary>
        public int LostDay => lostTick >= 0 ? GameDay.Number(lostTick) : 0;

        /// <summary>The town's name as it was when it was lost, empty while it is not.</summary>
        public string LostTownName => lostTownName;

        /// <summary>True while the last person is gone and the countdown has not yet run out.</summary>
        public bool CountingDown => !Lost && countdownEndsTick >= 0;

        /// <summary>
        /// The sentence a player reads when the town is lost, or empty while it is not. Plain and final, in the
        /// voice of a chronicle's last line.
        /// </summary>
        public string LostLine
        {
            get
            {
                if (!Lost) return string.Empty;
                return lostTownName.Length == 0
                    ? "The last of the town's people is gone."
                    : "The last of " + lostTownName + "'s people is gone.";
            }
        }

        /// <summary>
        /// Counts <paramref name="playerSettlements"/>' living people at <paramref name="ticksGame"/> and moves
        /// the countdown on. A world where the player has no town and never had anyone (none founded yet) is
        /// never lost: there was no town to lose.
        /// </summary>
        public void Check(int ticksGame, IReadOnlyList<Settlement> playerSettlements)
        {
            if (playerSettlements == null) throw new ArgumentNullException(nameof(playerSettlements));
            if (Lost) return;

            if (LivingTownspeople(playerSettlements) > 0)
            {
                sawPeople = true;
                knownTownName = TownName(playerSettlements);
                countdownEndsTick = -1;
                return;
            }
            // No one alive, and never anyone and no town either: a world with no town founded has nothing to lose.
            if (!sawPeople && playerSettlements.Count == 0) return;

            if (countdownEndsTick < 0)
            {
                countdownEndsTick = ticksGame + CountdownTicks;
                return;
            }
            if (ticksGame < countdownEndsTick) return;

            lostTick = ticksGame;
            countdownEndsTick = -1;
            // The name as the town last had it: a town whose settlement went with its people still has a name.
            string name = TownName(playerSettlements);
            lostTownName = name.Length > 0 ? name : knownTownName;
        }

        /// <summary>The living people of <paramref name="settlements"/>, home and away, counted and by number. A raider
        /// held on the roll (an enemy captive, <see cref="Director.StorytellerDeathEvents.IsEnemyHeld"/>) is not one of
        /// them: a town whose only living soul is a prisoner it took is a lost town, as RimWorld counts free colonists
        /// and never prisoners, and as its dead are not counted among the town's.</summary>
        public static int LivingTownspeople(IReadOnlyList<Settlement> settlements)
        {
            if (settlements == null) throw new ArgumentNullException(nameof(settlements));
            int n = 0;
            for (int s = 0; s < settlements.Count; s++)
            {
                Settlement settlement = settlements[s];
                n += settlement.StatisticalPopulation;
                IReadOnlyList<Pawn> roll = settlement.Citizens;
                for (int i = 0; i < roll.Count; i++)
                {
                    Pawn p = roll[i];
                    if (!p.Dead && p.RaceProps.Humanlike && !Director.StorytellerDeathEvents.IsEnemyHeld(p)) n++;
                }
            }
            return n;
        }

        private static string TownName(IReadOnlyList<Settlement> settlements)
        {
            for (int i = 0; i < settlements.Count; i++)
            {
                string name = settlements[i].name ?? string.Empty;
                if (name.Trim().Length > 0) return name.Trim();
            }
            return string.Empty;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref sawPeople, "sawPeople");
            Scribe_Values.Look(ref countdownEndsTick, "countdownEndsTick", -1);
            Scribe_Values.Look(ref lostTick, "lostTick", -1);
            Scribe_Values.Look(ref lostTownName, "lostTownName", "");
            // The name the town last had while anyone lived: a save taken mid-countdown, after the settlement went
            // with its people, still names the town it marks lost.
            Scribe_Values.Look(ref knownTownName, "knownTownName", "");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                lostTownName ??= "";
                knownTownName ??= "";
            }
        }
    }
}
