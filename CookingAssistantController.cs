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
    private readonly RecipeTooltipUI tooltip = new RecipeTooltipUI();

    private DiscoveryResult evaluation;
    private InventoryItem lastHovered;
    private bool dirty = true;
    private bool wasOpen;
    private bool subscribed;
    private bool loggedDatabase;
    private int lastLoggedSignature = -1;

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
        tooltip.Destroy();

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
        tooltip.Hide();

        AsyncAssetLoading assets = AsyncAssetLoading.Instance;
        if (assets == null || assets.recipeDatabase == null)
        {
            outlines.Clear();
            return;
        }

        catalog.RefreshIfNeeded(assets.recipeDatabase);

        GameManager game = GameManager.Instance;
        List<ItemSource> sources = RecipeContext.BuildSources(ui, game);
        evaluation = RecipeEvaluator.Evaluate(catalog, sources);

        ItemGrid stashGrid = GetOpenStashGrid(ui);
        outlines.Rebuild(evaluation, ui.PlayerBackpackGrid, stashGrid);

        int signature = evaluation.OutlinedItemIds.Count * 1000 + evaluation.Qualifying.Count;
        if (signature != lastLoggedSignature)
        {
            lastLoggedSignature = signature;
            Plugin.Log.LogInfo("Outlining " + evaluation.OutlinedItemIds.Count +
                " ingredient type(s) across " + evaluation.Qualifying.Count +
                " undiscovered recipe(s); " + sources.Count + " item source(s).");
        }
    }

    private void UpdateHover(UIManager ui)
    {
        InventoryItem hovered = ui.InventoryUI.hoveredOrNavigatedInventoryItem;
        if (hovered != null)
        {
            ItemGrid containing = hovered.ContainingGrid;
            bool visible = containing != null && containing.gameObject.activeInHierarchy &&
                (containing == ui.PlayerBackpackGrid || containing == GetOpenStashGrid(ui));
            bool outlined = hovered.itemDefinition != null &&
                evaluation.OutlinedItemIds.Contains(hovered.itemDefinition.id);
            bool allowHover = outlined || Plugin.ShowMissingOnHover.Value;
            if (!visible || hovered.itemDefinition == null || !allowHover)
            {
                hovered = null;
            }
        }

        if (hovered == lastHovered)
        {
            if (hovered != null)
            {
                tooltip.UpdatePosition();
            }
            return;
        }

        lastHovered = hovered;
        if (hovered == null)
        {
            outlines.ApplyHover(null);
            tooltip.Hide();
            return;
        }

        bool isOutlined = evaluation.OutlinedItemIds.Contains(hovered.itemDefinition.id);
        if (RecipeEvaluator.TryGetBestRecipeForItem(
                catalog,
                evaluation,
                hovered.itemDefinition.id,
                Plugin.ShowMissingOnHover.Value,
                out RecipeInfo recipe,
                out RecipeAvailability availability))
        {
            // Keep the normal recipe-set highlight only for items that are
            // already part of a completable recipe. Incomplete previews show
            // their missing information without recolouring the whole grid.
            outlines.ApplyHover(isOutlined ? recipe : null);
            tooltip.Show(availability);
            return;
        }

        outlines.ApplyHover(null);
        tooltip.Hide();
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

    private void ClearAll()
    {
        outlines.Clear();
        tooltip.Hide();
        evaluation = null;
        lastHovered = null;
        lastLoggedSignature = -1;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        dirty = true;
        wasOpen = false;
        catalog.Reset();
        ClearAll();
    }
}
