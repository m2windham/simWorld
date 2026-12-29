using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Offices;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Offices
{
    /// <summary>
    /// "Accession: Godric takes the stewardship of Bramblemarsh after Alden left." Alden had not left: raiders seized
    /// him outside the town and held him for ransom. A register of office-holders says why a seat fell vacant; one
    /// carried off is "taken captive", and only one who walked away "left".
    /// </summary>
    [Collection("GlobalDefs")]
    public class AccessionAfterCaptiveTests : ContentTestBase
    {
        public AccessionAfterCaptiveTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static List<string> Accessions() =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Where(l => l.StartsWith("Accession:")).ToList();

        private static (ChoicePose Pose, OfficeDef Steward, Pawn Holder) Seated(string seed)
        {
            ChoicePose pose = ChoicePose.New(seed);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(pose.Home.tile).Outcome);
            OfficeManager.Reconcile(pose.Home);
            OfficeDef steward = DefDatabase<OfficeDef>.GetNamed("Steward");
            Pawn? holder = OfficeManager.HolderIn(steward, pose.Home);
            Assert.NotNull(holder);
            return (pose, steward, holder!);
        }

        [Fact]
        public void A_successor_after_a_seizure_says_the_holder_was_taken_captive()
        {
            (ChoicePose pose, OfficeDef steward, Pawn holder) = Seated("accession-captive");
            (Faction band, Settlement camp) = pose.Raiders();
            CaptiveHold.Take(pose.Home, holder, band, camp.tile, GenDate.TicksPerDay);

            OfficeManager.Reconcile(pose.Home);
            OfficeManager.Reconcile(pose.Home);

            Pawn? successor = OfficeManager.HolderIn(steward, pose.Home);
            Assert.NotNull(successor);
            Assert.NotSame(holder, successor);
            string line = Accessions().Last();
            Assert.EndsWith(" after " + holder.Label + " was taken captive.", line);
        }

        [Fact]
        public void A_successor_after_one_who_walked_away_still_says_left()
        {
            (ChoicePose pose, OfficeDef steward, Pawn holder) = Seated("accession-left");
            Assert.True(pose.Home.RemoveCitizen(holder));

            OfficeManager.Reconcile(pose.Home);
            OfficeManager.Reconcile(pose.Home);

            Pawn? successor = OfficeManager.HolderIn(steward, pose.Home);
            Assert.NotNull(successor);
            Assert.EndsWith(" after " + holder.Label + " left.", Accessions().Last());
        }
    }
}
