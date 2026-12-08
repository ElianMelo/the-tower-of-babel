# Game menu: upgrades, inventory and statistics

**Tab** opens the game menu. The top bar holds three pages, each with a number key:

| Key | Page | Window |
| --- | --- | --- |
| 1 | Upgrades | `Screens/Upgrade.prefab` (`UpgradeUI`) |
| 2 | Inventory | `Screens/Inventory.prefab` (`InventoryUI`) |
| 3 | Statistics | `Screens/Statistics.prefab` (`StatisticsUI`) |

- **Opening.** Tab reopens the last page. While the menu is open, 1–3 (or the numpad) switch pages, and clicking a
  tab does the same. The I key and the dock's Inventory entry open the menu on Inventory.
- **Closing.** Tab, a window's close button or Escape closes the menu. The tab bar leaves with the window.
- **Input lock.** While the menu is open the player can't act. Key 1 is also Scan, but the modal lock stops the scan,
  so pressing 1 in the menu only switches the page.
- `GameMenuUI` (`UI/FrutigerAero/Prefabs/Screens/GameMenu.prefab`, drawn over the windows) owns the tab bar.
  `InterfaceManager.ShowMenuWindow` shows one page and hides the others and the overlapping windows (settings,
  cheats, dock, emotes).
- The Tab binding is still called `Upgrade` in `GameInput`, so saved rebinds keep working. Its label is
  "Menu (upgrades, inventory, statistics)".

## Upgrades

The left rail has six jobs: **General**, Gather, Processor, Builder, Fishing and **Sculpting**.

### General

General gains XP from every action. Each gather, process, build, catch or chisel gives General the same XP it
gives its own job (`NetworkUpgradeService.GeneralExperience`). Its board alternates two attributes:

| Effect | Per node | What it does |
| --- | --- | --- |
| Move Speed (`MoveSpeed`) | +0.6% to +1.5% | Walk and run speed (`LocalMoveSpeedMultiplier`). |
| Bag Capacity (`InventoryCapacity`) | +2 to +5 | Extra room per material. The server adds it to the base 50 (`ServerPlayerResourceStore.SetCapacityBonus`). |

The level-50 capstone adds +25 Bag Capacity.

Sculpting is described in [statues](FrutigerAero/Interior/STATUES.md#upgrades-the-sculpting-board).

## Inventory

The inventory window now matches the upgrade window's size. The materials sit in a grid of cards
(`Prefabs/Interface/ResourceInventoryCell.prefab`, 236 × 176): icon on top, then name and amount.

A footer states the allowance, for example "Holds 50 of each material | 200 fish points". Fish is held in fish
points (see below), so its allowance is four times the base (`ServerPlayerResourceStore.FishCapacityMultiplier`).

## Statistics

Statistics are tracked by `PlayerStatistics`. `NetworkStatisticsService` sends the server's events to the player
they belong to. The window's lateral tabs:

| Section | Shows |
| --- | --- |
| Overview | Distance travelled, resources gathered, stages built, assets completed, chunks chiselled and fish caught. |
| Resources | Total gathered per material. |
| Construction | Assets completed per kind (floors, stairs, pillars, vines, fish tanks, benches, statues…) and the stages built. |
| Fish catalogue | One row per species with the count, smallest, biggest and rarest catch. Undiscovered species show "???". |

- Distance counts the local avatar's movement. Steps longer than 25 m (teleports, respawns) don't count.
- Totals are kept for the session; they are not saved between sessions yet.

## Interaction popup

The "Press E" popup moved from the bottom centre to the top centre. It is 18 px below the top edge, scaled to 0.82,
and no longer bobs, so it doesn't pull the eye or block the view ahead. The fishing hint and catch card sit below it.

## Authoring and previews

- **Tower of Babel/Interface/Build game menu** (`GameMenuAuthoring.Apply`) is idempotent. It builds:
  - the tab bar;
  - the statistics window, cloned from the upgrade window;
  - the six-tab upgrade rail and its General and Sculpting boards;
  - the inventory grid and cell;
  - the popup move.

  It wires everything into `FrutigerInterface.prefab`.
- **Tower of Babel/Interface/Render game menu preview** (`GameMenuPreview.Capture`) renders each page and the
  popup with sample data to `_Screenshots-and-previews-to-delete/game-menu/`.

## Tests

- `GameMenuEditModeTests` (14) cover:
  - keys and page titles;
  - the prefab wiring and draw order;
  - window sizes;
  - the inventory grid;
  - the six-tab rail;
  - the popup position;
  - statistics tracking and rows;
  - the tab highlights;
  - the General and Sculpting boards;
  - fish as a material and its capacity;
  - the fish-tank late cost;
  - the Tab binding.
- `FrutigerAeroPlayModeTests.MenuOpensOnUpgradesAndNumberKeysSwitchPages` drives the real keyboard path: Tab → 2 →
  3 → tab click → Tab, then closing a window by its own button.
- `FrutigerAeroPlayModeTests.PromptHoldsStillAtTheTopCentreWhenRepeatedlyRefreshed` checks the popup position.
