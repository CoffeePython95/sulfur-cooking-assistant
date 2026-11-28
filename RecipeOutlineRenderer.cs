using System.Collections.Generic;
using PerfectRandom.Sulfur.Core;
using PerfectRandom.Sulfur.Core.Items;
using UnityEngine;
using UnityEngine.UI;

namespace SulfurCookingAssistant;

/// <summary>
/// Draws one inset border per occupied grid cell. The border is deliberately
/// smaller than the cell so neighbouring outlined slots always keep a gap.
/// </summary>
internal sealed class RecipeOutlineRenderer
{
    internal static readonly Color Yellow = new Color(1f, 0.93f, 0.08f, 1f);
    internal static readonly Color Green = new Color(0.36f, 0.92f, 0.38f, 1f);

    private const float Inset = 2f;
    private const float Thickness = 2f;

    private sealed class CellOutline
    {
        internal readonly GameObject Root;
        internal readonly ItemId ItemId;
        private readonly Image[] strips;

        internal CellOutline(GameObject root, ItemId itemId, Image[] strips)
        {
            Root = root;
            ItemId = itemId;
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

    private readonly List<CellOutline> cells = new List<CellOutline>();
    private readonly Dictionary<ItemGrid, GameObject> roots =
        new Dictionary<ItemGrid, GameObject>();

    internal void Rebuild(DiscoveryResult result, ItemGrid inventoryGrid, ItemGrid stashGrid)
    {
        Clear();
        if (result == null || result.OutlinedItemIds.Count == 0)
        {
            return;
        }

        DrawGrid(result, inventoryGrid);
        if (stashGrid != null && stashGrid != inventoryGrid)
        {
            DrawGrid(result, stashGrid);
        }
    }

    internal void ApplyHover(RecipeInfo recipe)
    {
        foreach (CellOutline cell in cells)
        {
            bool partOfRecipe = recipe != null && recipe.ItemIds.Contains(cell.ItemId);
            cell.SetColor(partOfRecipe ? Green : Yellow);
        }
    }

    internal void Clear()
    {
        foreach (CellOutline cell in cells)
        {
            if (cell.Root != null)
            {
                cell.Root.SetActive(false);
                Object.Destroy(cell.Root);
            }
        }
        cells.Clear();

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

    private void DrawGrid(DiscoveryResult result, ItemGrid grid)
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

        foreach (InventoryItem item in grid.AllItemsInGridOnly())
        {
            if (item == null || item.itemDefinition == null ||
                !result.OutlinedItemIds.Contains(item.itemDefinition.id))
            {
                continue;
            }

            Vector2Int origin = item.gridPosition;
            Vector2Int size = item.InventorySize;
            if (origin.x < 0 || origin.y < 0)
            {
                continue;
            }

            for (int x = 0; x < size.x; x++)
            {
                for (int y = 0; y < size.y; y++)
                {
                    GridSlot slot = grid.GetSlotAt(origin.x + x, origin.y + y);
                    if (slot != null && slot.visual != null)
                    {
                        AddCell(root.transform, grid, slot, item.itemDefinition.id);
                    }
                }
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

    private void AddCell(Transform parent, ItemGrid grid, GridSlot slot, ItemId itemId)
    {
        RectTransform visual = slot.visual.transform as RectTransform;
        if (visual == null || !visual.gameObject.activeInHierarchy)
        {
            return;
        }

        Rect sourceRect = visual.rect;
        Vector3 minWorld = visual.TransformPoint(new Vector3(sourceRect.xMin, sourceRect.yMin, 0f));
        Vector3 maxWorld = visual.TransformPoint(new Vector3(sourceRect.xMax, sourceRect.yMax, 0f));
        Vector3 min = grid.RectTransform.InverseTransformPoint(minWorld);
        Vector3 max = grid.RectTransform.InverseTransformPoint(maxWorld);

        float width = max.x - min.x;
        float height = max.y - min.y;
        if (width <= Inset * 2f + 1f || height <= Inset * 2f + 1f)
        {
            return;
        }

        GameObject cellObject = new GameObject("Cell", typeof(RectTransform));
        RectTransform cell = cellObject.GetComponent<RectTransform>();
        cell.SetParent(parent, false);
        cell.anchorMin = Vector2.zero;
        cell.anchorMax = Vector2.zero;
        cell.pivot = Vector2.zero;
        cell.anchoredPosition = new Vector2(min.x + Inset, min.y + Inset);
        cell.sizeDelta = new Vector2(width - Inset * 2f, height - Inset * 2f);

        Image top = AddStrip(cell, "Top",
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            Vector2.zero, new Vector2(0f, Thickness));
        Image bottom = AddStrip(cell, "Bottom",
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
            Vector2.zero, new Vector2(0f, Thickness));
        Image left = AddStrip(cell, "Left",
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f),
            Vector2.zero, new Vector2(Thickness, 0f));
        Image right = AddStrip(cell, "Right",
            new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0f),
            Vector2.zero, new Vector2(Thickness, 0f));

        cells.Add(new CellOutline(cellObject, itemId,
            new[] { top, bottom, left, right }));
    }

    private static Image AddStrip(
        RectTransform parent,
        string name,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPosition,
        Vector2 sizeDelta)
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
        image.color = Yellow;
        image.raycastTarget = false;
        return image;
    }
}
