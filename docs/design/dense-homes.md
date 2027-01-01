# Dense homes: terraces, tenements and apartment blocks

Lane B8 of the buildings-by-age plan (backlog items 138 to 147). This doc records what the lane built, why it
is shaped the way it is, and what is left.

## 1. The problem and the real-life answer

Every household had one detached house on one plot, and plans never shared a wall. A town could only spread
out. Real towns got denser because building ground near the centre ran out, not because the calendar turned:
a market town with open land kept its detached houses into every age, and the same age packed a crowded city
with terraces and tenements.

So the age opens a denser form (research), and crowding decides whether the town uses it. A small town with
open ground keeps detached houses in every age.

RimWorld has nothing to port here: its player draws every wall, and a colony never outgrows its ground. The
mechanism below is this port's own.

## 2. The forms

| Block | Research | Era | Town of | Unit | Storeys |
| --- | --- | --- | --- | --- | --- |
| `Block_RowBronze` | UrbanPlanning + Windcatchers | Bronze | 40 | `Home_RowBronze`, four houses wall to wall | 1 |
| `Block_ShopHouses` | GuildHalls | Medieval | 40 | `Home_ShopHouse`, workshop in front, room behind | 2 |
| `Block_Terrace` | UrbanSanitation | Industrial | 40 | `Home_Terrace`, parlour in front, bedroom behind | 2 |
| `Block_Tenement` | UrbanSanitation | Industrial | 80 | four `Home_Tenement*` flats off one street door | 4 |
| `Block_Apartments` | Skyscrapers | Information | 80 | four `Home_Apartment*` flats, steel | 6 |

The Classical town builds the Bronze row (Roman insulae are left for later, see section 7). Of the forms a
crowded town knows and is large enough for, the highest rung wins, and on a tie the one for the larger town:
an Industrial town of 40 builds terraces, one of 80 tenements. The town sizes are the public buildings'
game-scale steps (20, 40, 80).

Every block is 21 cells wide and 7 deep: three of the street's plots and the two alleys between them. That is
four households where three detached houses stood, as real terraces were built across what had been separate
lots. Every row unit is six cells wide and seven deep, so a row house can be rebuilt in a later age's row plan
on its own plot (section 5), as a house on a real burgage plot or in a terrace was.

The sim stays one level: there is no upstairs to path through. `DwellingDef.storeys` is what the host draws.
The honest consequence: in the sim a tenement holds no more households per plot than a terrace. What it
changes is one door on the street for four households, and the height the host draws. Making it denser in the
sim would need stacking, which the sim does not do.

## 3. The mechanism: a block is a row of ordinary dwellings

A `HomeBlockDef` lists its units west to east. Each unit is a `DwellingDef` marked `blockUnit`. Laid out, each
unit becomes one ordinary `Dwelling`: one household's home with its own room, door and beds. Neighbours share
the column where one ends and the next begins. `Dwelling.blockId` (the id of the block's first unit, saved)
says which block a unit belongs to.

This was chosen because it touches almost nothing. Home assignment, furnishing, heating, the room model,
bed thoughts and the era's housed-share condition all read a unit as the house it is, and needed no change.

- **Rows.** Each unit has its own street door (`Home_RowBronze`, `Home_ShopHouse`, `Home_Terrace`).
- **Shared entrance.** Tenements and apartment blocks. Each unit's plan includes its slice of a hall that
  runs behind the block's front wall. The end units close the hall. The `Door` unit carries the one street
  door, set off the shared columns so it reads as a door in a wall running across. Each flat's own door opens
  onto the hall. `HomeBlockDef.SharedEntrance` tells the two shapes apart.

`HomeBlockDef.ConfigErrors` checks that the units are all marked `blockUnit`, all as deep as the first, all
of the block's era, that neighbours draw the same parts in their shared column, and that the block has a
street door. Turned South (the street to the north) each unit's plan is mirrored by `Dwelling.CellAt`, so
`DenseHomes.UnitsOn` lays the units east to west instead, which keeps every shared column where both plans
drew it.

### What sharing a wall does to the house's life

| Step | Effect of a shared wall |
| --- | --- |
| `IsComplete`, `IsInDisrepair` | Unchanged. A shared wall is a part of both houses, read off the map. |
| Repair | Unchanged. A lost shared wall is missing from both houses. The first to plan it leaves a blueprint, and the second sees the site and places nothing. The test checks one blueprint per cell. |
| Demolish | **Changed.** A cell of a house coming down that is also ground of another house still standing stays, with its roof. The replacement built on the house's own plot is excluded, so in-place renewal still clears the old house. `DenseHomes.SharedWithStanding` is the rule. |
| Renew | **Changed.** A row house is rebuilt on its own plot between its neighbours' walls (section 5). A flat behind a shared entrance stands as built. |
| Given up when stalled | **Changed.** A unit of a block is never given up alone (`DwellingMaterials.MayBeGivenUp`): it would leave a gap in a building its neighbours are rising in. |

The Demolish rule was proven both ways. With it removed, the renewal test fails on the shared west wall.

## 4. The trigger: crowding, not the calendar

`DenseHomes.TryPlanBlock` runs at the top of the house planner's loop (`DwellingPlanner.Plan`). It plans a
block only when all of these hold:

1. **The town knows a form and is large enough for it** (`DenseHomes.FormToBuild`).
2. **The town is crowded** (`DenseHomes.Crowded`). No plot within `DenseHomes.WalkCells` of the town's door
   (`SettlementCompound.DoorCell`) could take a detached house of the plan the town would raise. The plots
   asked are:
   - the first street's, held to the home area as the planner holds them;
   - every opened back street's, held the same way;
   - the next back street on each side, which the town could still open. Open ground near the door that the
     town has not claimed yet is still open ground, and a town with some builds out, not up.
3. **There is a run of free plots to lay the block on** (`DenseHomes.TryFindSite`). The run is three
   neighbouring plots of one row, on the first street or an opened back street. It must be open, walkable
   home ground the band can reach, off every zone on a back street, and off a neighbour's doorstep. Of the
   runs that fit, the one with the shortest walk to its street door wins.

Otherwise the planner raises a detached house exactly as before. A town that still has a free plot near its
door fills it with a house first, and builds together only once it is gone (tested).

**The walk.** 24 cells, walked along the street grid: the distance along the street plus the distance across
it, from the town's door to the house's door. Not sourced; it is game scale, like the 20/40/80 town sizes.
The street's plots are eight cells apart (a plot and its alley). So 24 takes in the first two plots each way
on both sides of the first street, plus the middle plots of the nearest back streets: twelve to fourteen
houses. That is the households of a town of about forty, the market-town step. A test pins it: the first
eight plots of the first street are within the walk, and the next four are not.

A block's flats are built for the households waiting, a bed each and one spare, as a detached house is. Flats
with no household in view get every bed of their plan and are let to the next households to form.

## 5. Renewal

- **Row houses** (`DenseHomes.RowRenewalFor`, `DenseHomes.RenewRowInPlace`). A row house is a renewal
  candidate when the town knows a newer row form whose unit is the same size. It is rebuilt on its own plot:
  the household lodges in the dormitory meanwhile, the old house comes down except the walls it shares, and
  the new one rises between its neighbours' walls. This runs inside `RenewalInitiative.TryRenewOne` under the
  same waits, the same lodging check (`CanLodge`) and the same caps as renewal in place. A Bronze row becomes
  a street of shop houses, then a terrace.
- **Flats.** Never renewed alone. A real tenement stood for a century, and it was renewed as a whole or not
  at all.

## 6. View data for the host

`DwellingView` carries two new fields:

- `Storeys`: floors to draw. It is 1 for every detached house.
- `BlockId`: the units of one block share it. Draw them as one building.

The units' defNames are new (`Home_*`). They have no art family yet; their walls, doors and beds are ordinary
things and draw as they already do.

## 7. What is left

In order of value:

1. **Central redevelopment.** Built: section 8.
2. **Whole-block renewal of tenements and apartments.** Once every flat is vacant, or its households can
   lodge.
3. **Moving out of a crowded flat.** A household that outgrows its flat's four beds has its extra members in
   the dormitory. Renewal could move it to a bigger house and let the flat to the next household, instead of
   pulling the flat down. That is a special case in `DwellingUtility.MoveIntoReplacements`.
4. **The shop in the shop house.** Its front room has a table spot and no bench. Moving a bench into it
   belongs to the work-buildings lane (B3).
5. **Classical insulae.** A Classical apartment form (the Roman insula housed most of Rome), gated on a
   Classical project.
6. **Opening a back street for a block.** When no run of three free plots is left on opened streets, the
   planner falls back to a detached house, and `TryOpenStreet` opens the next street for it. A block could ask
   for a street of its own directly.
7. **The underway cap.** A block of four counts as four houses going up. It can exceed
   `DwellingTuning.MaxUnderway` in the pass it is planned, and it holds the cap until it is finished.
8. **An arc run.** The tests are unit and integration tests on a fixed map. No long run through the ages has
   been made with this in. Judge deaths, mood and era pace with `tools/bench/compare.py` over four or more
   seeds before calling its effect on the arc.

## 8. Central redevelopment

`DenseRedevelopment` (item 1 of section 7). A block laid only on free plots goes up past the walk in a crowded
town, the opposite of what real towns did: as ground near the market grew dear, two or three small old houses were
pulled down and a terrace or a tenement built across their lots, and their families lived in it (London's cottages
rebuilt as terraces, Edinburgh's old town as lands of flats, Rome's domus as insulae).

**When.** Inside the daily renewal pass (`RenewalInitiative.TryRenewOne`), before any house is renewed one for one,
and only under the full waits: nobody short of a bed, food enough, no hostiles on the map. The town must be crowded
and know a form (section 4), no other redevelopment may be under way, the renewal and house-raising caps must have
room, and the stock must hold the whole block's cost with renewal's reserve.

**The site.** A run of three neighbouring plots, laid as section 4's blocks are, within the walk of the door. Every
house standing on the block or across its door must be one the town may pull down: detached, finished, not
heritage, not being renewed, and of an older form (a lower rung) than the block. A house of the block's own age is
what the town was still building, and no real town pulled that down. At least two houses come down. Every household
gets a unit with a bed for each member; the fourth unit is for the next household waiting. The nearest site wins,
then the one that puts fewer people out to lodge. Before a form's last houses go, its oldest is kept for the old
quarter, as renewal keeps one.

**Staged, so only one household lodges.** Every unit of a block across three plots stands on one or two of the old
houses, so something must come down first, and one household lodges in the dormitory. The others keep their houses
until their unit stands, as renewal's new-before-old does: the first house comes down, the unit on its ground rises,
the next household moves in, its old house comes down, and so on along the row, the way speculative builders raised a
terrace a few houses at a time. `DenseRedevelopment.PlanMoves` picks who lodges and which unit each household takes
so that no staying household waits on another's house in a ring. A vacant house on the site, or a free plot in the
run, lets the first unit start without anyone lodging, and then nobody does. A site that needs a lodger is passed
over until the dormitory has a bed for every one of them (`RenewalInitiative.CanLodge`).

**Mechanics.** A lodging household's claim moves to its unit at once and its house comes down
(`DwellingPlanner.RenewInPlace`'s step); a staying household is linked to its unit as `DwellingPlanner.Renew` links
one, and `DwellingUtility.AssignHomes` moves it when the unit is whole and only then marks its house to come down. A
unit is planned only once no old house stands on its ground or across its door (`DenseRedevelopment.WaitsForSite`,
asked from `DwellingPlanner.WaitsForOldToClear`). Nothing new is saved: every step is read off the houses' own links,
so a save made midway loads and carries on.

**Not done.** No birth or death check beyond what renewal already has. A block of four still holds
`DwellingTuning.MaxUnderway` while it rises (item 7). In a live run the dormitory is packed down to two spare beds
(`DormitoryPackUp`), so a site that needs a couple to lodge waits for spare places; sites beside a free plot or a
vacant house go first. No arc run yet (item 8).

