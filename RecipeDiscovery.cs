using System;
using System.Collections.Generic;
using System.Text;
using PerfectRandom.Sulfur.Core;
using PerfectRandom.Sulfur.Core.Items;
using PerfectRandom.Sulfur.Core.Units;
using PerfectRandom.Sulfur.Core.UI;
using PerfectRandom.Sulfur.Core.UI.Inventory;
using UnityEngine;

namespace SulfurCookingAssistant;

internal enum RecipeChoiceCategory
{
    Unknown,
    KnownMakeable,
    KnownMissing
}

internal sealed class RecipeInfo
{
    internal RecipeData Recipe;
    internal string ProductName;
    internal int QuantityCreated;
    internal bool IsKnown;
    internal List<IngredientDefinition> Required;
    internal HashSet<ItemId> ItemIds;
}

internal sealed class IngredientAvailability
{
    internal ItemId ItemId;
    internal string Name;
    internal int Required;
    internal int InInventory;
    internal int InCookingStation;
    internal string CookingStationName;
    internal int InVendor;
    internal string VendorName;
    internal readonly Dictionary<string, int> InBaseContainers =
        new Dictionary<string, int>();
    internal readonly Dictionary<string, int> InContainers = new Dictionary<string, int>();

    internal int Total
    {
        get
        {
            int total = InInventory + InCookingStation + InVendor + InBaseTotal;
            foreach (int amount in InContainers.Values)
            {
                total += amount;
            }
            return total;
        }
    }

    internal int InBaseTotal
    {
        get
        {
            int total = 0;
            foreach (int amount in InBaseContainers.Values)
            {
                total += amount;
            }
            return total;
        }
    }

    internal int MissingFromInventory => Mathf.Max(0, Required - InInventory);
    internal int MissingCompletely => Mathf.Max(0, Required - Total);
}

internal sealed class RecipeAvailability
{
    internal RecipeInfo Recipe;
    internal List<IngredientAvailability> Ingredients;
    internal bool FullyInInventory;
    internal int MissingFromInventoryUnits;
    internal int MissingCompletelyUnits;
}

internal sealed class ItemSource
{
    internal string Name;
    internal bool IsInventory;
    internal bool IsStaged;
    internal bool IsVendor;
    internal bool IsBase;
    internal ItemGrid Grid;
    internal readonly Dictionary<ItemId, int> Counts = new Dictionary<ItemId, int>();

    internal void Add(ItemId id, int amount)
    {
        if (!id.IsValid || amount <= 0)
        {
            return;
        }

        if (Counts.TryGetValue(id, out int current))
        {
            Counts[id] = current + amount;
        }
        else
        {
            Counts[id] = amount;
        }
    }
}

internal sealed class DiscoveryResult
{
    internal List<RecipeInfo> Qualifying = new List<RecipeInfo>();
    internal HashSet<ItemId> OutlinedItemIds = new HashSet<ItemId>();
    internal Dictionary<ItemId, RecipeInfo> BestRecipeByItem = new Dictionary<ItemId, RecipeInfo>();
    internal Dictionary<RecipeInfo, RecipeAvailability> Availability =
        new Dictionary<RecipeInfo, RecipeAvailability>();
    internal List<ItemSource> Sources = new List<ItemSource>();
    internal ItemSource StagedSource;
    internal RecipeInfo ActiveRecipe;
    internal bool HasStagedIngredients;
    internal HashSet<ItemId> HintItemIds = new HashSet<ItemId>();
    internal Dictionary<ItemId, RecipeInfo> HintRecipeByItem =
        new Dictionary<ItemId, RecipeInfo>();
    internal Dictionary<RecipeInfo, RecipeAvailability> HintAvailability =
        new Dictionary<RecipeInfo, RecipeAvailability>();
    internal HashSet<ItemId> QuestItemIds = new HashSet<ItemId>();
    internal Dictionary<ItemId, int> QuestOutlineLimits =
        new Dictionary<ItemId, int>();
    internal Dictionary<ItemId, int> OutlineLimits = new Dictionary<ItemId, int>();
    internal HashSet<ItemId> KnownOutlineItemIds = new HashSet<ItemId>();
    internal Dictionary<ItemId, int> KnownOutlineLimits =
        new Dictionary<ItemId, int>();
    internal HashSet<ItemId> PrepItemIds = new HashSet<ItemId>();
    internal Dictionary<ItemId, int> PrepLimits =
        new Dictionary<ItemId, int>();
    internal Dictionary<ItemId, RecipeInfo> PrepRecipeByItem =
        new Dictionary<ItemId, RecipeInfo>();
    internal Dictionary<RecipeInfo, RecipeAvailability> PrepAvailability =
        new Dictionary<RecipeInfo, RecipeAvailability>();
    internal HashSet<RecipeInfo> PrepRecipes = new HashSet<RecipeInfo>();
    internal Dictionary<ItemId, RecipeInfo> KnownRecipeByItem =
        new Dictionary<ItemId, RecipeInfo>();
    internal Dictionary<ItemId, RecipeInfo> KnownFallbackRecipeByItem =
        new Dictionary<ItemId, RecipeInfo>();
    internal HashSet<ItemId> VendorKnownItemIds = new HashSet<ItemId>();
    internal Dictionary<ItemId, int> VendorKnownLimits =
        new Dictionary<ItemId, int>();
    internal Dictionary<ItemId, RecipeInfo> VendorKnownRecipeByItem =
        new Dictionary<ItemId, RecipeInfo>();
}

/// <summary>
/// Runtime view of the full cooking recipe database. The game keeps locked
/// recipes in memory; only <see cref="RecipeData.IsLearned"/> changes.
/// </summary>
internal sealed class RecipeCatalog
{
    private RecipeDatabase database;
    private int cachedRecipeCount = -1;
    private int cachedKnownCount = -1;

    internal readonly List<RecipeInfo> Undiscovered = new List<RecipeInfo>();
    internal readonly List<RecipeInfo> Known = new List<RecipeInfo>();
    internal readonly Dictionary<ItemId, List<RecipeInfo>> ByIngredient =
        new Dictionary<ItemId, List<RecipeInfo>>();
    internal readonly Dictionary<ItemId, List<RecipeInfo>> KnownByProduct =
        new Dictionary<ItemId, List<RecipeInfo>>();

    internal void RefreshIfNeeded(RecipeDatabase current)
    {
        if (current == null || SulfurSaveState.active == null ||
            SulfurSaveState.active.KNOWN_RECIPES == null)
        {
            Clear();
            return;
        }

        int knownCount = SulfurSaveState.active.KNOWN_RECIPES.Count;
        if (ReferenceEquals(database, current) &&
            cachedRecipeCount == current.Count &&
            cachedKnownCount == knownCount)
        {
            return;
        }

        database = current;
        cachedRecipeCount = current.Count;
        cachedKnownCount = knownCount;
        Undiscovered.Clear();
        Known.Clear();
        ByIngredient.Clear();
        KnownByProduct.Clear();

        HashSet<string> seen = new HashSet<string>();
        foreach (RecipeData recipe in EnumerateRecipes(current))
        {
            if (recipe.id == RecipeId.None || recipe.createsItem == ItemId.None)
            {
                continue;
            }
            if (!recipe.canBeCrafted || recipe.itemsNeeded == null || recipe.itemsNeeded.Count == 0)
            {
                continue;
            }

            string key = string.IsNullOrEmpty(recipe.name)
                ? recipe.id.value + ":" + recipe.createsItem.value
                : recipe.name;
            if (!seen.Add(key))
            {
                continue;
            }

            Dictionary<ItemId, int> aggregated = new Dictionary<ItemId, int>();
            foreach (IngredientDefinition ingredient in recipe.itemsNeeded)
            {
                if (!ingredient.item.IsValid)
                {
                    continue;
                }

                int quantity = Mathf.Max(1, ingredient.quantity);
                if (aggregated.TryGetValue(ingredient.item, out int currentQuantity))
                {
                    aggregated[ingredient.item] = currentQuantity + quantity;
                }
                else
                {
                    aggregated[ingredient.item] = quantity;
                }
            }

            if (aggregated.Count == 0)
            {
                continue;
            }

            bool learned = recipe.IsLearned;
            RecipeInfo info = new RecipeInfo
            {
                Recipe = recipe,
                ProductName = ProductNameOf(recipe),
                QuantityCreated = Mathf.Max(1, recipe.quantityCreated),
                IsKnown = learned,
                Required = new List<IngredientDefinition>(),
                ItemIds = new HashSet<ItemId>()
            };

            foreach (KeyValuePair<ItemId, int> pair in aggregated)
            {
                info.Required.Add(new IngredientDefinition
                {
                    item = pair.Key,
                    quantity = pair.Value
                });
                info.ItemIds.Add(pair.Key);
            }

            if (learned)
            {
                Known.Add(info);
                if (!KnownByProduct.TryGetValue(
                        recipe.createsItem, out List<RecipeInfo> products))
                {
                    products = new List<RecipeInfo>();
                    KnownByProduct[recipe.createsItem] = products;
                }
                products.Add(info);
                continue;
            }

            Undiscovered.Add(info);
            foreach (ItemId itemId in info.ItemIds)
            {
                if (!ByIngredient.TryGetValue(itemId, out List<RecipeInfo> recipes))
                {
                    recipes = new List<RecipeInfo>();
                    ByIngredient[itemId] = recipes;
                }
                recipes.Add(info);
            }
        }

        Plugin.Log.LogDebug("Recipe catalog: " + Undiscovered.Count +
            " undiscovered cooking recipes from " + cachedRecipeCount + " raw entries.");
    }

    private static IEnumerable<RecipeData> EnumerateRecipes(RecipeDatabase db)
    {
        if (db.cookingRecipes != null && db.cookingRecipes.Count > 0)
        {
            foreach (RecipeData recipe in db.cookingRecipes)
            {
                if (recipe.type == RecipeData.Types.cooking)
                {
                    yield return recipe;
                }
            }
            yield break;
        }

        RecipeData[] raw = db.GetRawList();
        if (raw == null)
        {
            yield break;
        }

        foreach (RecipeData recipe in raw)
        {
            if (recipe.type == RecipeData.Types.cooking)
            {
                yield return recipe;
            }
        }
    }

    private static string ProductNameOf(RecipeData recipe)
    {
        return RecipeEvaluator.ItemNameOf(recipe.createsItem);
    }

    internal void Reset()
    {
        Clear();
    }

    private void Clear()
    {
        database = null;
        cachedRecipeCount = -1;
        cachedKnownCount = -1;
        Undiscovered.Clear();
        Known.Clear();
        ByIngredient.Clear();
        KnownByProduct.Clear();
    }
}

internal static class RecipeEvaluator
{
    private static readonly Dictionary<ItemId, string> itemLabels =
        new Dictionary<ItemId, string>();
    private static HashSet<ItemId> duplicateDisplayNames;
    private static bool duplicateDisplayNamesScanned;

    internal static DiscoveryResult Evaluate(
        RecipeCatalog catalog,
        List<ItemSource> sources,
        List<ItemSource> baseHintSources = null,
        string preferredActiveRecipeName = null)
    {
        DiscoveryResult result = new DiscoveryResult
        {
            Sources = sources
        };

        if (catalog == null || sources == null || sources.Count == 0)
        {
            return result;
        }

        Dictionary<ItemId, int> totals = BuildTotals(sources);

        foreach (RecipeInfo recipe in catalog.Undiscovered)
        {
            if (!IsComplete(recipe, totals))
            {
                continue;
            }

            RecipeAvailability availability = BuildAvailability(recipe, sources);
            result.Qualifying.Add(recipe);
            result.Availability[recipe] = availability;

            foreach (ItemId itemId in recipe.ItemIds)
            {
                result.OutlinedItemIds.Add(itemId);
                if (!result.BestRecipeByItem.TryGetValue(itemId, out RecipeInfo current) ||
                    IsBetter(availability, recipe, result.Availability[current], current))
                {
                    result.BestRecipeByItem[itemId] = recipe;
                }
            }
        }

        // Ingredients already placed in the pot/stove tell us which unknown
        // recipe the player is currently assembling. In that mode only that
        // recipe's compatible items are outlined.
        ItemSource staged = null;
        foreach (ItemSource source in sources)
        {
            if (source.IsStaged && source.Counts.Count > 0)
            {
                staged = source;
                break;
            }
        }

        if (staged != null)
        {
            result.HasStagedIngredients = true;
            result.StagedSource = staged;
            List<RecipeInfo> compatible = FindCompatibleRecipes(catalog, staged);
            result.OutlinedItemIds.Clear();
            result.BestRecipeByItem.Clear();

            RecipeInfo active = FindActiveRecipe(
                result, compatible, preferredActiveRecipeName);
            if (active != null)
            {
                result.ActiveRecipe = active;

                // Keep outlining the active recipe while ingredients are
                // added one by one. Missing ingredients still appear in the
                // tooltip, but the owned remaining ingredients stay outlined.
                foreach (ItemId itemId in active.ItemIds)
                {
                    result.OutlinedItemIds.Add(itemId);
                    result.BestRecipeByItem[itemId] = active;
                }

                // Only the amount still missing from the pot should be
                // outlined in the backpack/storage. Extra copies are not part
                // of the current recipe.
                foreach (IngredientDefinition requirement in active.Required)
                {
                    int required = Mathf.Max(1, requirement.quantity);
                    staged.Counts.TryGetValue(requirement.item,
                        out int stagedCount);
                    result.OutlineLimits[requirement.item] =
                        Mathf.Max(0, required - stagedCount);
                }
            }

            RecipeAvailability activeAvailability = active != null
                ? GetAvailability(result, active)
                : null;
            Plugin.Log.LogInfo("Pot focus: staged=" +
                FormatCounts(staged.Counts) +
                "; compatible=" + compatible.Count +
                "; preferred=" + (preferredActiveRecipeName ?? "-") +
                "; active=" + (active != null ? active.Recipe.name : "-") +
                "; missing=" +
                (activeAvailability != null
                    ? activeAvailability.MissingCompletelyUnits
                    : -1) +
                "; outlined=" + FormatItemIds(result.OutlinedItemIds) +
                "; limits=" + FormatLimits(result.OutlineLimits));

            // Known dishes that are also compatible with the pot get a second,
            // dimmer hint tier for the ingredients still needed. They remain
            // visible even if some of those ingredients are not owned yet.
            foreach (RecipeInfo known in catalog.Known)
            {
                if (!MatchesStaged(known, staged))
                {
                    continue;
                }

                RecipeAvailability availability = GetAvailability(result, known);
                foreach (IngredientDefinition requirement in known.Required)
                {
                    ItemId itemId = requirement.item;
                    int required = Mathf.Max(1, requirement.quantity);
                    staged.Counts.TryGetValue(itemId, out int stagedCount);
                    int remaining = Mathf.Max(0, required - stagedCount);

                    if (!result.OutlinedItemIds.Contains(itemId))
                    {
                        result.KnownOutlineItemIds.Add(itemId);
                        if (remaining > 0 &&
                            (!result.KnownOutlineLimits.TryGetValue(
                                 itemId, out int currentLimit) ||
                             remaining > currentLimit))
                        {
                            result.KnownOutlineLimits[itemId] = remaining;
                        }

                        if (!result.KnownRecipeByItem.TryGetValue(
                                itemId, out RecipeInfo currentKnown) ||
                            IsBetter(availability, known,
                                result.Availability[currentKnown], currentKnown))
                        {
                            result.KnownRecipeByItem[itemId] = known;
                        }
                    }
                }
            }
        }

        // Known recipes are a fallback for items that are not part of any
        // undiscovered recipe. Incomplete known recipes are included so items
        // whose only recipes are already learned still show a guide.
        if (!result.HasStagedIngredients)
        {
            foreach (RecipeInfo known in catalog.Known)
            {
                RecipeAvailability availability = GetAvailability(result, known);
                foreach (ItemId itemId in known.ItemIds)
                {
                    if (!result.KnownFallbackRecipeByItem.TryGetValue(
                            itemId, out RecipeInfo current) ||
                        IsBetter(availability, known,
                            result.Availability[current], current))
                    {
                        result.KnownFallbackRecipeByItem[itemId] = known;
                    }
                }
            }
        }

        // Known dishes that need goods from the currently open vendor get a
        // dim shop-specific outline on the vendor grid.
        if (!result.HasStagedIngredients)
        {
            ItemSource vendor = null;
            foreach (ItemSource source in sources)
            {
                if (source.IsVendor && source.Counts.Count > 0)
                {
                    vendor = source;
                    break;
                }
            }

            if (vendor != null)
            {
                foreach (RecipeInfo known in catalog.Known)
                {
                    if (!IsComplete(known, totals))
                    {
                        continue;
                    }

                    RecipeAvailability availability =
                        GetAvailability(result, known);
                    foreach (IngredientDefinition requirement in known.Required)
                    {
                        ItemId itemId = requirement.item;
                        if (!vendor.Counts.TryGetValue(itemId, out int vendorCount) ||
                            vendorCount <= 0)
                        {
                            continue;
                        }

                        int required = Mathf.Max(1, requirement.quantity);
                        totals.TryGetValue(itemId, out int ownedTotal);
                        int ownedWithoutVendor = Mathf.Max(0, ownedTotal - vendorCount);
                        if (ownedWithoutVendor >= required)
                        {
                            continue;
                        }

                        int remaining = required - ownedWithoutVendor;
                        result.VendorKnownItemIds.Add(itemId);
                        if (!result.VendorKnownLimits.TryGetValue(
                                itemId, out int currentLimit) ||
                            remaining > currentLimit)
                        {
                            result.VendorKnownLimits[itemId] = remaining;
                        }

                        if (!result.VendorKnownRecipeByItem.TryGetValue(
                                itemId, out RecipeInfo currentKnown) ||
                            IsBetter(availability, known,
                                result.Availability[currentKnown], currentKnown))
                        {
                            result.VendorKnownRecipeByItem[itemId] = known;
                        }
                    }
                }
            }
        }

        // While away from the base, show a dim hint for ingredients that would
        // complete an unknown recipe if the player returned to their base
        // storage. These are not currently available, so they must not use the
        // normal bright outline.
        if (!result.HasStagedIngredients &&
            baseHintSources != null && baseHintSources.Count > 0)
        {
            List<ItemSource> combined = new List<ItemSource>(sources);
            combined.AddRange(baseHintSources);
            Dictionary<ItemId, int> combinedTotals = BuildTotals(combined);
            HashSet<RecipeInfo> currentComplete = new HashSet<RecipeInfo>(result.Qualifying);

            foreach (RecipeInfo recipe in catalog.Undiscovered)
            {
                if (currentComplete.Contains(recipe) ||
                    !IsComplete(recipe, combinedTotals))
                {
                    continue;
                }

                RecipeAvailability availability = BuildAvailability(recipe, combined);
                result.HintAvailability[recipe] = availability;
                foreach (ItemId itemId in recipe.ItemIds)
                {
                    if (result.OutlinedItemIds.Contains(itemId))
                    {
                        continue;
                    }

                    result.HintItemIds.Add(itemId);
                    if (!result.HintRecipeByItem.TryGetValue(itemId, out RecipeInfo current) ||
                        IsBetterForMissing(availability, recipe,
                            result.HintAvailability[current], current))
                    {
                        result.HintRecipeByItem[itemId] = recipe;
                    }
                }
            }
        }

        if (!result.HasStagedIngredients && result.Qualifying.Count == 0)
        {
            BuildPrepHints(catalog, result, totals);
        }

        return result;
    }

    private sealed class PrepLeaf
    {
        internal ItemId Item;
        internal int Amount;
        internal RecipeInfo Consumer;
    }

    /// <summary>
    /// When no undiscovered recipe can currently be cooked, recursively plan
    /// missing intermediate ingredients through known recipes. Leaf ingredients
    /// that are already available are collected for the purple prep outlines.
    /// </summary>
    private static void BuildPrepHints(
        RecipeCatalog catalog,
        DiscoveryResult result,
        Dictionary<ItemId, int> totals)
    {
        Dictionary<ItemId, int> requirements = new Dictionary<ItemId, int>();

        foreach (RecipeInfo main in catalog.Undiscovered)
        {
            bool hasMissing = false;
            bool canAttempt = true;
            foreach (IngredientDefinition requirement in main.Required)
            {
                totals.TryGetValue(requirement.item, out int owned);
                if (owned >= requirement.quantity)
                {
                    continue;
                }

                hasMissing = true;
                if (!catalog.KnownByProduct.ContainsKey(requirement.item))
                {
                    canAttempt = false;
                    break;
                }
            }

            if (!hasMissing || !canAttempt)
            {
                continue;
            }

            // Reserve the main recipe's owned ingredients so prep planning
            // cannot spend items that the main recipe itself needs.
            Dictionary<ItemId, int> available =
                new Dictionary<ItemId, int>(totals);
            Reserve(available, main.Required);

            List<PrepLeaf> leaves = new List<PrepLeaf>();
            HashSet<RecipeInfo> path = new HashSet<RecipeInfo>();
            bool eligible = true;
            foreach (IngredientDefinition requirement in main.Required)
            {
                totals.TryGetValue(requirement.item, out int owned);
                int missing = Mathf.Max(0, requirement.quantity - owned);
                if (missing <= 0)
                {
                    continue;
                }

                if (!TryPlanMissing(
                        catalog, requirement.item, missing, available, path,
                        leaves, null, 0))
                {
                    eligible = false;
                    break;
                }
            }

            if (!eligible)
            {
                continue;
            }

            foreach (PrepLeaf leaf in leaves)
            {
                int amount = Mathf.Max(0, leaf.Amount);
                if (amount <= 0)
                {
                    continue;
                }

                if (requirements.TryGetValue(leaf.Item, out int current))
                {
                    requirements[leaf.Item] = current + amount;
                }
                else
                {
                    requirements[leaf.Item] = amount;
                }

                if (leaf.Consumer != null)
                {
                    if (!result.PrepRecipeByItem.ContainsKey(leaf.Item))
                    {
                        result.PrepRecipeByItem[leaf.Item] = leaf.Consumer;
                    }
                    result.PrepAvailability[leaf.Consumer] =
                        GetAvailability(result, leaf.Consumer);
                    result.PrepRecipes.Add(leaf.Consumer);
                }
            }
        }

        if (requirements.Count == 0)
        {
            return;
        }

        foreach (KeyValuePair<ItemId, int> pair in requirements)
        {
            result.PrepItemIds.Add(pair.Key);
            result.PrepLimits[pair.Key] = pair.Value;
        }
    }

    private static void Reserve(
        Dictionary<ItemId, int> available,
        List<IngredientDefinition> required)
    {
        foreach (IngredientDefinition requirement in required)
        {
            if (!available.TryGetValue(
                    requirement.item, out int owned) || owned <= 0)
            {
                continue;
            }

            int needed = Mathf.Max(1, requirement.quantity);
            available[requirement.item] = Mathf.Max(0, owned - needed);
        }
    }

    private static bool TryPlanMissing(
        RecipeCatalog catalog,
        ItemId item,
        int needed,
        Dictionary<ItemId, int> available,
        HashSet<RecipeInfo> path,
        List<PrepLeaf> leaves,
        RecipeInfo consumer,
        int depth)
    {
        if (needed <= 0)
        {
            return true;
        }
        if (depth > 16)
        {
            return false;
        }

        Dictionary<ItemId, int> baseAvailable =
            new Dictionary<ItemId, int>(available);
        List<PrepLeaf> baseLeaves = new List<PrepLeaf>(leaves);

        int owned = baseAvailable.TryGetValue(item, out int have) ? have : 0;
        int use = Math.Min(owned, needed);
        if (use > 0)
        {
            baseAvailable[item] = owned - use;
            baseLeaves.Add(new PrepLeaf
            {
                Item = item,
                Amount = use,
                Consumer = consumer
            });
        }

        int missing = needed - use;
        if (missing <= 0)
        {
            Commit(available, baseAvailable);
            Commit(leaves, baseLeaves);
            return true;
        }

        if (!catalog.KnownByProduct.TryGetValue(
                item, out List<RecipeInfo> options) ||
            options == null || options.Count == 0)
        {
            return false;
        }

        List<RecipeInfo> ordered = new List<RecipeInfo>(options);
        ordered.Sort((a, b) =>
        {
            int quantity = b.QuantityCreated.CompareTo(a.QuantityCreated);
            return quantity != 0
                ? quantity
                : a.Required.Count.CompareTo(b.Required.Count);
        });

        foreach (RecipeInfo option in ordered)
        {
            if (option == null || path.Contains(option))
            {
                continue;
            }

            int crafts = (missing + option.QuantityCreated - 1) /
                option.QuantityCreated;
            Dictionary<ItemId, int> trialAvailable =
                new Dictionary<ItemId, int>(baseAvailable);
            List<PrepLeaf> trialLeaves = new List<PrepLeaf>(baseLeaves);
            HashSet<RecipeInfo> trialPath = new HashSet<RecipeInfo>(path);
            trialPath.Add(option);

            if (PlanRecipe(
                    catalog, option, crafts, trialAvailable, trialPath,
                    trialLeaves, depth + 1))
            {
                Commit(available, trialAvailable);
                Commit(leaves, trialLeaves);
                return true;
            }
        }

        return false;
    }

    private static bool PlanRecipe(
        RecipeCatalog catalog,
        RecipeInfo recipe,
        int crafts,
        Dictionary<ItemId, int> available,
        HashSet<RecipeInfo> path,
        List<PrepLeaf> leaves,
        int depth)
    {
        foreach (IngredientDefinition requirement in recipe.Required)
        {
            int needed = Mathf.Max(1, requirement.quantity) * crafts;
            if (!TryPlanMissing(
                    catalog, requirement.item, needed, available, path,
                    leaves, recipe, depth))
            {
                return false;
            }
        }

        return true;
    }

    private static void Commit(
        Dictionary<ItemId, int> target,
        Dictionary<ItemId, int> source)
    {
        target.Clear();
        foreach (KeyValuePair<ItemId, int> pair in source)
        {
            target[pair.Key] = pair.Value;
        }
    }

    private static void Commit(
        List<PrepLeaf> target,
        List<PrepLeaf> source)
    {
        target.Clear();
        target.AddRange(source);
    }

    private static Dictionary<ItemId, int> BuildTotals(List<ItemSource> sources)
    {
        Dictionary<ItemId, int> totals = new Dictionary<ItemId, int>();
        foreach (ItemSource source in sources)
        {
            foreach (KeyValuePair<ItemId, int> pair in source.Counts)
            {
                if (totals.TryGetValue(pair.Key, out int current))
                {
                    totals[pair.Key] = current + pair.Value;
                }
                else
                {
                    totals[pair.Key] = pair.Value;
                }
            }
        }
        return totals;
    }

    private static bool IsComplete(RecipeInfo recipe, Dictionary<ItemId, int> totals)
    {
        foreach (IngredientDefinition requirement in recipe.Required)
        {
            if (!totals.TryGetValue(requirement.item, out int owned) ||
                owned < requirement.quantity)
            {
                return false;
            }
        }
        return true;
    }

    private static List<RecipeInfo> FindCompatibleRecipes(
        RecipeCatalog catalog,
        ItemSource staged)
    {
        List<RecipeInfo> compatible = new List<RecipeInfo>();
        foreach (RecipeInfo recipe in catalog.Undiscovered)
        {
            if (MatchesStaged(recipe, staged))
            {
                compatible.Add(recipe);
            }
        }
        return compatible;
    }

    private static RecipeInfo FindActiveRecipe(
        DiscoveryResult result,
        List<RecipeInfo> compatible,
        string preferredRecipeName)
    {
        if (compatible.Count == 0)
        {
            return null;
        }

        RecipeInfo preferred = null;
        RecipeInfo best = null;
        RecipeAvailability bestAvailability = null;
        foreach (RecipeInfo recipe in compatible)
        {
            RecipeAvailability availability = GetAvailability(result, recipe);
            if (preferred == null && !string.IsNullOrEmpty(preferredRecipeName) &&
                string.Equals(recipe.Recipe.name, preferredRecipeName,
                    StringComparison.Ordinal))
            {
                preferred = recipe;
            }

            if (best == null || IsBetterForMissing(availability, recipe,
                    bestAvailability, best))
            {
                best = recipe;
                bestAvailability = availability;
            }
        }

        // A completable recipe wins. If none is complete, keep the recipe the
        // player was already working on for stable tooltip information.
        if (preferred != null)
        {
            RecipeAvailability preferredAvailability = GetAvailability(result, preferred);
            if (preferredAvailability.MissingCompletelyUnits == 0)
            {
                return preferred;
            }
            if (bestAvailability != null &&
                bestAvailability.MissingCompletelyUnits == 0)
            {
                return best;
            }
            return preferred;
        }

        return best;
    }

    private static bool MatchesStaged(RecipeInfo recipe, ItemSource staged)
    {
        foreach (KeyValuePair<ItemId, int> pair in staged.Counts)
        {
            bool found = false;
            foreach (IngredientDefinition requirement in recipe.Required)
            {
                if (requirement.item == pair.Key)
                {
                    if (pair.Value > Mathf.Max(1, requirement.quantity))
                    {
                        return false;
                    }
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns the best recipe that uses this item. Complete undiscovered
    /// recipes win first. When <paramref name="includeIncomplete"/> is true,
    /// incomplete undiscovered recipes, including unlearned variants, come
    /// next, followed by shopping hints and finally known recipes.
    /// </summary>
    internal static bool TryGetBestRecipeForItem(
        RecipeCatalog catalog,
        DiscoveryResult result,
        ItemId itemId,
        bool includeIncomplete,
        out RecipeInfo recipe,
        out RecipeAvailability availability)
    {
        recipe = null;
        availability = null;
        if (result == null || !itemId.IsValid)
        {
            return false;
        }

        if (result.HasStagedIngredients)
        {
            if (result.ActiveRecipe != null &&
                result.ActiveRecipe.ItemIds.Contains(itemId))
            {
                recipe = result.ActiveRecipe;
                availability = GetAvailability(result, result.ActiveRecipe);
                return true;
            }

            if (result.KnownRecipeByItem.TryGetValue(itemId, out RecipeInfo known) &&
                result.Availability.TryGetValue(known, out RecipeAvailability knownAvailability))
            {
                recipe = known;
                availability = knownAvailability;
                return true;
            }

            return false;
        }

        if (result.BestRecipeByItem.TryGetValue(itemId, out RecipeInfo completeRecipe) &&
            result.Availability.TryGetValue(completeRecipe, out RecipeAvailability completeAvailability))
        {
            recipe = completeRecipe;
            availability = completeAvailability;
            return true;
        }

        RecipeInfo knownFallback = null;
        RecipeAvailability knownFallbackAvailability = null;
        bool hasKnownFallback = result.KnownFallbackRecipeByItem.TryGetValue(
                itemId, out knownFallback) &&
            result.Availability.TryGetValue(
                knownFallback, out knownFallbackAvailability);

        // Every unlearned recipe counts as undiscovered, including ingredient
        // variants of a dish the player already knows.
        if (includeIncomplete && catalog != null &&
            catalog.ByIngredient.TryGetValue(itemId, out List<RecipeInfo> candidates) &&
            candidates != null && candidates.Count > 0)
        {
            RecipeInfo best = null;
            RecipeAvailability bestAvailability = null;
            foreach (RecipeInfo candidate in candidates)
            {
                RecipeAvailability candidateAvailability = GetAvailability(result, candidate);
                if (candidateAvailability == null)
                {
                    continue;
                }

                if (best == null || IsBetterForMissing(candidateAvailability, candidate,
                        bestAvailability, best))
                {
                    best = candidate;
                    bestAvailability = candidateAvailability;
                }
            }

            if (best != null)
            {
                recipe = best;
                availability = bestAvailability;
                return true;
            }
        }

        if (result.VendorKnownRecipeByItem.TryGetValue(
                itemId, out RecipeInfo vendorKnown) &&
            result.Availability.TryGetValue(vendorKnown, out RecipeAvailability vendorAvailability))
        {
            recipe = vendorKnown;
            availability = vendorAvailability;
            return true;
        }

        if (hasKnownFallback)
        {
            recipe = knownFallback;
            availability = knownFallbackAvailability;
            return true;
        }

        return false;
    }

    internal static RecipeAvailability GetAvailabilityFor(
        DiscoveryResult result,
        RecipeInfo recipe)
    {
        if (result == null || recipe == null)
        {
            return null;
        }

        return GetAvailability(result, recipe);
    }

    internal static List<RecipeInfo> BuildRecipeChoices(
        RecipeCatalog catalog,
        DiscoveryResult result,
        ItemId itemId,
        RecipeChoiceCategory category)
    {
        List<RecipeInfo> choices = new List<RecipeInfo>();
        if (catalog == null || result == null || !itemId.IsValid)
        {
            return choices;
        }

        ItemSource staged = result.HasStagedIngredients
            ? result.StagedSource
            : null;

        if (category == RecipeChoiceCategory.Unknown)
        {
            if (catalog.ByIngredient.TryGetValue(
                    itemId, out List<RecipeInfo> candidates) &&
                candidates != null)
            {
                foreach (RecipeInfo candidate in candidates)
                {
                    if (staged != null && !MatchesStaged(candidate, staged))
                    {
                        continue;
                    }

                    if (GetAvailability(result, candidate) != null)
                    {
                        choices.Add(candidate);
                    }
                }
            }
        }
        else
        {
            foreach (RecipeInfo known in catalog.Known)
            {
                if (!known.ItemIds.Contains(itemId) ||
                    (staged != null && !MatchesStaged(known, staged)))
                {
                    continue;
                }

                RecipeAvailability availability = GetAvailability(result, known);
                if (availability == null)
                {
                    continue;
                }

                bool makeable = availability.MissingCompletelyUnits == 0;
                if (category == RecipeChoiceCategory.KnownMakeable && !makeable)
                {
                    continue;
                }
                if (category == RecipeChoiceCategory.KnownMissing && makeable)
                {
                    continue;
                }

                choices.Add(known);
            }
        }

        choices.Sort((a, b) =>
        {
            RecipeAvailability aAvailability = GetAvailability(result, a);
            RecipeAvailability bAvailability = GetAvailability(result, b);
            return CompareRecipeChoices(aAvailability, a, bAvailability, b);
        });
        return choices;
    }

    private static int CompareRecipeChoices(
        RecipeAvailability candidateAvailability,
        RecipeInfo candidate,
        RecipeAvailability currentAvailability,
        RecipeInfo current)
    {
        int candidateScore = MissingScore(candidateAvailability, candidate);
        int currentScore = MissingScore(currentAvailability, current);
        if (candidateScore != currentScore)
        {
            return candidateScore.CompareTo(currentScore);
        }

        if (candidate.QuantityCreated != current.QuantityCreated)
        {
            return current.QuantityCreated.CompareTo(candidate.QuantityCreated);
        }

        return string.Compare(candidate.Recipe.name, current.Recipe.name,
            StringComparison.OrdinalIgnoreCase);
    }

    private static RecipeAvailability GetAvailability(DiscoveryResult result, RecipeInfo recipe)
    {
        if (result.Availability.TryGetValue(recipe, out RecipeAvailability availability))
        {
            return availability;
        }

        availability = BuildAvailability(recipe, result.Sources);
        result.Availability[recipe] = availability;
        return availability;
    }

    private static bool IsBetterForMissing(
        RecipeAvailability candidateAvailability,
        RecipeInfo candidate,
        RecipeAvailability currentAvailability,
        RecipeInfo current)
    {
        int candidateScore = MissingScore(candidateAvailability, candidate);
        int currentScore = MissingScore(currentAvailability, current);
        if (candidateScore != currentScore)
        {
            return candidateScore < currentScore;
        }

        if (candidate.QuantityCreated != current.QuantityCreated)
        {
            return candidate.QuantityCreated > current.QuantityCreated;
        }

        return string.Compare(candidate.Recipe.name, current.Recipe.name,
            StringComparison.OrdinalIgnoreCase) < 0;
    }

    private static int MissingScore(RecipeAvailability availability, RecipeInfo recipe)
    {
        return (availability.MissingCompletelyUnits == 0 ? 0 : 1000000) +
               availability.MissingCompletelyUnits * 1000 +
               availability.MissingFromInventoryUnits * 10 +
               recipe.Required.Count;
    }

    private static RecipeAvailability BuildAvailability(RecipeInfo recipe, List<ItemSource> sources)
    {
        RecipeAvailability availability = new RecipeAvailability
        {
            Recipe = recipe,
            Ingredients = new List<IngredientAvailability>(),
            FullyInInventory = true
        };

        foreach (IngredientDefinition requirement in recipe.Required)
        {
            ItemId itemId = requirement.item;
            int required = Mathf.Max(1, requirement.quantity);
            int inInventory = 0;

            IngredientAvailability ingredient = new IngredientAvailability
            {
                ItemId = itemId,
                Name = ItemNameOf(itemId),
                Required = required
            };

            foreach (ItemSource source in sources)
            {
                source.Counts.TryGetValue(itemId, out int count);
                if (count <= 0)
                {
                    continue;
                }

                if (source.IsInventory)
                {
                    inInventory += count;
                }
                else if (source.IsStaged)
                {
                    ingredient.InCookingStation += count;
                    if (string.IsNullOrEmpty(ingredient.CookingStationName))
                    {
                        ingredient.CookingStationName = source.Name;
                    }
                }
                else if (source.IsVendor)
                {
                    ingredient.InVendor += count;
                    if (string.IsNullOrEmpty(ingredient.VendorName))
                    {
                        ingredient.VendorName = source.Name;
                    }
                }
                else if (source.IsBase)
                {
                    string name = source.Name;
                    if (ingredient.InBaseContainers.TryGetValue(name, out int current))
                    {
                        ingredient.InBaseContainers[name] = current + count;
                    }
                    else
                    {
                        ingredient.InBaseContainers[name] = count;
                    }
                }
                else
                {
                    string name = source.Name;
                    if (ingredient.InContainers.TryGetValue(name, out int current))
                    {
                        ingredient.InContainers[name] = current + count;
                    }
                    else
                    {
                        ingredient.InContainers[name] = count;
                    }
                }
            }

            ingredient.InInventory = inInventory;
            if (inInventory < required)
            {
                availability.FullyInInventory = false;
                availability.MissingFromInventoryUnits += required - inInventory;
            }
            availability.MissingCompletelyUnits += Mathf.Max(0, required - ingredient.Total);

            availability.Ingredients.Add(ingredient);
        }

        return availability;
    }

    private static bool IsBetter(
        RecipeAvailability candidateAvailability,
        RecipeInfo candidate,
        RecipeAvailability currentAvailability,
        RecipeInfo current)
    {
        int candidateScore = Score(candidateAvailability, candidate);
        int currentScore = Score(currentAvailability, current);
        if (candidateScore != currentScore)
        {
            return candidateScore < currentScore;
        }

        if (candidate.QuantityCreated != current.QuantityCreated)
        {
            return candidate.QuantityCreated > current.QuantityCreated;
        }

        return string.Compare(candidate.Recipe.name, current.Recipe.name,
            StringComparison.OrdinalIgnoreCase) < 0;
    }

    private static int Score(RecipeAvailability availability, RecipeInfo recipe)
    {
        return (availability.FullyInInventory ? 0 : 10000) +
               availability.MissingFromInventoryUnits * 100 +
               recipe.Required.Count;
    }

    private static string FormatCounts(Dictionary<ItemId, int> counts)
    {
        List<string> parts = new List<string>();
        foreach (KeyValuePair<ItemId, int> pair in counts)
        {
            parts.Add(ItemNameOf(pair.Key) + " x" + pair.Value);
        }
        parts.Sort(StringComparer.OrdinalIgnoreCase);
        return string.Join(", ", parts.ToArray());
    }

    private static string FormatItemIds(HashSet<ItemId> itemIds)
    {
        List<string> parts = new List<string>();
        foreach (ItemId itemId in itemIds)
        {
            parts.Add(ItemNameOf(itemId));
        }
        parts.Sort(StringComparer.OrdinalIgnoreCase);
        return string.Join(", ", parts.ToArray());
    }

    private static string FormatLimits(Dictionary<ItemId, int> limits)
    {
        List<string> parts = new List<string>();
        foreach (KeyValuePair<ItemId, int> pair in limits)
        {
            parts.Add(ItemNameOf(pair.Key) + " " + pair.Value);
        }
        parts.Sort(StringComparer.OrdinalIgnoreCase);
        return string.Join(", ", parts.ToArray());
    }

    internal static string ItemNameOf(ItemId itemId)
    {
        if (!itemId.IsValid)
        {
            return itemId.ToString();
        }

        if (itemLabels.TryGetValue(itemId, out string cached))
        {
            return cached;
        }

        string label = BuildItemName(itemId);
        itemLabels[itemId] = label;
        return label;
    }

    private static string BuildItemName(ItemId itemId)
    {
        try
        {
            ItemDefinition definition = itemId.GetAsset();
            if (definition != null)
            {
                string display = !string.IsNullOrEmpty(definition.displayName)
                    ? definition.displayName.Trim()
                    : definition.LocalizedDisplayName?.Trim();

                if (string.IsNullOrEmpty(display))
                {
                    display = itemId.ToString();
                }

                if (IsDuplicateDisplayName(itemId))
                {
                    string qualifier = QualifierFor(definition.name, display);
                    if (!string.IsNullOrEmpty(qualifier))
                    {
                        return display + " (" + qualifier + ")";
                    }
                }

                return display;
            }
        }
        catch (Exception)
        {
        }

        return itemId.ToString();
    }

    private static bool IsDuplicateDisplayName(ItemId itemId)
    {
        EnsureDuplicateDisplayNames();
        return duplicateDisplayNames != null &&
            duplicateDisplayNames.Contains(itemId);
    }

    /// <summary>
    /// Some items intentionally share a player-facing name, such as
    /// Item_BottledWater and Item_MineralWater. Append the asset name when it
    /// adds information so a recipe cannot ask for an unnamed "Bottled Water"
    /// while the player is holding the other one.
    /// </summary>
    private static void EnsureDuplicateDisplayNames()
    {
        if (duplicateDisplayNamesScanned)
        {
            return;
        }

        AsyncAssetLoading assets = AsyncAssetLoading.Instance;
        if (assets == null || assets.itemDatabase == null)
        {
            return;
        }

        List<ItemDefinition> definitions = assets.itemDatabase.GetRawList();
        if (definitions == null || definitions.Count == 0)
        {
            return;
        }

        duplicateDisplayNamesScanned = true;
        Dictionary<string, List<ItemId>> byDisplayName =
            new Dictionary<string, List<ItemId>>(StringComparer.OrdinalIgnoreCase);
        foreach (ItemDefinition definition in definitions)
        {
            if (definition == null || !definition.id.IsValid)
            {
                continue;
            }

            string display = !string.IsNullOrEmpty(definition.displayName)
                ? definition.displayName.Trim()
                : definition.LocalizedDisplayName?.Trim();
            if (string.IsNullOrEmpty(display))
            {
                continue;
            }

            if (!byDisplayName.TryGetValue(display, out List<ItemId> ids))
            {
                ids = new List<ItemId>();
                byDisplayName[display] = ids;
            }
            ids.Add(definition.id);
        }

        duplicateDisplayNames = new HashSet<ItemId>();
        foreach (List<ItemId> ids in byDisplayName.Values)
        {
            if (ids.Count <= 1)
            {
                continue;
            }

            foreach (ItemId id in ids)
            {
                duplicateDisplayNames.Add(id);
            }
        }
    }

    private static string QualifierFor(string assetName, string displayName)
    {
        if (string.IsNullOrEmpty(assetName))
        {
            return null;
        }

        string value = assetName;
        string[] prefixes =
        {
            "Item_", "Weapon_", "Attachment_", "Manual_Recipe_",
            "Manual_", "Enchantment_", "Resource_"
        };
        foreach (string prefix in prefixes)
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(prefix.Length);
                break;
            }
        }

        value = Humanize(value);
        if (string.IsNullOrEmpty(value) ||
            NormalizeName(value) == NormalizeName(displayName))
        {
            return null;
        }

        return value;
    }

    private static string Humanize(string value)
    {
        StringBuilder builder = new StringBuilder(value.Length + 8);
        char previous = '\0';
        foreach (char character in value)
        {
            if (character == '_' || character == '-')
            {
                if (builder.Length > 0 &&
                    builder[builder.Length - 1] != ' ')
                {
                    builder.Append(' ');
                }
                previous = character;
                continue;
            }

            if (char.IsUpper(character) && builder.Length > 0 &&
                previous != ' ' && !char.IsUpper(previous))
            {
                builder.Append(' ');
            }

            builder.Append(character);
            previous = character;
        }

        return builder.ToString().Trim();
    }

    private static string NormalizeName(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        StringBuilder builder = new StringBuilder(value.Length);
        foreach (char character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }
        return builder.ToString();
    }
}

internal static class RecipeContext
{
    internal static List<ItemSource> BuildSources(UIManager ui, GameManager game)
    {
        List<ItemSource> sources = new List<ItemSource>();
        if (ui == null || ui.InventoryUI == null)
        {
            return sources;
        }

        ItemGrid inventory = ui.PlayerBackpackGrid;
        if (inventory != null)
        {
            ItemSource source = new ItemSource
            {
                Name = "Inventory",
                IsInventory = true,
                Grid = inventory
            };
            AddGridCounts(source, inventory, includePaperdoll: true);
            sources.Add(source);
        }

        // When the cooking station UI is open, ingredients placed in the pot
        // or stove live in the service grid instead of the backpack. Count
        // them as staged, matching the game's own CanCraft(fromBagSpace: true)
        // check.
        ItemGrid serviceGrid = ui.InventoryUI.ServiceStationGrid;
        if (serviceGrid != null &&
            serviceGrid != inventory &&
            ui.InventoryUI.InCraftingUI)
        {
            ItemSource staged = new ItemSource
            {
                Name = "Cooking Station",
                IsInventory = false,
                IsStaged = true,
                Grid = serviceGrid
            };
            AddGridCounts(staged, serviceGrid, includePaperdoll: false);
            sources.Add(staged);
        }

        if (ui.InventoryUI.InShopUI && ui.InventoryUI.CurrentShopKeeper != null)
        {
            ItemGrid vendorGrid = ui.InventoryUI.CurrentShopKeeper.Shop != null
                ? ui.InventoryUI.CurrentShopKeeper.Shop.Grid
                : null;
            if (vendorGrid != null && vendorGrid != inventory)
            {
                ItemSource vendor = new ItemSource
                {
                    Name = VendorLabel(ui.InventoryUI.CurrentShopKeeper),
                    IsInventory = false,
                    IsVendor = true,
                    Grid = vendorGrid
                };
                AddGridCounts(vendor, vendorGrid, includePaperdoll: false);
                sources.Add(vendor);
            }
        }

        bool inBase = game != null && game.IsPlayerAtChurch;
        if (inBase)
        {
            AddBaseStashes(sources, ui);
        }
        else
        {
            AddCurrentMissionStash(sources, ui);
        }

        return sources;
    }

    /// <summary>
    /// Snapshot of base storage for dim hints while the player is away.
    /// Only save-side stash data is used; the current mission scene must not be
    /// mistaken for the base.
    /// </summary>
    /// <summary>
    /// Removes the quantity an active quest needs from owned item counts.
    /// Only excess copies remain available as cooking ingredients.
    /// Staged pot items and vendor stock are not reserved.
    /// </summary>
    internal static List<ItemSource> ApplyQuestReservations(
        List<ItemSource> sources,
        Dictionary<ItemId, int> requirements)
    {
        if (sources == null || requirements == null || requirements.Count == 0)
        {
            return sources;
        }

        Dictionary<ItemId, int> remaining =
            new Dictionary<ItemId, int>(requirements);
        List<ItemSource> adjusted = new List<ItemSource>(sources.Count);
        foreach (ItemSource source in sources)
        {
            ItemSource copy = new ItemSource
            {
                Name = source.Name,
                IsInventory = source.IsInventory,
                IsStaged = source.IsStaged,
                IsVendor = source.IsVendor,
                IsBase = source.IsBase,
                Grid = source.Grid
            };

            foreach (KeyValuePair<ItemId, int> pair in source.Counts)
            {
                int count = pair.Value;
                if (!source.IsVendor && !source.IsStaged &&
                    remaining.TryGetValue(pair.Key, out int needed) && needed > 0)
                {
                    int reserved = Mathf.Min(needed, count);
                    count -= reserved;
                    remaining[pair.Key] = needed - reserved;
                }

                if (count > 0)
                {
                    copy.Add(pair.Key, count);
                }
            }

            adjusted.Add(copy);
        }

        return adjusted;
    }

    internal static void AddBaseCounts(
        Dictionary<ItemId, int> totals,
        Dictionary<ItemId, Dictionary<string, int>> locations,
        List<ItemSource> sources)
    {
        if (totals == null || sources == null)
        {
            return;
        }

        foreach (ItemSource source in sources)
        {
            if (!source.IsBase)
            {
                continue;
            }

            string container = string.IsNullOrEmpty(source.Name)
                ? "Base"
                : source.Name;
            foreach (KeyValuePair<ItemId, int> pair in source.Counts)
            {
                if (totals.TryGetValue(pair.Key, out int current))
                {
                    totals[pair.Key] = current + pair.Value;
                }
                else
                {
                    totals[pair.Key] = pair.Value;
                }

                if (locations == null)
                {
                    continue;
                }

                if (!locations.TryGetValue(
                        pair.Key, out Dictionary<string, int> byContainer))
                {
                    byContainer = new Dictionary<string, int>();
                    locations[pair.Key] = byContainer;
                }

                if (byContainer.TryGetValue(container, out int currentAtContainer))
                {
                    byContainer[container] = currentAtContainer + pair.Value;
                }
                else
                {
                    byContainer[container] = pair.Value;
                }
            }
        }
    }

    internal static List<ItemSource> BuildBaseHintSources()
    {
        List<ItemSource> sources = new List<ItemSource>();
        if (SulfurSaveState.active == null || SulfurSaveState.active.STASH == null)
        {
            return sources;
        }

        foreach (KeyValuePair<string, SerializableList<InventoryData>> pair in
                 SulfurSaveState.active.STASH)
        {
            if (pair.Value == null)
            {
                continue;
            }

            string identifier = ParseStashIdentifier(pair.Key);
            ItemSource source = new ItemSource
            {
                Name = ContainerLabel(identifier, null),
                IsBase = true
            };

            foreach (InventoryData data in pair.Value.list)
            {
                if (data != null && data.id.IsValid)
                {
                    source.Add(data.id, 1);
                }
            }

            if (source.Counts.Count > 0)
            {
                sources.Add(source);
            }
        }

        return sources;
    }

    private static void AddBaseStashes(List<ItemSource> sources, UIManager ui)
    {
        Dictionary<string, ItemSource> byIdentifier = new Dictionary<string, ItemSource>();
        Dictionary<string, PlayerStash> stashes = FindStashComponents();

        if (SulfurSaveState.active != null && SulfurSaveState.active.STASH != null)
        {
            foreach (KeyValuePair<string, SerializableList<InventoryData>> pair in
                     SulfurSaveState.active.STASH)
            {
                if (pair.Value == null)
                {
                    continue;
                }

                string identifier = ParseStashIdentifier(pair.Key);
                ItemSource source = CreateStashSource(identifier, stashes, ui, pair.Value);
                if (source != null)
                {
                    byIdentifier[identifier] = source;
                }
            }
        }

        foreach (KeyValuePair<string, PlayerStash> pair in stashes)
        {
            if (byIdentifier.ContainsKey(pair.Key))
            {
                continue;
            }

            ItemSource source = CreateStashSource(pair.Key, stashes, ui, null);
            if (source != null)
            {
                byIdentifier[pair.Key] = source;
            }
        }

        if (ui.InventoryUI != null)
        {
            foreach (KeyValuePair<string, ServiceStation> pair in ui.InventoryUI.Stashes)
            {
                if (pair.Value is PlayerStash stash && !byIdentifier.ContainsKey(pair.Key))
                {
                    ItemSource source = CreateStashSource(pair.Key, stashes, ui, null);
                    if (source != null)
                    {
                        byIdentifier[pair.Key] = source;
                    }
                }
            }
        }

        List<KeyValuePair<string, ItemSource>> entries =
            new List<KeyValuePair<string, ItemSource>>(byIdentifier);
        entries.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));

        Dictionary<string, int> usedNames = new Dictionary<string, int>();
        foreach (KeyValuePair<string, ItemSource> pair in entries)
        {
            ItemSource source = pair.Value;
            if (usedNames.TryGetValue(source.Name, out int count))
            {
                count++;
                usedNames[source.Name] = count;
                source.Name = source.Name + " " + count;
            }
            else
            {
                usedNames[source.Name] = 1;
            }

            sources.Add(source);
        }
    }

    private static void AddCurrentMissionStash(List<ItemSource> sources, UIManager ui)
    {
        if (ui.InventoryUI.CurrentServiceStation is PlayerStash stash &&
            stash.Grid != null)
        {
            ItemSource source = new ItemSource
            {
                Name = ContainerLabel(stash.StashIdentifier, stash),
                IsInventory = false,
                Grid = stash.Grid
            };
            AddGridCounts(source, stash.Grid, includePaperdoll: false);
            sources.Add(source);
        }
    }

    private static ItemSource CreateStashSource(
        string identifier,
        Dictionary<string, PlayerStash> stashes,
        UIManager ui,
        SerializableList<InventoryData> savedContents)
    {
        stashes.TryGetValue(identifier, out PlayerStash stash);
        ItemGrid grid = ResolveStashGrid(identifier, stash, ui);

        string label = ContainerLabel(identifier, stash);
        if (string.IsNullOrEmpty(label))
        {
            return null;
        }

        ItemSource source = new ItemSource
        {
            Name = label,
            IsInventory = false,
            IsBase = true,
            Grid = grid
        };

        if (grid != null && grid.gameObject.activeInHierarchy)
        {
            AddGridCounts(source, grid, includePaperdoll: false);
        }
        else if (savedContents != null)
        {
            foreach (InventoryData data in savedContents.list)
            {
                if (data != null && data.id.IsValid)
                {
                    source.Add(data.id, 1);
                }
            }
        }

        return source;
    }

    private static ItemGrid ResolveStashGrid(
        string identifier,
        PlayerStash stash,
        UIManager ui)
    {
        if (stash != null && stash.Grid != null)
        {
            return stash.Grid;
        }

        if (ui != null && ui.InventoryUI != null)
        {
            return ui.InventoryUI.GetStashItemGrid(identifier);
        }

        return null;
    }

    private static Dictionary<string, PlayerStash> FindStashComponents()
    {
        Dictionary<string, PlayerStash> result = new Dictionary<string, PlayerStash>();
        try
        {
            foreach (PlayerStash stash in UnityEngine.Object.FindObjectsByType<PlayerStash>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (stash == null)
                {
                    continue;
                }

                string id = stash.StashIdentifier ?? "";
                if (!result.ContainsKey(id))
                {
                    result[id] = stash;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogDebug("Could not enumerate player stashes: " + ex.Message);
        }
        return result;
    }

    private static void AddGridCounts(ItemSource source, ItemGrid grid, bool includePaperdoll)
    {
        if (grid == null)
        {
            return;
        }

        List<InventoryItem> items = includePaperdoll
            ? grid.AllItems()
            : grid.AllItemsInGridOnly();
        foreach (InventoryItem item in items)
        {
            if (item != null && item.itemDefinition != null)
            {
                source.Add(item.itemDefinition.id, 1);
            }
        }
    }

    internal static string ParseStashIdentifier(string key)
    {
        if (string.IsNullOrEmpty(key) || key == "Stash")
        {
            return "";
        }

        const string prefix = "Stash_";
        return key.StartsWith(prefix, StringComparison.Ordinal)
            ? key.Substring(prefix.Length)
            : key;
    }

    internal static string VendorLabel(Npc npc)
    {
        string name = npc != null ? npc.UnitIdentifier : null;
        if (string.IsNullOrEmpty(name) && npc != null)
        {
            name = npc.gameObject.name;
        }
        if (string.IsNullOrEmpty(name))
        {
            return "Shop";
        }

        name = name.Replace("Unit_Trader_", "")
            .Replace("Unit_", "")
            .Replace('_', ' ')
            .Trim();
        if (string.IsNullOrEmpty(name))
        {
            return "Shop";
        }

        return "Shop (" + char.ToUpperInvariant(name[0]) + name.Substring(1) + ")";
    }

    internal static string ContainerLabel(string identifier, PlayerStash stash)
    {
        string raw = !string.IsNullOrEmpty(identifier)
            ? identifier
            : stash != null ? stash.gameObject.name : null;
        return FriendlyStashName(raw);
    }

    /// <summary>
    /// Turns authored names such as "Stash_Toilet", "Stash (Altar)" and
    /// "PlayerStash" into labels players can scan quickly.
    /// </summary>
    private static string FriendlyStashName(string raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return "Storage";
        }

        string value = raw.Replace("(Clone)", "").Trim();
        value = value.Replace('_', ' ').Trim();

        if (value.Equals("PlayerStash", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("Stash", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("Player Stash", StringComparison.OrdinalIgnoreCase))
        {
            return "Storage";
        }

        if (value.StartsWith("Stash ", StringComparison.OrdinalIgnoreCase))
        {
            value = value.Substring(6).Trim();
        }
        else if (value.StartsWith("Stash", StringComparison.OrdinalIgnoreCase) &&
                 value.Length > 5)
        {
            value = value.Substring(5).Trim();
        }

        if (value.StartsWith("(", StringComparison.Ordinal))
        {
            int close = value.IndexOf(')');
            if (close > 1)
            {
                string inner = value.Substring(1, close - 1).Trim();
                string suffix = value.Substring(close + 1).Trim();
                value = string.IsNullOrEmpty(suffix) ? inner : inner + " " + suffix;
            }
        }

        value = value.Trim('(', ')', '-', ':', ' ');
        if (value.EndsWith(" Stash", StringComparison.OrdinalIgnoreCase))
        {
            value = value.Substring(0, value.Length - 6).Trim();
        }

        if (string.IsNullOrEmpty(value))
        {
            return "Storage";
        }

        if (char.IsDigit(value[0]))
        {
            return "Stash " + value;
        }

        if (!ContainsAny(value, "stash", "storage", "chest", "container", "cabinet",
                "crate", "box", "shelf", "rack", "drawer", "locker", "barrel"))
        {
            value += " Stash";
        }

        return char.ToUpperInvariant(value[0]) + value.Substring(1);
    }

    private static bool ContainsAny(string value, params string[] terms)
    {
        foreach (string term in terms)
        {
            if (value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }
}
