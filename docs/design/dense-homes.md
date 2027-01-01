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

1. **Central redevelopment.** The largest real effect, not built. Real density came from pulling down old
   houses near the centre and putting up blocks on their lots. Today a block goes only on free plots, so a
   crowded town builds its blocks past the walk, where the free plots are. It still houses four households on
   three plots, so the town spreads more slowly. The next step is renewal in place of two or three adjacent
   detached houses near the door into one block. Their households lodge, or move first.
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
