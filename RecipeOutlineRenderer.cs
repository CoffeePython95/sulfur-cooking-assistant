using System.Collections.Generic;
using PerfectRandom.Sulfur.Core;
using PerfectRandom.Sulfur.Core.Items;
using PerfectRandom.Sulfur.Core.UI.Inventory;
using PerfectRandom.Sulfur.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace SulfurCookingAssistant;

/// <summary>
/// Draws one inset rectangular border around the whole footprint of an item.
/// A 2x1, 1x2 or 2x2 item therefore gets one rectangle, not one box per cell.
/// The border is inset from the footprint so neighbouring outlined items keep
/// a visible gap between their rectangles.
/// </summary>
internal sealed class RecipeOutlineRenderer
{
    // Deliberately not yellow/gold: the vanilla inventory grid is already gold.
    internal static readonly Color AvailableColor = new Color(0.08f, 0.88f, 1f, 1f);
    internal static readonly Color HoverColor = new Color(1f, 0.18f, 0.74f, 1f);
    internal static readonly Color DimmedColor = new Color(0.08f, 0.88f, 1f, 0.32f);
    internal static readonly Color HintColor = new Color(0.08f, 0.88f, 1f, 0.42f);
    internal static readonly Color QuestColor = new Color(0.34f, 0.62f, 0.18f, 1f);
    internal static readonly Color KnownColor = new Color(0.85f, 0.85f, 0.85f, 0.32f);
    internal static readonly Color PrepColor = new Color(0.71f, 0.48f, 1f, 0.95f);

    private const float Inset = 2f;
    private const float Thickness = 2.5f;

    private sealed class ItemOutline
    {
        internal readonly GameObject Root;
        internal readonly ItemId ItemId;
        internal readonly bool IsHint;
        internal readonly bool IsQuest;
        internal readonly bool IsKnown;
        internal readonly bool IsPrep;
        private readonly Image[] strips;

        internal ItemOutline(
            GameObject root,
            ItemId itemId,
            bool isHint,
            bool isQuest,
            bool isKnown,
            bool isPrep,
            Image[] strips)
        {
            Root = root;
            ItemId = itemId;
            IsHint = isHint;
            IsQuest = isQuest;
            IsKnown = isKnown;
            IsPrep = isPrep;
            this.strips = strips;
        }

        internal void SetColor(Color color)
        {
            if (strips == null)
            {
                return;
            }

            foreach (Image strip in strips)
            {
                if (strip != null)
                {
                    strip.color = color;
                }
            }
        }
    }

    private readonly List<ItemOutline> outlines = new List<ItemOutline>();
    private readonly Dictionary<ItemGrid, GameObject> roots =
        new Dictionary<ItemGrid, GameObject>();

    internal void Rebuild(
        DiscoveryResult result,
        ItemGrid inventoryGrid,
        ItemGrid stashGrid,
        ItemGrid cookingGrid,
        ItemGrid shopGrid,
        Paperdoll paperdoll)
    {
        Clear();
        if (result == null ||
            (result.OutlinedItemIds.Count == 0 &&
             result.HintItemIds.Count == 0 &&
             result.QuestItemIds.Count == 0 &&
             result.KnownOutlineItemIds.Count == 0 &&
             result.PrepItemIds.Count == 0 &&
             result.VendorKnownItemIds.Count == 0))
        {
            return;
        }

        Dictionary<ItemId, int> limits = result.HasStagedIngredients
            ? new Dictionary<ItemId, int>(result.OutlineLimits)
            : null;
        Dictionary<ItemId, int> knownLimits = result.HasStagedIngredients
            ? new Dictionary<ItemId, int>(result.KnownOutlineLimits)
            : null;
        Dictionary<ItemId, int> vendorKnownLimits =
            new Dictionary<ItemId, int>(result.VendorKnownLimits);
        Dictionary<ItemId, int> questLimits =
            new Dictionary<ItemId, int>(result.QuestOutlineLimits);
        Dictionary<ItemId, int> prepLimits =
            new Dictionary<ItemId, int>(result.PrepLimits);
        HashSet<InventoryItem> questOutlined = new HashSet<InventoryItem>();

        DrawGrid(result, inventoryGrid, limits, knownLimits,
            questLimits, questOutlined, prepLimits);
        if (stashGrid != null && stashGrid != inventoryGrid)
        {
            DrawGrid(result, stashGrid, limits, knownLimits,
                questLimits, questOutlined, prepLimits);
        }
        if (cookingGrid != null && cookingGrid != inventoryGrid && cookingGrid != stashGrid)
        {
            // Pot items are already staged; do not consume the remaining
            // backpack/storage limit for them.
            DrawGrid(result, cookingGrid, null, null,
                questLimits, questOutlined, prepLimits);
        }
        if (shopGrid != null &&
            shopGrid != inventoryGrid &&
            shopGrid != stashGrid &&
            shopGrid != cookingGrid)
        {
            DrawGrid(result, shopGrid, null, vendorKnownLimits,
                questLimits, questOutlined, prepLimits, vendorGrid: true);
        }

        DrawPaperdollQuickSlots(result, paperdoll, limits, knownLimits,
            questLimits, questOutlined, prepLimits);
        DrawHudQuickSlots(result, limits, knownLimits,
            questLimits, questOutlined, prepLimits);
    }

    internal void ApplyHover(RecipeInfo recipe)
    {
        foreach (ItemOutline outline in outlines)
        {
            // Quest items keep their own priority colour regardless of the
            // cooking recipe being hovered.
            if (outline.IsQuest)
            {
                outline.SetColor(QuestColor);
                continue;
            }

            if (outline.IsKnown)
            {
                outline.SetColor(KnownColor);
                continue;
            }

            if (outline.IsPrep)
            {
                outline.SetColor(PrepColor);
                continue;
            }

            if (recipe == null)
            {
                outline.SetColor(outline.IsHint ? HintColor : AvailableColor);
                continue;
            }

            if (recipe.ItemIds.Contains(outline.ItemId))
            {
                outline.SetColor(HoverColor);
            }
            else
            {
                outline.SetColor(outline.IsHint ? HintColor : DimmedColor);
            }
        }
    }

    internal void Clear()
    {
        foreach (ItemOutline outline in outlines)
        {
            if (outline.Root != null)
            {
                outline.Root.SetActive(false);
                Object.Destroy(outline.Root);
            }
        }
        outlines.Clear();

        List<ItemGrid> dead = null;
        foreach (KeyValuePair<ItemGrid, GameObject> pair in roots)
        {
            if (pair.Key == null || pair.Value == null)
            {
                if (dead == null)
                {
                    dead = new List<ItemGrid>();
                }
                dead.Add(pair.Key);
                continue;
            }

            pair.Value.SetActive(false);
        }

        if (dead != null)
        {
            foreach (ItemGrid grid in dead)
            {
                roots.Remove(grid);
            }
        }
    }

    private void DrawPaperdollQuickSlots(
        DiscoveryResult result,
        Paperdoll paperdoll,
        Dictionary<ItemId, int> limits,
        Dictionary<ItemId, int> knownLimits,
        Dictionary<ItemId, int> questLimits,
        HashSet<InventoryItem> questOutlined,
        Dictionary<ItemId, int> prepLimits)
    {
        if (paperdoll == null)
        {
            return;
        }

        foreach (PaperdollSlot slot in paperdoll.GetSlots())
        {
            if (slot == null || !IsQuickSlot(slot.exactSlot) ||
                slot.itemInSlot == null || slot.itemInSlot.itemDefinition == null)
            {
                continue;
            }

            DrawSlotOutline(result, slot.RectTransform, slot.itemInSlot,
                slot.itemInSlot.itemDefinition.id, limits, knownLimits,
                questLimits, questOutlined, prepLimits);
        }
    }

    private void DrawHudQuickSlots(
        DiscoveryResult result,
        Dictionary<ItemId, int> limits,
        Dictionary<ItemId, int> knownLimits,
        Dictionary<ItemId, int> questLimits,
        HashSet<InventoryItem> questOutlined,
        Dictionary<ItemId, int> prepLimits)
    {
        PlayerHUD hud = Object.FindAnyObjectByType<PlayerHUD>();
        GameManager game = GameManager.Instance;
        if (hud == null || game == null || game.EquipmentManager == null)
        {
            return;
        }

        DrawHudGadget(result, hud.gadget0Icon, game.EquipmentManager,
            InventorySlot.Gadget0, limits, knownLimits,
            questLimits, questOutlined, prepLimits);
        DrawHudGadget(result, hud.gadget1Icon, game.EquipmentManager,
            InventorySlot.Gadget1, limits, knownLimits,
            questLimits, questOutlined, prepLimits);
        DrawHudGadget(result, hud.gadget2Icon, game.EquipmentManager,
            InventorySlot.Gadget2, limits, knownLimits,
            questLimits, questOutlined, prepLimits);
    }

    private void DrawHudGadget(
        DiscoveryResult result,
        Image icon,
        EquipmentManager equipment,
        InventorySlot slot,
        Dictionary<ItemId, int> limits,
        Dictionary<ItemId, int> knownLimits,
        Dictionary<ItemId, int> questLimits,
        HashSet<InventoryItem> questOutlined,
        Dictionary<ItemId, int> prepLimits)
    {
        if (icon == null || !icon.gameObject.activeInHierarchy)
        {
            return;
        }

        InventoryItem item = equipment.GetItemAtSlot(slot);
        if (item == null || item.itemDefinition == null)
        {
            return;
        }

        RectTransform iconRect = icon.rectTransform;
        RectTransform target = iconRect;
        if (iconRect != null && iconRect.rect.width > 0f && iconRect.rect.height > 0f)
        {
            RectTransform parent = iconRect.parent as RectTransform;
            if (parent != null &&
                parent.rect.width > 0f && parent.rect.height > 0f &&
                parent.rect.width <= iconRect.rect.width * 2f &&
                parent.rect.height <= iconRect.rect.height * 2f)
            {
                target = parent;
            }
        }

        DrawSlotOutline(result, target, item, item.itemDefinition.id,
            limits, knownLimits, questLimits, questOutlined, prepLimits);
    }

    private void DrawSlotOutline(
        DiscoveryResult result,
        RectTransform slotRect,
        InventoryItem item,
        ItemId itemId,
        Dictionary<ItemId, int> limits,
        Dictionary<ItemId, int> knownLimits,
        Dictionary<ItemId, int> questLimits,
        HashSet<InventoryItem> questOutlined,
        Dictionary<ItemId, int> prepLimits)
    {
        if (slotRect == null)
        {
            return;
        }

        bool potFocus = result.HasStagedIngredients;
        bool quest = result.QuestItemIds.Contains(itemId) &&
            (!potFocus || result.OutlinedItemIds.Contains(itemId));
        if (quest && !ConsumeQuestOutline(
                questLimits, questOutlined, item, itemId))
        {
            quest = false;
        }
        bool bright = !quest && result.OutlinedItemIds.Contains(itemId);
        bool hint = !quest && !bright && result.HintItemIds.Contains(itemId);
        bool known = !quest && !bright && !hint &&
            result.KnownOutlineItemIds.Contains(itemId);
        bool prep = !quest && !bright && !hint && !known &&
            result.PrepItemIds.Contains(itemId);
        if (!quest && !bright && !hint && !known && !prep)
        {
            return;
        }

        if (limits != null && result.OutlinedItemIds.Contains(itemId) &&
            (!limits.TryGetValue(itemId, out int remaining) || remaining <= 0))
        {
            return;
        }

        if (known && knownLimits != null &&
            (!knownLimits.TryGetValue(itemId, out int knownRemaining) ||
             knownRemaining <= 0))
        {
            return;
        }

        if (prep && prepLimits != null && !TryConsume(prepLimits, itemId))
        {
            return;
        }

        Rect sourceRect = slotRect.rect;
        if (sourceRect.width <= Inset * 2f + 1f ||
            sourceRect.height <= Inset * 2f + 1f)
        {
            return;
        }

        GameObject outlineObject = new GameObject("QuickSlot", typeof(RectTransform));
        RectTransform outline = outlineObject.GetComponent<RectTransform>();
        outline.SetParent(slotRect, false);
        outline.anchorMin = new Vector2(0.5f, 0.5f);
        outline.anchorMax = new Vector2(0.5f, 0.5f);
        outline.pivot = new Vector2(0.5f, 0.5f);
        outline.anchoredPosition = Vector2.zero;
        outline.sizeDelta = new Vector2(
            sourceRect.width - Inset * 2f,
            sourceRect.height - Inset * 2f);

        Color color = quest ? QuestColor
            : known ? KnownColor
            : prep ? PrepColor
            : hint ? HintColor
            : AvailableColor;
        Image top = AddStrip(outline, "Top",
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            Vector2.zero, new Vector2(0f, Thickness), color);
        Image bottom = AddStrip(outline, "Bottom",
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
            Vector2.zero, new Vector2(0f, Thickness), color);
        Image left = AddStrip(outline, "Left",
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f),
            Vector2.zero, new Vector2(Thickness, 0f), color);
        Image right = AddStrip(outline, "Right",
            new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0f),
            Vector2.zero, new Vector2(Thickness, 0f), color);

        outline.SetAsLastSibling();
        outlines.Add(new ItemOutline(outlineObject, itemId, hint, quest, known,
            prep, new[] { top, bottom, left, right }));
    }

    private static bool TryConsume(
        Dictionary<ItemId, int> limits,
        ItemId itemId)
    {
        if (!limits.TryGetValue(itemId, out int remaining) || remaining <= 0)
        {
            return false;
        }

        limits[itemId] = remaining - 1;
        return true;
    }

    private static int CompareQuestPriority(
        DiscoveryResult result,
        InventoryItem a,
        InventoryItem b)
    {
        bool aQuest = a != null && a.itemDefinition != null &&
            result.QuestItemIds.Contains(a.itemDefinition.id);
        bool bQuest = b != null && b.itemDefinition != null &&
            result.QuestItemIds.Contains(b.itemDefinition.id);
        if (aQuest != bQuest)
        {
            return aQuest ? -1 : 1;
        }
        if (!aQuest)
        {
            return 0;
        }

        Vector2Int aPosition = a.gridPosition;
        Vector2Int bPosition = b.gridPosition;
        if (aPosition.x != bPosition.x)
        {
            return bPosition.x.CompareTo(aPosition.x);
        }
        if (aPosition.y != bPosition.y)
        {
            return aPosition.y.CompareTo(bPosition.y);
        }
        return 0;
    }

    private static bool ConsumeQuestOutline(
        Dictionary<ItemId, int> limits,
        HashSet<InventoryItem> outlined,
        InventoryItem item,
        ItemId itemId)
    {
        if (item == null)
        {
            return false;
        }

        if (outlined != null && outlined.Contains(item))
        {
            return true;
        }

        if (limits == null ||
            !limits.TryGetValue(itemId, out int remaining) ||
            remaining <= 0)
        {
            return false;
        }

        limits[itemId] = remaining - 1;
        outlined?.Add(item);
        return true;
    }

    private static bool IsQuickSlot(InventorySlot slot)
    {
        return slot == InventorySlot.Gadget0 ||
               slot == InventorySlot.Gadget1 ||
               slot == InventorySlot.Gadget2;
    }

    private void DrawGrid(
        DiscoveryResult result,
        ItemGrid grid,
        Dictionary<ItemId, int> limits,
        Dictionary<ItemId, int> knownLimits,
        Dictionary<ItemId, int> questLimits,
        HashSet<InventoryItem> questOutlined,
        Dictionary<ItemId, int> prepLimits,
        bool vendorGrid = false)
    {
        if (grid == null || grid.RectTransform == null || !grid.gameObject.activeInHierarchy)
        {
            return;
        }

        GameObject root = GetRoot(grid);
        if (root == null)
        {
            return;
        }

        List<InventoryItem> items = grid.AllItemsInGridOnly();
        if (!vendorGrid && result.QuestItemIds.Count > 0)
        {
            items.Sort((a, b) => CompareQuestPriority(result, a, b));
        }

        foreach (InventoryItem item in items)
        {
            if (item == null || item.itemDefinition == null)
            {
                continue;
            }

            ItemId itemId = item.itemDefinition.id;
            bool potFocus = result.HasStagedIngredients;
            bool quest = !vendorGrid && result.QuestItemIds.Contains(itemId) &&
                (!potFocus || result.OutlinedItemIds.Contains(itemId));
            if (quest && !ConsumeQuestOutline(
                    questLimits, questOutlined, item, itemId))
            {
                quest = false;
            }
            bool bright = !quest && result.OutlinedItemIds.Contains(itemId);
            bool hint = !vendorGrid && !quest && !bright &&
                result.HintItemIds.Contains(itemId);
            bool known = vendorGrid
                ? !bright && result.VendorKnownItemIds.Contains(itemId)
                : !quest && !bright && !hint &&
                  result.KnownOutlineItemIds.Contains(itemId);
            bool prep = !vendorGrid && !quest && !bright && !hint && !known &&
                result.PrepItemIds.Contains(itemId);
            if (limits != null && result.OutlinedItemIds.Contains(itemId) &&
                !TryConsume(limits, itemId))
            {
                continue;
            }
            if (known && knownLimits != null &&
                !TryConsume(knownLimits, itemId))
            {
                continue;
            }
            if (prep && prepLimits != null &&
                !TryConsume(prepLimits, itemId))
            {
                continue;
            }

            if (quest || bright || hint || known || prep)
            {
                AddItemOutline(root.transform, grid, item, hint, quest, known,
                    prep);
            }
        }

        root.transform.SetAsLastSibling();
        root.SetActive(true);
    }

    private GameObject GetRoot(ItemGrid grid)
    {
        if (roots.TryGetValue(grid, out GameObject root) && root != null)
        {
            return root;
        }

        root = new GameObject("SulfurCookingAssistantOutlines", typeof(RectTransform));
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.SetParent(grid.RectTransform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.zero;
        rect.pivot = Vector2.zero;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = grid.RectTransform.rect.size;
        roots[grid] = root;
        return root;
    }

    private void AddItemOutline(
        Transform parent,
        ItemGrid grid,
        InventoryItem item,
        bool isHint,
        bool isQuest,
        bool isKnown,
        bool isPrep)
    {
        Vector2Int origin = item.gridPosition;
        Vector2Int size = item.InventorySize;
        if (origin.x < 0 || origin.y < 0 || size.x <= 0 || size.y <= 0)
        {
            return;
        }

        bool hasBounds = false;
        int foundCells = 0;
        Vector2 min = Vector2.zero;
        Vector2 max = Vector2.zero;

        for (int x = 0; x < size.x; x++)
        {
            for (int y = 0; y < size.y; y++)
            {
                GridSlot slot = grid.GetSlotAt(origin.x + x, origin.y + y);
                RectTransform visual = slot != null && slot.visual != null
                    ? slot.visual.transform as RectTransform
                    : null;
                if (visual == null || !visual.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Rect sourceRect = visual.rect;
                Vector3 minWorld = visual.TransformPoint(
                    new Vector3(sourceRect.xMin, sourceRect.yMin, 0f));
                Vector3 maxWorld = visual.TransformPoint(
                    new Vector3(sourceRect.xMax, sourceRect.yMax, 0f));
                Vector3 localMin = grid.RectTransform.InverseTransformPoint(minWorld);
                Vector3 localMax = grid.RectTransform.InverseTransformPoint(maxWorld);

                Vector2 cellMin = new Vector2(
                    Mathf.Min(localMin.x, localMax.x),
                    Mathf.Min(localMin.y, localMax.y));
                Vector2 cellMax = new Vector2(
                    Mathf.Max(localMin.x, localMax.x),
                    Mathf.Max(localMin.y, localMax.y));

                if (!hasBounds)
                {
                    min = cellMin;
                    max = cellMax;
                    hasBounds = true;
                }
                else
                {
                    min = Vector2.Min(min, cellMin);
                    max = Vector2.Max(max, cellMax);
                }

                foundCells++;
            }
        }

        // If part of the footprint is not currently visible, skip the item
        // rather than drawing a misleading partial rectangle.
        if (!hasBounds || foundCells != size.x * size.y)
        {
            return;
        }

        float width = max.x - min.x;
        float height = max.y - min.y;
        if (width <= Inset * 2f + 1f || height <= Inset * 2f + 1f)
        {
            return;
        }

        GameObject outlineObject = new GameObject("Item", typeof(RectTransform));
        RectTransform outline = outlineObject.GetComponent<RectTransform>();
        outline.SetParent(parent, false);
        outline.anchorMin = Vector2.zero;
        outline.anchorMax = Vector2.zero;
        outline.pivot = Vector2.zero;
        outline.anchoredPosition = new Vector2(min.x + Inset, min.y + Inset);
        outline.sizeDelta = new Vector2(width - Inset * 2f, height - Inset * 2f);

        Color color = isQuest ? QuestColor
            : isKnown ? KnownColor
            : isPrep ? PrepColor
            : isHint ? HintColor
            : AvailableColor;
        Image top = AddStrip(outline, "Top",
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            Vector2.zero, new Vector2(0f, Thickness), color);
        Image bottom = AddStrip(outline, "Bottom",
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
            Vector2.zero, new Vector2(0f, Thickness), color);
        Image left = AddStrip(outline, "Left",
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f),
            Vector2.zero, new Vector2(Thickness, 0f), color);
        Image right = AddStrip(outline, "Right",
            new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0f),
            Vector2.zero, new Vector2(Thickness, 0f), color);

        outlines.Add(new ItemOutline(outlineObject, item.itemDefinition.id,
            isHint, isQuest, isKnown, isPrep,
            new[] { top, bottom, left, right }));
    }

    private static Image AddStrip(
        RectTransform parent,
        string name,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPosition,
        Vector2 sizeDelta,
        Color color)
    {
        GameObject stripObject = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform strip = stripObject.GetComponent<RectTransform>();
        strip.SetParent(parent, false);
        strip.anchorMin = anchorMin;
        strip.anchorMax = anchorMax;
        strip.pivot = pivot;
        strip.anchoredPosition = anchoredPosition;
        strip.sizeDelta = sizeDelta;

        Image image = stripObject.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }
}
