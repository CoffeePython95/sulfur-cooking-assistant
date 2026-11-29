using System.Reflection;
using PerfectRandom.Sulfur.Core.Items;
using PerfectRandom.Sulfur.Core.UI;
using PerfectRandom.Sulfur.Core.UI.ItemDescription;
using UnityEngine.UI;

namespace SulfurCookingAssistant;

/// <summary>
/// The vanilla tooltip only reveals the price row while a shop is open.
/// Keep the same native row visible outside shops, and always move it to the
/// end of the tooltip after any cooking-guide rows have been appended.
/// </summary>
internal static class AlwaysShowPrice
{
    private static FieldInfo priceField;
    private static FieldInfo discountField;
    private static bool fieldsSearched;

    internal static void Apply(ItemDescription description, InventoryItem item)
    {
        if (description == null || item == null || item.itemDefinition == null)
        {
            return;
        }

        try
        {
            EnsureFields();
            if (!(priceField?.GetValue(description) is ItemDescriptionAttribute price))
            {
                return;
            }

            UIManager ui = UIManager.Instance;
            bool inShop = ui != null && ui.InventoryUI != null &&
                ui.InventoryUI.InShopUI;

            if (inShop)
            {
                // The game already filled the row. Only reorder it below the
                // cooking guide.
                if (price.gameObject.activeSelf)
                {
                    price.transform.SetSiblingIndex(10000);
                }
                return;
            }

            int value = item.OwnedByPlayer ? item.PriceSell : item.PriceBuy;
            price.SetDefaultColor();
            price.gameObject.SetActive(true);
            price.SetAltValue("");
            price.SetValue("", value.ToString());
            price.transform.SetSiblingIndex(10000);

            if (discountField?.GetValue(description) is Image discountIcon)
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
