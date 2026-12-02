using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PerfectRandom.Sulfur.Core;
using PerfectRandom.Sulfur.Core.Items;
using PerfectRandom.Sulfur.Core.UI.ItemDescription;

namespace SulfurCookingAssistant;

/// <summary>
/// Appends the cooking guide to the game's own item tooltip. The game's
/// description rows are pooled, so the guide rows are released together with
/// the tooltip when it is hidden or rebuilt.
/// </summary>
[HarmonyPatch(typeof(ItemDescription), nameof(ItemDescription.Setup),
    new[] { typeof(InventoryItem) })]
internal static class NativeCookingTooltipPatch
{
    private static void Postfix(ItemDescription __instance, InventoryItem inventoryItem)
    {
        if (__instance == null || !__instance.isPrimary ||
            inventoryItem == null || inventoryItem.itemDefinition == null)
        {
            return;
        }

        CookingAssistantController controller = CookingAssistantController.Instance;
        ItemId itemId = inventoryItem.itemDefinition.id;
        RecipeInfo shownRecipe = null;
        bool guideShown = false;

        if (Plugin.ShowTooltips.Value && controller != null)
        {
            try
            {
                if (controller.TryGetRecipeForTooltip(
                        itemId,
                        out RecipeInfo recipe,
                        out RecipeAvailability availability,
                        out bool isPrep))
                {
                    NativeCookingTooltip.Append(__instance, recipe, availability,
                        controller.ShowBaseLocations, isPrep);
                    shownRecipe = recipe;
                    guideShown = true;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning(
                    "Could not append the cooking guide to the item tooltip: " + ex);
            }
        }

        if (!guideShown && Plugin.ShowBaseCount.Value && controller != null)
        {
            try
            {
                if (controller.TryGetBaseInfo(
                        itemId, out int baseCount, out string baseLocations))
                {
                    NativeCookingTooltip.AppendBaseCount(__instance, baseCount,
                        controller.ShowBaseLocations ? baseLocations : null);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning(
                    "Could not append the base count to the item tooltip: " + ex);
            }
        }

        if (controller != null)
        {
            controller.OnTooltipShown(__instance, inventoryItem, shownRecipe);
        }

        // Always last: price must stay below the cooking guide.
        AlwaysShowPrice.Apply(__instance, inventoryItem);
    }
}

internal static class NativeCookingTooltip
{
    private static MethodInfo addDescriptionText;
    private static bool methodSearched;

    internal static void AppendBaseCount(
        ItemDescription description,
        int count,
        string locations)
    {
        if (count <= 0)
        {
            return;
        }

        MethodInfo addRow = GetAddMethod();
        if (addRow == null)
        {
            return;
        }

        string text = "In base: " + count;
        if (!string.IsNullOrEmpty(locations))
        {
            text += " (" + Safe(locations) + ")";
        }
        AddRow(description, addRow,
            "<color=#7FC8FF>" + text + "</color>");
    }

    internal static void Append(
        ItemDescription description,
        RecipeInfo recipe,
        RecipeAvailability availability,
        bool showBaseLocations,
        bool isPrep)
    {
        MethodInfo addRow = GetAddMethod();
        if (addRow == null)
        {
            return;
        }

        string heading;
        if (isPrep)
        {
            heading = "INGREDIENT PREP - KNOWN RECIPE";
        }
        else if (!recipe.IsKnown)
        {
            heading = "COOKING GUIDE - UNDISCOVERED RECIPE";
        }
        else if (availability.MissingCompletelyUnits > 0)
        {
            heading = "COOKING GUIDE - KNOWN RECIPE - MISSING INGREDIENTS";
        }
        else
        {
            heading = "COOKING GUIDE - KNOWN RECIPE";
        }
        AddRow(description, addRow,
            "<size=90%><color=#D6B44A>" + heading + "</color></size>");

        string product = "<b>" + Safe(recipe.ProductName) + "</b>";
        if (recipe.QuantityCreated > 1)
        {
            product += "   <color=#CFC6B8>x" + recipe.QuantityCreated + "</color>";
        }
        AddRow(description, addRow, product);
        if (isPrep)
        {
            AddRow(description, addRow,
                "<color=#B57BFF>Used to prepare an ingredient for an undiscovered recipe.</color>");
        }

        foreach (IngredientAvailability ingredient in availability.Ingredients)
        {
            string line = "- " + Safe(ingredient.Name) + " x" + ingredient.Required +
                "   <color=#928B7E>inventory " + ingredient.InInventory;

            if (ingredient.InCookingStation > 0)
            {
                line += ", " + Safe(string.IsNullOrEmpty(ingredient.CookingStationName)
                    ? "Cooking Station"
                    : ingredient.CookingStationName) + " " + ingredient.InCookingStation;
            }

            if (ingredient.InVendor > 0)
            {
                line += ", " + Safe(string.IsNullOrEmpty(ingredient.VendorName)
                    ? "Shop"
                    : ingredient.VendorName) + " " + ingredient.InVendor;
            }

            if (Plugin.ShowBaseCount.Value && ingredient.InBaseTotal > 0)
            {
                line += ", in base " + ingredient.InBaseTotal;
                if (showBaseLocations)
                {
                    string baseLocations = BaseLocationsText(
                        ingredient.InBaseContainers);
                    if (!string.IsNullOrEmpty(baseLocations))
                    {
                        line += " (" + Safe(baseLocations) + ")";
                    }
                }
            }

            List<string> containers = new List<string>(ingredient.InContainers.Keys);
            containers.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string container in containers)
            {
                line += ", " + Safe(container) + " " + ingredient.InContainers[container];
            }
            line += "</color>";

            int stillNeeded = Math.Max(0, ingredient.Required - ingredient.Total);
            if (stillNeeded > 0)
            {
                line += "   <color=#FF8A66>need " + stillNeeded + " more</color>";
            }

            AddRow(description, addRow, line);
        }

        if (availability.FullyInInventory)
        {
            AddRow(description, addRow,
                "<color=#8FD07A>Complete set is in your inventory.</color>");
            return;
        }

        List<string> missing = new List<string>();
        List<string> staged = new List<string>();
        List<string> vendor = new List<string>();
        string vendorName = null;
        Dictionary<string, List<string>> byContainer = new Dictionary<string, List<string>>();
        foreach (IngredientAvailability ingredient in availability.Ingredients)
        {
            if (ingredient.MissingCompletely > 0)
            {
                missing.Add(Safe(ingredient.Name) + " x" + ingredient.MissingCompletely);
            }

            if (ingredient.InCookingStation > 0)
            {
                staged.Add(Safe(ingredient.Name) + " x" + ingredient.InCookingStation);
            }

            if (ingredient.InVendor > 0)
            {
                vendor.Add(Safe(ingredient.Name) + " x" + ingredient.InVendor);
                if (string.IsNullOrEmpty(vendorName))
                {
                    vendorName = ingredient.VendorName;
                }
            }

            foreach (KeyValuePair<string, int> pair in ingredient.InContainers)
            {
                if (!byContainer.TryGetValue(pair.Key, out List<string> items))
                {
                    items = new List<string>();
                    byContainer[pair.Key] = items;
                }
                items.Add(Safe(ingredient.Name) + " x" + pair.Value);
            }
        }

        if (missing.Count > 0)
        {
            AddRow(description, addRow,
                "<color=#FF8A66>Still needed to complete:</color> " +
                string.Join(", ", missing.ToArray()));
        }

        if (staged.Count > 0)
        {
            string label = missing.Count > 0 || byContainer.Count > 0 || vendor.Count > 0
                ? "Also in cooking station:"
                : "In cooking station:";
            AddRow(description, addRow,
                "<color=#8FD07A>" + label + "</color> " +
                string.Join(", ", staged.ToArray()));
        }

        if (vendor.Count > 0)
        {
            string label = missing.Count > 0 || byContainer.Count > 0 || staged.Count > 0
                ? "Also available at "
                : "Available at ";
            AddRow(description, addRow,
                "<color=#7FC8FF>" + label +
                Safe(string.IsNullOrEmpty(vendorName) ? "Shop" : vendorName) +
                ":</color> " + string.Join(", ", vendor.ToArray()));
        }

        if (byContainer.Count > 0)
        {
            List<string> containerNames = new List<string>(byContainer.Keys);
            containerNames.Sort(StringComparer.OrdinalIgnoreCase);
            List<string> parts = new List<string>();
            foreach (string container in containerNames)
            {
                parts.Add(Safe(container) + ": " + string.Join(", ", byContainer[container].ToArray()));
            }

            string label = missing.Count > 0 || staged.Count > 0 ||
                vendor.Count > 0
                ? "Also in storage:"
                : "All ingredients are owned, but in storage:";
            AddRow(description, addRow,
                "<color=#E0BE55>" + label + "</color> " + string.Join("; ", parts.ToArray()));
        }

        if (Plugin.ShowBaseCount.Value &&
            missing.Count == 0 && staged.Count == 0 && vendor.Count == 0 &&
            byContainer.Count == 0)
        {
            AddRow(description, addRow,
                "<color=#7FC8FF>Remaining ingredients are in base storage.</color>");
        }
    }

    private static void AddRow(ItemDescription description, MethodInfo addRow, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        object[] arguments = { text, 10000 };
        addRow.Invoke(description, arguments);
    }

    private static MethodInfo GetAddMethod()
    {
        if (methodSearched)
        {
            return addDescriptionText;
        }

        methodSearched = true;
        addDescriptionText = typeof(ItemDescription).GetMethod(
            "AddDescriptionText",
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            new[] { typeof(string), typeof(int).MakeByRefType() },
            null);

        if (addDescriptionText == null)
        {
            Plugin.Log.LogWarning("Could not find ItemDescription.AddDescriptionText; " +
                "the cooking guide cannot be added to the native tooltip.");
        }

        return addDescriptionText;
    }

    private static string BaseLocationsText(
        Dictionary<string, int> containers)
    {
        if (containers == null || containers.Count == 0)
        {
            return null;
        }

        List<string> names = new List<string>(containers.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        List<string> parts = new List<string>();
        foreach (string name in names)
        {
            parts.Add(name + " " + containers[name]);
        }
        return string.Join(", ", parts.ToArray());
    }

    private static string Safe(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "?";
        }

        return value.Replace("<", "(").Replace(">", ")");
    }
}
