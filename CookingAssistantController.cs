using System;
using System.Collections.Generic;
using PerfectRandom.Sulfur.Core;
using PerfectRandom.Sulfur.Core.Items;
using PerfectRandom.Sulfur.Core.UI;
using PerfectRandom.Sulfur.Core.UI.Inventory;
using PerfectRandom.Sulfur.Core.UI.ItemDescription;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace SulfurCookingAssistant;

internal sealed class CookingAssistantController : MonoBehaviour
{
    internal static CookingAssistantController Instance { get; private set; }

    internal bool ShowBaseLocations => GameManager.Instance != null &&
        GameManager.Instance.IsPlayerAtChurch;

    private readonly RecipeCatalog catalog = new RecipeCatalog();
    private readonly RecipeOutlineRenderer outlines = new RecipeOutlineRenderer();

    private DiscoveryResult evaluation;
    private readonly Dictionary<ItemId, int> baseCounts =
        new Dictionary<ItemId, int>();
    private readonly Dictionary<ItemId, Dictionary<string, int>> baseLocations =
        new Dictionary<ItemId, Dictionary<string, int>>();
    private bool baseCountsInitialized;
    private InventoryItem lastHovered;
    private RecipeInfo lastHoverRecipe;
    private string preferredActiveRecipeName;
    private string lastTooltipRecipeName;
    private ItemDescription tooltipDescription;
    private InventoryItem tooltipInventoryItem;
    private ItemId tooltipItemId;
    private RecipeInfo tooltipRecipe;
    private RecipeInfo scrolledRecipe;
    private RecipeChoiceCategory recipeMode = RecipeChoiceCategory.Unknown;
    private float nextRecipeScrollTime;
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
                ClearBaseCounts();
            }
            return;
        }

        if (!baseCountsInitialized && SulfurSaveState.active != null)
        {
            RefreshBaseCountsFromSave();
        }

        UIManager ui = UIManager.Instance;
        if (ui == null || ui.InventoryUI == null)
        {
            if (wasOpen || evaluation != null)
            {
                wasOpen = false;
                ClearAll();
                ClearBaseCounts();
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
            UpdateRecipeTooltip();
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
        lastHoverRecipe = null;
        scrolledRecipe = null;
        recipeMode = RecipeChoiceCategory.Unknown;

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
        baseLocations.Clear();
        RecipeContext.AddBaseCounts(baseCounts, baseLocations, sources);
        RecipeContext.AddBaseCounts(baseCounts, baseLocations, baseHints);
        baseCountsInitialized = true;

        Dictionary<ItemId, int> questRequirements = BuildQuestRequirements();
        sources = RecipeContext.ApplyQuestReservations(sources, questRequirements);

        string preferredRecipeName = preferredActiveRecipeName;
        if (string.IsNullOrEmpty(preferredRecipeName))
        {
            preferredRecipeName = lastTooltipRecipeName;
        }

        evaluation = RecipeEvaluator.Evaluate(
            catalog, sources, baseHints, preferredRecipeName);
        evaluation.QuestItemIds = new HashSet<ItemId>(questRequirements.Keys);
        evaluation.QuestOutlineLimits =
            new Dictionary<ItemId, int>(questRequirements);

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
        RecipeInfo hoverRecipe = null;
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

            if (visible)
            {
                TryGetRecipeForTooltip(itemId, out hoverRecipe, out _, out _);
            }
        }

        if (!bright && !hint && hoverRecipe == null)
        {
            hovered = null;
        }

        if (hovered == lastHovered && hoverRecipe == lastHoverRecipe)
        {
            return;
        }

        lastHovered = hovered;
        lastHoverRecipe = hoverRecipe;
        if (hovered == null)
        {
            outlines.ApplyHover(null);
            return;
        }

        if (hoverRecipe != null)
        {
            outlines.ApplyHover(hoverRecipe);
        }
        else
        {
            outlines.ApplyHover(null);
        }
    }

    internal void OnTooltipShown(
        ItemDescription description,
        InventoryItem inventoryItem,
        RecipeInfo recipe)
    {
        if (description == null || inventoryItem == null ||
            inventoryItem.itemDefinition == null)
        {
            ClearTooltipContext();
            return;
        }

        ItemId itemId = inventoryItem.itemDefinition.id;
        if (!ReferenceEquals(tooltipDescription, description) ||
            tooltipItemId != itemId)
        {
            tooltipDescription = description;
            tooltipInventoryItem = inventoryItem;
            tooltipItemId = itemId;
            scrolledRecipe = null;
            recipeMode = ModeForRecipe(recipe);
            nextRecipeScrollTime = 0f;
        }

        tooltipRecipe = recipe;
        if (recipe != null && !string.IsNullOrEmpty(recipe.Recipe.name))
        {
            lastTooltipRecipeName = recipe.Recipe.name;
        }
        if (recipe == null)
        {
            scrolledRecipe = null;
            recipeMode = RecipeChoiceCategory.Unknown;
        }
    }

    private RecipeChoiceCategory ModeForRecipe(RecipeInfo recipe)
    {
        if (recipe == null || !recipe.IsKnown || evaluation == null)
        {
            return RecipeChoiceCategory.Unknown;
        }

        RecipeAvailability availability =
            RecipeEvaluator.GetAvailabilityFor(evaluation, recipe);
        return availability != null &&
            availability.MissingCompletelyUnits > 0
            ? RecipeChoiceCategory.KnownMissing
            : RecipeChoiceCategory.KnownMakeable;
    }

    private void UpdateRecipeTooltip()
    {
        if (tooltipDescription == null)
        {
            return;
        }

        if (!tooltipDescription.gameObject.activeInHierarchy)
        {
            ClearTooltipContext();
            return;
        }

        if (MiddleButtonPressed())
        {
            if (tooltipInventoryItem == null || tooltipRecipe == null ||
                evaluation == null)
            {
                return;
            }

            Plugin.Log.LogInfo("Recipe toggle requested for " +
                tooltipItemId + ".");
            ToggleRecipeMode();
            return;
        }

        if (tooltipInventoryItem == null || tooltipRecipe == null ||
            evaluation == null)
        {
            return;
        }

        if (!IsPointerOverTooltip(tooltipDescription) &&
            !IsHoveringTooltipItem())
        {
            return;
        }

        float scroll = GetScrollDelta();
        if (Mathf.Abs(scroll) < 0.01f ||
            Time.unscaledTime < nextRecipeScrollTime)
        {
            return;
        }

        nextRecipeScrollTime = Time.unscaledTime + 0.15f;
        ScrollRecipe(scroll > 0f ? -1 : 1);
    }

    private void ScrollRecipe(int direction)
    {
        List<RecipeInfo> choices = BuildActiveRecipeChoices();
        if (choices.Count < 2)
        {
            return;
        }

        int index = choices.IndexOf(tooltipRecipe);
        if (index < 0)
        {
            index = direction > 0 ? -1 : 0;
        }

        int next = index + direction;
        if (next < 0)
        {
            next = choices.Count - 1;
        }
        else if (next >= choices.Count)
        {
            next = 0;
        }

        SelectTooltipRecipe(choices[next]);
    }

    private void ToggleRecipeMode()
    {
        if (catalog == null || evaluation == null || !tooltipItemId.IsValid)
        {
            return;
        }

        RecipeChoiceCategory start = recipeMode;
        RecipeChoiceCategory targetMode = start;
        List<RecipeInfo> target = null;

        for (int i = 0; i < 3; i++)
        {
            targetMode = NextRecipeMode(targetMode);
            target = BuildModeChoices(targetMode);
            if (target.Count > 0)
            {
                break;
            }
        }

        Plugin.Log.LogInfo("Recipe toggle: " + tooltipItemId + " " +
            start + " -> " + targetMode + " (" +
            (target != null ? target.Count : 0) + " choices).");

        if (target == null || target.Count == 0 || targetMode == start)
        {
            return;
        }

        recipeMode = targetMode;
        RecipeInfo next = target.Contains(tooltipRecipe)
            ? tooltipRecipe
            : target[0];
        SelectTooltipRecipe(next);
    }

    private List<RecipeInfo> BuildActiveRecipeChoices()
    {
        if (catalog == null || evaluation == null || !tooltipItemId.IsValid)
        {
            return new List<RecipeInfo>();
        }

        List<RecipeInfo> choices = BuildModeChoices(recipeMode);
        if (choices.Count > 0 || recipeMode != RecipeChoiceCategory.Unknown)
        {
            return choices;
        }

        choices = BuildModeChoices(RecipeChoiceCategory.KnownMakeable);
        return choices.Count > 0
            ? choices
            : BuildModeChoices(RecipeChoiceCategory.KnownMissing);
    }

    private List<RecipeInfo> BuildModeChoices(RecipeChoiceCategory mode)
    {
        return RecipeEvaluator.BuildRecipeChoices(
            catalog, evaluation, tooltipItemId, mode);
    }

    private static RecipeChoiceCategory NextRecipeMode(RecipeChoiceCategory mode)
    {
        switch (mode)
        {
            case RecipeChoiceCategory.Unknown:
                return RecipeChoiceCategory.KnownMakeable;
            case RecipeChoiceCategory.KnownMakeable:
                return RecipeChoiceCategory.KnownMissing;
            default:
                return RecipeChoiceCategory.Unknown;
        }
    }

    private void SelectTooltipRecipe(RecipeInfo recipe)
    {
        if (recipe == null)
        {
            return;
        }

        scrolledRecipe = recipe;
        tooltipRecipe = recipe;
        nextRecipeScrollTime = Time.unscaledTime + 0.15f;
        RefreshTooltip();
    }

    private void RefreshTooltip()
    {
        if (tooltipDescription == null || tooltipInventoryItem == null)
        {
            return;
        }

        // Setup alone appends to the pooled description rows. Hide first so
        // OnDisable clears the previous recipe, then rebuild and show again.
        tooltipDescription.Hide();
        tooltipDescription.Setup(tooltipInventoryItem);
        tooltipDescription.Show();
    }

    private bool IsHoveringTooltipItem()
    {
        UIManager ui = UIManager.Instance;
        if (ui == null || ui.InventoryUI == null)
        {
            return false;
        }

        InventoryItem hovered = ui.InventoryUI.hoveredOrNavigatedInventoryItem;
        return hovered != null && hovered.itemDefinition != null &&
            hovered.itemDefinition.id == tooltipItemId;
    }

    private static bool IsPointerOverTooltip(ItemDescription description)
    {
        RectTransform rect = description.transform as RectTransform;
        if (rect == null)
        {
            return false;
        }

        Canvas canvas = description.GetComponentInParent<Canvas>();
        Camera camera = null;
        if (canvas != null &&
            canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            camera = canvas.worldCamera != null
                ? canvas.worldCamera
                : Camera.main;
        }
        return RectTransformUtility.RectangleContainsScreenPoint(
            rect, GetMousePosition(), camera);
    }

    private static Vector2 GetMousePosition()
    {
        if (Mouse.current != null)
        {
            return Mouse.current.position.ReadValue();
        }

        try
        {
            return Input.mousePosition;
        }
        catch
        {
            return Vector2.zero;
        }
    }

    private static float GetScrollDelta()
    {
        if (Mouse.current != null)
        {
            return Mouse.current.scroll.ReadValue().y;
        }

        try
        {
            return Input.mouseScrollDelta.y;
        }
        catch
        {
            return 0f;
        }
    }

    private static bool MiddleButtonPressed()
    {
        if (Mouse.current != null)
        {
            return Mouse.current.middleButton.wasPressedThisFrame;
        }

        try
        {
            return Input.GetMouseButtonDown(2);
        }
        catch
        {
            return false;
        }
    }

    internal bool TryGetBaseInfo(ItemId itemId, out int count, out string locations)
    {
        count = 0;
        locations = null;
        if (!itemId.IsValid || !baseCounts.TryGetValue(itemId, out count) ||
            count <= 0)
        {
            return false;
        }

        if (baseLocations.TryGetValue(
                itemId, out Dictionary<string, int> byContainer) &&
            byContainer != null && byContainer.Count > 0)
        {
            List<string> names = new List<string>(byContainer.Keys);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            List<string> parts = new List<string>();
            foreach (string name in names)
            {
                parts.Add(name + " " + byContainer[name]);
            }
            locations = string.Join(", ", parts.ToArray());
        }

        return true;
    }

    /// <summary>
    /// Used by the native item-tooltip patch. Completable recipes are always
    /// eligible; incomplete previews depend on ShowMissingOnHover.
    /// </summary>
    internal bool TryGetRecipeForTooltip(
        ItemId itemId,
        out RecipeInfo recipe,
        out RecipeAvailability availability,
        out bool isPrep)
    {
        recipe = null;
        availability = null;
        isPrep = false;
        if (evaluation == null || catalog == null)
        {
            return false;
        }

        if (scrolledRecipe != null && tooltipItemId == itemId &&
            scrolledRecipe.ItemIds.Contains(itemId))
        {
            RecipeAvailability scrolledAvailability =
                RecipeEvaluator.GetAvailabilityFor(evaluation, scrolledRecipe);
            if (scrolledAvailability != null)
            {
                recipe = scrolledRecipe;
                availability = scrolledAvailability;
                return true;
            }
        }

        if (!evaluation.HasStagedIngredients &&
            evaluation.HintRecipeByItem.TryGetValue(itemId, out RecipeInfo hintRecipe) &&
            evaluation.HintAvailability.TryGetValue(hintRecipe, out RecipeAvailability hintAvailability))
        {
            recipe = hintRecipe;
            availability = hintAvailability;
            return true;
        }

        if (!evaluation.HasStagedIngredients &&
            evaluation.PrepRecipeByItem.TryGetValue(
                itemId, out RecipeInfo prepRecipe) &&
            evaluation.PrepAvailability.TryGetValue(
                prepRecipe, out RecipeAvailability prepAvailability))
        {
            recipe = prepRecipe;
            availability = prepAvailability;
            isPrep = true;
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
        lastHovered = null;
        lastHoverRecipe = null;
        lastTooltipRecipeName = null;
        ClearTooltipContext();
    }

    private void ClearBaseCounts()
    {
        baseCounts.Clear();
        baseLocations.Clear();
        baseCountsInitialized = false;
    }

    private void RefreshBaseCountsFromSave()
    {
        baseCounts.Clear();
        baseLocations.Clear();
        baseCountsInitialized = false;
        if (SulfurSaveState.active == null)
        {
            return;
        }

        List<ItemSource> sources = RecipeContext.BuildBaseHintSources();
        RecipeContext.AddBaseCounts(baseCounts, baseLocations, sources);
        baseCountsInitialized = true;
    }

    private void ClearTooltipContext()
    {
        tooltipDescription = null;
        tooltipInventoryItem = null;
        tooltipItemId = ItemId.None;
        tooltipRecipe = null;
        scrolledRecipe = null;
        recipeMode = RecipeChoiceCategory.Unknown;
        nextRecipeScrollTime = 0f;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        dirty = true;
        wasOpen = false;
        catalog.Reset();
        preferredActiveRecipeName = null;
        ClearAll();
        RefreshBaseCountsFromSave();
    }
}
