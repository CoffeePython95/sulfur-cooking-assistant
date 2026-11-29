# Sulfur Cooking Assistant

A read-only BepInEx 5 plugin for **SULFUR** that helps you discover cooking
recipes you have not learned yet. It outlines owned ingredients that would
complete an undiscovered recipe and shows the recipe, its quantities, and
where the missing ingredients are stored.

## What it does

- Reads the full cooking recipe database, including recipes the save has not
  unlocked.
- Reads the player inventory plus base storage (in the Church hub) or the
  currently open storage container (on a mission).
- While a cooking station is open, ingredients placed in its pot/stove grid
  count as staged, matching the game's own `CanCraft(fromBagSpace: true)` check.
  Once ingredients are in the pot, outlines are narrowed to the unknown recipe
  those staged parts belong to; unrelated recipe outlines are hidden.
- While a shopkeeper menu is open, including mission vendors, the shopkeeper's
  stock is used as a vendor source for possible recipes.
- Outlines qualifying ingredient stacks in high-contrast cyan on the
  inventory grid.
- Hovering an outlined item turns that item and every other item in the same
  recipe hot magenta, and appends a cooking guide to the game's existing item
  tooltip with:
  - the product and output quantity,
  - every ingredient and required quantity,
  - whether the complete set is in the inventory,
  - which storage containers hold ingredients missing from the inventory.
- Optional `ShowMissingOnHover` (on by default): hovering **any** ingredient of
  an undiscovered recipe shows the closest recipe and what is still needed to
  complete it, even when the player does not own every ingredient yet.
- Recomputes on grid/inventory/stash changes, not every frame.
- Never writes save data, recipe unlock state, inventories, or containers.

## Requirements

- SULFUR (Unity 6 build)
- BepInEx 5.4.23.5 or newer 5.x build for Unity 6

## Build and install

```powershell
.\build.ps1
```

The script builds `dist\SulfurCookingAssistant\SulfurCookingAssistant.dll`
and copies it to
`<game>\BepInEx\plugins\SulfurCookingAssistant`. Use `-NoInstall` to skip the
copy, or `-GameDir`/`SULFUR_DIR` for a non-default install.

## Configuration

`BepInEx\config\sulfur.cooking_assistant.cfg`

| Section | Key | Default | Meaning |
| --- | --- | --- | --- |
| General | Enabled | true | Enable recipe discovery outlines. |
| General | ShowTooltips | true | Append cooking-guide rows to the game's own item tooltip. |
| General | ShowMissingOnHover | true | Also preview an undiscovered recipe and its missing ingredients when hovering an ingredient that is not outlined. |

## Discovery findings

These were verified against the installed game and the game assemblies:

- **Recipe database**: `AsyncAssetLoading.Instance.recipeDatabase` is a
  `RecipeDatabase`. `GetRawList()` contained 1901 entries at runtime;
  `cookingRecipes` contained 1781 runtime entries, of which 1690 have
  `RecipeData.Types.cooking`. Locked recipes are present in memory;
  `RecipeData.IsLearned` is only a lookup in
  `SulfurSaveState.active.KNOWN_RECIPES`. Nothing is stripped. The mod filters
  to cooking-type entries so Dynamite and other generic crafting recipes do
  not appear.
- **Item identity and storage**: items use `ItemId` (`ushort`) and
  `ItemDefinition.id`. Live contents come from `ItemGrid.AllItemsInGridOnly()`
  / `InventoryItem.itemDefinition`, and base storage from
  `SulfurSaveState.active.STASH` plus `PlayerStash.Grid`. Save-side stash
  entries are `InventoryData` with an `ItemId`.
- **Base vs mission**: `GameManager.Instance.IsPlayerAtChurch` identifies the
  Church hub. In the base, every saved/scene `PlayerStash` is a source. On a
  mission, only `InventoryUI.CurrentServiceStation as PlayerStash` is used,
  which is set by `PlayerStash.Enter` and cleared on exit.
- **UI**: `ItemGrid` exposes `GridSlot.visual` rect transforms, so the mod can
  draw one inset rectangle around an item's whole footprint without touching
  item sprites. The cooking guide is appended through the game's own
  `ItemDescription` description-text pool, so it uses the native tooltip
  layout, height calculation, and hide/clear lifecycle instead of a second
  overlapping window.
- **Runtime smoke test**: with a copied save loaded in the Church, the mod
  reported 19 outlined ingredient types across 33 undiscovered recipes using
  14 item sources, created 11 item borders, and produced an `Omelette` tooltip
  whose `Herbs` were in `Stash (Altar)`. The copied slot was deleted afterwards.

## Limitations

- The tooltip uses the game's `displayName` text; it is not localized beyond
  what the item database already exposes.
- Only `PlayerStash`-backed storage grids are treated as containers. Generic
  world loot `Container` objects do not open an inventory grid and are not
  storage sources.
- Closed base stashes contribute ingredients to recipe completion and tooltip
  container names, but their items are not outlined because their grid is not
  visible.
- Items staged in an open cooking station are counted for recipe recognition,
  appear in the cooking guide as `In cooking station`, and are outlined with
  the rest of the focused recipe when they are part of that undiscovered
  recipe.
- Items in an open shopkeeper's stock are not owned; they appear separately as
  `Available at Shop (Name)`. Only the shop grid currently being viewed is used.

## Notes

- The outline is one rectangle around the item's whole footprint, inset 2 px
  from the footprint edge. Multi-cell items are not split into per-cell boxes,
  and adjacent highlighted items keep a visible gap.
- Stash labels are normalized for readability, for example `Stash_Toilet` and
  `Stash (Altar)` become `Toilet Stash` and `Altar Stash`.
- Storage containers themselves are never outlined. Their contents are only
  outlined when their grid is open.
- The mod targets `netstandard2.1` and references the game's BepInEx core and
  managed assemblies exactly like Sulfur Save Manager.
- Decompiled game source and local reference material stay in the gitignored
  `reference/` folder and are never committed.
