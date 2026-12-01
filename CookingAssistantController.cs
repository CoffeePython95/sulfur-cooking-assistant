using System.Collections.Generic;
using PerfectRandom.Sulfur.Core;
using PerfectRandom.Sulfur.Core.Items;
using PerfectRandom.Sulfur.Core.UI;
using PerfectRandom.Sulfur.Core.UI.Inventory;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SulfurCookingAssistant;

internal sealed class CookingAssistantController : MonoBehaviour
{
    internal static CookingAssistantController Instance { get; private set; }

    private readonly RecipeCatalog catalog = new RecipeCatalog();
    private readonly RecipeOutlineRenderer outlines = new RecipeOutlineRenderer();

    private DiscoveryResult evaluation;
    private readonly Dictionary<ItemId, int> baseCounts =
        new Dictionary<ItemId, int>();
    private InventoryItem lastHovered;
    private string preferredActiveRecipeName;
    private bool dirty = true;
    private bool wasOpen;
    private bool subscribed;
    private bool loggedDatabase;

    private void Awake()
    {
        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        subscribed = true;
    }

    private void OnDestroy()
    {
        if (subscribed)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            subscribed = false;
        }

        outlines.Clear();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    internal void MarkDirty()
    {
        dirty = true;
    }

    private void Update()
    {
        LogDatabaseOnce();

        if (!Plugin.Enabled.Value)
        {
            if (wasOpen || evaluation != null)
            {
                wasOpen = false;
                ClearAll();
            }
            return;
        }

        UIManager ui = UIManager.Instance;
        if (ui == null || ui.InventoryUI == null)
        {
            if (wasOpen || evaluation != null)
            {
                wasOpen = false;
                ClearAll();
            }
            return;
        }

        bool open = ui.InventoryUI.IsOpened;
        if (open != wasOpen)
        {
            wasOpen = open;
            dirty = true;
            if (!open)
            {
                ClearAll();
                return;
            }
        }

        if (!open)
        {
            return;
        }

        if (dirty)
        {
            dirty = false;
            Rebuild(ui);
        }

        if (evaluation != null)
        {
            UpdateHover(ui);
        }
    }

    private void LogDatabaseOnce()
    {
        if (loggedDatabase)
        {
            return;
        }

        AsyncAssetLoading assets = AsyncAssetLoading.Instance;
        if (assets == null || assets.recipeDatabase == null)
        {
            return;
        }

        loggedDatabase = true;
        int rawCount = assets.recipeDatabase.GetRawList()?.Length ?? 0;
        int cookingCount = assets.recipeDatabase.cookingRecipes?.Count ?? 0;
        int knownCount = SulfurSaveState.active != null &&
            SulfurSaveState.active.KNOWN_RECIPES != null
            ? SulfurSaveState.active.KNOWN_RECIPES.Count
            : 0;
        int cookingTypeCount = 0;
        int genericTypeCount = 0;
        int enchantmentTypeCount = 0;
        if (assets.recipeDatabase.cookingRecipes != null)
        {
            foreach (RecipeData recipe in assets.recipeDatabase.cookingRecipes)
            {
                if (recipe.type == RecipeData.Types.cooking)
                {
                    cookingTypeCount++;
                }
                else if (recipe.type == RecipeData.Types.generic)
                {
                    genericTypeCount++;
                }
                else if (recipe.type == RecipeData.Types.enchantment)
                {
                    enchantmentTypeCount++;
                }
            }
        }
        Plugin.Log.LogInfo("Recipe database readable: " + rawCount + " raw entries, " +
            cookingCount + " runtime entries (" + cookingTypeCount + " cooking, " +
            genericTypeCount + " generic, " + enchantmentTypeCount + " enchantment), " +
            knownCount + " known recipes. Only cooking-type entries are used.");
    }

    private void Rebuild(UIManager ui)
    {
        evaluation = null;
        lastHovered = null;

        AsyncAssetLoading assets = AsyncAssetLoading.Instance;
        if (assets == null || assets.recipeDatabase == null)
        {
            outlines.Clear();
            return;
        }

        catalog.RefreshIfNeeded(assets.recipeDatabase);

        GameManager game = GameManager.Instance;
        List<ItemSource> sources = RecipeContext.BuildSources(ui, game);
        List<ItemSource> baseHints = null;
        if (game != null && !game.IsPlayerAtChurch)
        {
            baseHints = RecipeContext.BuildBaseHintSources();
        }

        // Keep the raw base totals for tooltips. Quest reservations and vendor
        // stock only affect cooking availability, not what is physically stored.
        baseCounts.Clear();
        RecipeContext.AddBaseCounts(baseCounts, sources);
        RecipeContext.AddBaseCounts(baseCounts, baseHints);

        Dictionary<ItemId, int> questRequirements = BuildQuestRequirements();
        sources = RecipeContext.ApplyQuestReservations(sources, questRequirements);

        evaluation = RecipeEvaluator.Evaluate(
            catalog, sources, baseHints, preferredActiveRecipeName);
        evaluation.QuestItemIds = new HashSet<ItemId>(questRequirements.Keys);

        if (evaluation.HasStagedIngredients && evaluation.ActiveRecipe != null)
        {
            preferredActiveRecipeName = evaluation.ActiveRecipe.Recipe.name;
        }
        else
        {
            preferredActiveRecipeName = null;
        }

        ItemGrid stashGrid = GetOpenStashGrid(ui);
        ItemGrid cookingGrid = GetCookingGrid(ui);
        ItemGrid shopGrid = GetShopGrid(ui);
        outlines.Rebuild(evaluation, ui.PlayerBackpackGrid, stashGrid,
            cookingGrid, shopGrid, ui.InventoryUI.paperdoll);
    }

    private void UpdateHover(UIManager ui)
    {
        InventoryItem hovered = ui.InventoryUI.hoveredOrNavigatedInventoryItem;
        bool bright = false;
        bool hint = false;
        if (hovered != null && hovered.itemDefinition != null)
        {
            ItemGrid containing = hovered.ContainingGrid;
            bool quickSlot = hovered.paperdollSlot != null &&
                IsQuickSlot(hovered.paperdollSlot.exactSlot);
            bool vendorItem = containing != null && containing == GetShopGrid(ui);
            bool visible = quickSlot || vendorItem ||
                (containing != null && containing.gameObject.activeInHierarchy &&
                 (containing == ui.PlayerBackpackGrid ||
                  containing == GetOpenStashGrid(ui) ||
                  containing == GetCookingGrid(ui) ||
                  containing == GetShopGrid(ui)));
            ItemId itemId = hovered.itemDefinition.id;
            bool quest = !vendorItem &&
                evaluation.QuestItemIds.Contains(itemId);
            bright = visible && !quest && evaluation.OutlinedItemIds.Contains(itemId);
            hint = visible && !quest && !bright &&
                evaluation.HintItemIds.Contains(itemId);
        }

        if (!bright && !hint)
        {
            hovered = null;
        }

        if (hovered == lastHovered)
        {
            return;
        }

        lastHovered = hovered;
        if (hovered == null)
        {
            outlines.ApplyHover(null);
            return;
        }

        ItemId hoveredId = hovered.itemDefinition.id;
        if (bright &&
            evaluation.BestRecipeByItem.TryGetValue(hoveredId, out RecipeInfo recipe))
        {
            outlines.ApplyHover(recipe);
        }
        else if (hint &&
                 evaluation.HintRecipeByItem.TryGetValue(hoveredId, out recipe))
        {
            outlines.ApplyHover(recipe);
        }
        else
        {
            outlines.ApplyHover(null);
        }
    }

    internal bool TryGetBaseCount(ItemId itemId, out int count)
    {
        count = 0;
        return itemId.IsValid && baseCounts.TryGetValue(itemId, out count) &&
            count > 0;
    }

    /// <summary>
    /// Used by the native item-tooltip patch. Completable recipes are always
    /// eligible; incomplete previews depend on ShowMissingOnHover.
    /// </summary>
    internal bool TryGetRecipeForTooltip(
        ItemId itemId,
        out RecipeInfo recipe,
        out RecipeAvailability availability)
    {
        recipe = null;
        availability = null;
        if (evaluation == null || catalog == null)
        {
            return false;
        }

        if (!evaluation.HasStagedIngredients &&
            evaluation.HintRecipeByItem.TryGetValue(itemId, out RecipeInfo hintRecipe) &&
            evaluation.HintAvailability.TryGetValue(hintRecipe, out RecipeAvailability hintAvailability))
        {
            recipe = hintRecipe;
            availability = hintAvailability;
            return true;
        }

        return RecipeEvaluator.TryGetBestRecipeForItem(
            catalog,
            evaluation,
            itemId,
            Plugin.ShowMissingOnHover.Value,
            out recipe,
            out availability);
    }

    private static bool IsQuickSlot(InventorySlot slot)
    {
        return slot == InventorySlot.Gadget0 ||
               slot == InventorySlot.Gadget1 ||
               slot == InventorySlot.Gadget2;
    }

    private static ItemGrid GetOpenStashGrid(UIManager ui)
    {
        if (ui != null && ui.InventoryUI != null &&
            ui.InventoryUI.CurrentServiceStation is PlayerStash stash)
        {
            return stash.Grid;
        }

        return null;
    }

    private static ItemGrid GetCookingGrid(UIManager ui)
    {
        if (ui != null && ui.InventoryUI != null &&
            ui.InventoryUI.InCraftingUI)
        {
            return ui.InventoryUI.ServiceStationGrid;
        }

        return null;
    }

    private static ItemGrid GetShopGrid(UIManager ui)
    {
        if (ui != null && ui.InventoryUI != null &&
            ui.InventoryUI.InShopUI &&
            ui.InventoryUI.CurrentShopKeeper != null &&
            ui.InventoryUI.CurrentShopKeeper.Shop != null)
        {
            return ui.InventoryUI.CurrentShopKeeper.Shop.Grid;
        }

        return null;
    }

    private static Dictionary<ItemId, int> BuildQuestRequirements()
    {
        Dictionary<ItemId, int> requirements = new Dictionary<ItemId, int>();
        SulfurSaveState save = SulfurSaveState.active;
        if (save == null || save.QUESTGIVER_CURRENT_QUEST == null)
        {
            return requirements;
        }

        foreach (KeyValuePair<string, SerializableList<QuestRequirement>> pair in
                 save.QUESTGIVER_CURRENT_QUEST)
        {
            if (save.QUESTGIVER_CURRENT_QUEST_HELPED != null &&
                save.QUESTGIVER_CURRENT_QUEST_HELPED.Contains(pair.Key))
            {
                continue;
            }

            if (pair.Value == null || pair.Value.list == null)
            {
                continue;
            }

            foreach (QuestRequirement requirement in pair.Value.list)
            {
                if (requirement == null || !requirement.ItemId.IsValid ||
                    requirement.quantity <= 0)
                {
                    continue;
                }

                if (requirements.TryGetValue(requirement.ItemId, out int current))
                {
                    requirements[requirement.ItemId] = current + requirement.quantity;
                }
                else
                {
                    requirements[requirement.ItemId] = requirement.quantity;
                }
            }
        }

        return requirements;
    }

    private void ClearAll()
    {
        outlines.Clear();
        evaluation = null;
        baseCounts.Clear();
        lastHovered = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        dirty = true;
        wasOpen = false;
        catalog.Reset();
        preferredActiveRecipeName = null;
        ClearAll();
    }
}
