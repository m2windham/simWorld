using System.Collections.Generic;
using System.Linq;

using SimWorld.God.View;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// Host request (backlog 11): the roster row carries the weapon in hand (<see cref="CitizenLine.Weapon"/>), so
    /// the host can show who is armed with what without calling <see cref="GodViewSnapshot.Citizen"/> per row. It
    /// must be the same reading the drill-down's <see cref="CitizenView.Gear"/> puts first.
    /// </summary>
    [Collection("GlobalDefs")]
    public class CitizenLineWeaponTests : ContentTestBase
    {
        public CitizenLineWeaponTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static Settlement Opened(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.CivilizationTarget.Seat!;
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            return settlement;
        }

        [Fact]
        public void A_roster_line_carries_the_weapon_the_drill_down_lists_first()
        {
            Settlement settlement = Opened("roster-weapon");
            Pawn armed = settlement.Citizens.First(p => p.equipment?.Primary != null);
            CitizenLine line = GodViewSnapshot.CitizensOf(settlement.tile)!.Citizens.Single(c => c.ThingId == armed.thingIDNumber);
            CitizenView detail = GodViewSnapshot.Citizen(armed.thingIDNumber)!;

            Assert.NotNull(line.Weapon);
            GearView first = detail.Gear[0];
            Assert.Equal(GearSlot.Weapon, line.Weapon!.Slot);
            Assert.Equal(armed.equipment!.Primary!.def.defName, line.Weapon.DefName);
            Assert.Equal(first.DefName, line.Weapon.DefName);
            Assert.Equal(first.Label, line.Weapon.Label);
            Assert.Equal(first.StuffDefName, line.Weapon.StuffDefName);
            Assert.Equal(first.EraDefName, line.Weapon.EraDefName);
            Assert.False(string.IsNullOrWhiteSpace(line.Weapon.Label));
        }

        [Fact]
        public void An_empty_handed_citizen_has_no_weapon_on_their_line()
        {
            Settlement settlement = Opened("roster-unarmed");
            Pawn armed = settlement.Citizens.First(p => p.equipment?.Primary != null);
            ThingWithComps held = armed.equipment!.Primary!;
            Assert.True(armed.equipment.RemoveEquipment(held));

            CitizenLine line = GodViewSnapshot.CitizensOf(settlement.tile)!.Citizens.Single(c => c.ThingId == armed.thingIDNumber);
            Assert.Null(line.Weapon);
            // Everyone else armed still reads theirs: the line reads each citizen's own hands.
            IReadOnlyList<CitizenLine> lines = GodViewSnapshot.CitizensOf(settlement.tile)!.Citizens;
            foreach (Pawn p in settlement.Citizens.Where(p => p.equipment?.Primary != null))
                Assert.Equal(p.equipment!.Primary!.def.defName, lines.Single(c => c.ThingId == p.thingIDNumber).Weapon?.DefName);
        }

        [Fact]
        public void The_weapon_on_a_line_survives_a_save()
        {
            Settlement settlement = Opened("roster-weapon-save");
            Pawn armed = settlement.Citizens.First(p => p.equipment?.Primary != null);
            string before = GodViewSnapshot.CitizensOf(settlement.tile)!.Citizens.Single(c => c.ThingId == armed.thingIDNumber).Weapon!.Label;

            string xml = Scribe.SaveToString(Find.CurrentGame!, "game");
            NameUseChecker.Clear();
            Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            CitizenLine after = GodViewSnapshot.CitizensOf(settlement.tile)!.Citizens.Single(c => c.ThingId == armed.thingIDNumber);
            Assert.Equal(before, after.Weapon?.Label);
        }
    }
}
