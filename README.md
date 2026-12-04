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
  count as staged, matching the game's own recipe check.
  Once ingredients are in the pot, the active undiscovered recipe's remaining
  ingredients stay outlined as they are added one by one, even when some are
  still missing. Other recipes with different ingredient sets are not
  highlighted. As more parts are added, recipes that no longer fit the pot
  contents are dropped. Backpack and storage outlines are capped at the
  quantity still needed after counting the pot, so extra copies are not
  outlined.
  Quest outlines are also restricted to the active pot recipe while the pot
  contains ingredients; unrelated quest items are not outlined.
- Known dishes compatible with the pot contents get a second dim gray outline
  for their remaining ingredients, even when some of those ingredients are not
  owned yet. Unknown-recipe outlines keep priority. Hovering one of those
  known-dish ingredients labels the guide as a known recipe instead of an
  undiscovered one.
- While a shopkeeper menu is open, including mission vendors, the shopkeeper's
  stock is used as a vendor source for possible recipes and vendor items are
  outlined in the shop grid. This includes dim known-dish shopping hints for
  ingredients the player would need to buy. Vendor items are not treated as
  owned or as quest items.
- Outlines qualifying ingredient stacks in high-contrast cyan on the
  inventory grid, plus equipped quick-use/gadget slots in the paperdoll and HUD.
- Away from the base, shows a dim cyan outline for items that would complete
  an unknown recipe using ingredients stored in base storage. The guide labels
  those ingredients with their combined base amount as `in base N`.
- Items wanted by active NPC quests get a muted olive-green outline, capped at
  the combined quantity requested by all active questgivers. The
  right-bottom-most copies are outlined first. Excess copies are not
  quest-outlined and can fall back to cooking outlines. Quest outlines take
  priority over all cooking outline states. Quantities still required by active
  quests are reserved; only excess copies count as cooking ingredients.
- Hovering an item with a guide focuses the recipe currently shown in the
  tooltip, including scrolled or known recipes. Matching outlined items turn hot
  magenta, unrelated cooking outlines are dimmed, and quest outlines keep their
  color. The cooking guide is appended to the game's existing item tooltip with:
  - the product and output quantity,
  - every ingredient and required quantity,
  - whether the complete set is in the inventory,
  - which storage containers hold ingredients missing from the inventory.
- Ingredient lines show the combined amount stored in base storage as
  `in base N`. While at the Church, the base stash locations and per-stash
  quantities are also listed; away from the Church, only the combined amount is
  shown.
- Item tooltips without a cooking guide show a separate `In base: N` row. This
  works for any item with copies in base storage, and at the Church it includes
  the stash locations.
- Every unlearned recipe variant is treated as its own undiscovered recipe and
  takes priority over known recipes, even when ingredients are still missing.
- When no undiscovered recipe can currently be completed, ingredients that can
  prepare missing intermediate ingredients for an unknown recipe get purple
  outlines. This recursively follows known intermediate recipes as deeply as
  needed and only considers unknown recipes whose entire missing set is
  craftable from the current context. Hovering one shows an
  `INGREDIENT PREP - KNOWN RECIPE` guide.
- Scroll over a cooking guide to cycle through other recipes for the hovered
  item. Middle-click cycles `Undiscovered` -> `Known - makeable` ->
  `Known - missing ingredients` -> `Undiscovered`.
- When ingredients are in the cooking pot, recipe cycling is filtered to
  recipes compatible with the pot contents.
- `Known - makeable` means every ingredient is available in the current
  context. `Known - missing ingredients` shows compatible known recipes that
  still need something.
- Known recipes appear by default only when no undiscovered recipe uses the
  hovered item. This includes incomplete known recipes, so items whose only
  recipes are already learned still show a guide. Middle-click can cycle
  through known categories explicitly.
- Items that intentionally share a display name are disambiguated with their
  asset name, for example `Bottled Water (Mineral Water)`.
- Optional `ShowMissingOnHover` (on by default): hovering **any** ingredient of
  an undiscovered recipe shows the closest recipe and what is still needed to
  complete it, even when the player does not own every ingredient yet.
- Shows the native sell/buy price row in primary item tooltips outside shops,
  not only while trading.
- Recomputes on grid/inventory/stash changes, not every frame.
- Never writes save data, recipe unlock state, inventories, or containers.

## Requirements

- SULFUR (Unity 6 build)
- BepInEx 5.4.23.5 or newer 5.x build for Unity 6

## Install

1. Install BepInEx 5 into the game folder.
2. Copy `SulfurCookingAssistant.dll` into:

   ```text
   <game>\BepInEx\plugins\SulfurCookingAssistant\SulfurCookingAssistant.dll
   ```

3. Start the game.

From this repository you can build and install with:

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
| General | ShowBaseCount | true | Show how many copies of the hovered item are stored in base storage. |

## Limitations

- The cooking guide uses the game's English item names and is not independently
  localized.
- Ingredient-prep outlines recurse through known intermediate recipes as deep
  as needed, up to a 16-step safety limit, and require every dependency path to
  be craftable from the current context.
- Only player storage grids are treated as containers. Generic world loot
  chests do not open a storage grid and are not recipe sources.
- Closed base stashes contribute ingredients and their combined `in base N`
  amount to recipe completion, but their items are not outlined because their
  grid is not visible.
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
- The mod is read-only with respect to saves and recipe unlocks.
