using System.Reflection;
using HarmonyLib;
using PerfectRandom.Sulfur.Core.Items;
using PerfectRandom.Sulfur.Core.UI;
using PerfectRandom.Sulfur.Core.UI.ItemDescription;
using UnityEngine.UI;

namespace SulfurCookingAssistant;

/// <summary>
/// The vanilla tooltip only reveals the price row while a shop is open.
/// Keep the same native row visible for normal inventory tooltips too.
/// </summary>
[HarmonyPatch(typeof(ItemDescription), nameof(ItemDescription.Setup),
    new[] { typeof(InventoryItem) })]
internal static class AlwaysShowPricePatch
{
    private static FieldInfo priceField;
    private static FieldInfo discountField;
    private static bool fieldsSearched;

    private static void Postfix(ItemDescription __instance, InventoryItem inventoryItem)
    {
        if (__instance == null || !__instance.isPrimary ||
            inventoryItem == null || inventoryItem.itemDefinition == null)
        {
            return;
        }

        UIManager ui = UIManager.Instance;
        if (ui == null || ui.InventoryUI == null || ui.InventoryUI.InShopUI)
        {
            // Shops already populate the native price row themselves.
            return;
        }

        try
        {
            EnsureFields();
            if (!(priceField?.GetValue(__instance) is ItemDescriptionAttribute price))
            {
                return;
            }

            int value = inventoryItem.OwnedByPlayer
                ? inventoryItem.PriceSell
                : inventoryItem.PriceBuy;

            price.SetDefaultColor();
            price.gameObject.SetActive(true);
            price.transform.SetSiblingIndex(10000);
            price.SetAltValue("");
            price.SetValue("", value.ToString());

            if (discountField?.GetValue(__instance) is Image discountIcon)
            {
                discountIcon.gameObject.SetActive(false);
            }
        }
        catch (System.Exception ex)
        {
            Plugin.Log.LogDebug("Could not show item price: " + ex.Message);
        }
    }

    private static void EnsureFields()
    {
        if (fieldsSearched)
        {
            return;
        }

        fieldsSearched = true;
        priceField = typeof(ItemDescription).GetField(
            "price", BindingFlags.Instance | BindingFlags.NonPublic);
        discountField = typeof(ItemDescription).GetField(
            "discountIcon", BindingFlags.Instance | BindingFlags.NonPublic);
    }
}
