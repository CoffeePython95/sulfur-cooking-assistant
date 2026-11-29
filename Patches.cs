using HarmonyLib;
using PerfectRandom.Sulfur.Core;
using PerfectRandom.Sulfur.Core.Items;
using PerfectRandom.Sulfur.Core.UI.Inventory;

namespace SulfurCookingAssistant;

/// <summary>
/// Any grid mutation marks the discovery model dirty. The controller then
/// rebuilds once, instead of scanning recipes per slot per frame.
/// </summary>
[HarmonyPatch(typeof(ItemGrid), "ReportContentsChanged")]
internal static class ItemGridContentsChangedPatch
{
    private static void Postfix()
    {
        CookingAssistantController.Instance?.MarkDirty();
    }
}

[HarmonyPatch(typeof(InventoryUI), nameof(InventoryUI.SetState))]
internal static class InventoryStateChangedPatch
{
    private static void Postfix()
    {
        CookingAssistantController.Instance?.MarkDirty();
    }
}

[HarmonyPatch(typeof(PlayerStash), nameof(PlayerStash.Enter))]
internal static class StashEnteredPatch
{
    private static void Postfix()
    {
        CookingAssistantController.Instance?.MarkDirty();
    }
}

[HarmonyPatch(typeof(PlayerStash), nameof(PlayerStash.Exit))]
internal static class StashExitedPatch
{
    private static void Postfix()
    {
        CookingAssistantController.Instance?.MarkDirty();
    }
}

[HarmonyPatch(typeof(GameManager), nameof(GameManager.UpdateActiveQuests))]
internal static class ActiveQuestsChangedPatch
{
    private static void Postfix()
    {
        CookingAssistantController.Instance?.MarkDirty();
    }
}
