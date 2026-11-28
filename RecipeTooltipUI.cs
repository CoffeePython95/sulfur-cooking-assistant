using System.Collections.Generic;
using System.Text;
using PerfectRandom.Sulfur.Core.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SulfurCookingAssistant;

/// <summary>
/// Small screen-space recipe panel. It is separate from the game's item
/// description so it can show recipe and container information without
/// altering any existing UI component.
/// </summary>
internal sealed class RecipeTooltipUI
{
    private GameObject root;
    private Canvas canvas;
    private RectTransform canvasRect;
    private RectTransform panel;
    private TextMeshProUGUI text;

    internal bool Visible => root != null && root.activeSelf;

    internal void Show(RecipeAvailability availability)
    {
        if (!Plugin.ShowTooltips.Value || availability == null)
        {
            Hide();
            return;
        }

        EnsureBuilt();
        if (root == null)
        {
            return;
        }

        text.text = BuildText(availability);
        text.ForceMeshUpdate();
        float height = Mathf.Max(72f, text.preferredHeight + 24f);
        panel.sizeDelta = new Vector2(430f, height);
        root.SetActive(true);
        UpdatePosition();
    }

    internal void Hide()
    {
        if (root != null)
        {
            root.SetActive(false);
        }
    }

    internal void UpdatePosition()
    {
        if (!Visible || canvasRect == null || panel == null || Mouse.current == null)
        {
            return;
        }

        Vector2 screenPoint = Mouse.current.position.ReadValue();
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRect, screenPoint, null, out Vector2 local))
        {
            return;
        }

        float width = panel.sizeDelta.x;
        float height = panel.sizeDelta.y;
        float x = local.x + 18f;
        float y = local.y - 18f;

        Rect rect = canvasRect.rect;
        if (x + width > rect.xMax - 8f)
        {
            x = local.x - width - 18f;
        }
        if (y - height < rect.yMin + 8f)
        {
            y = local.y + 18f;
        }

        x = Mathf.Clamp(x, rect.xMin + 8f, rect.xMax - width - 8f);
        y = Mathf.Clamp(y, rect.yMin + height + 8f, rect.yMax - 8f);
        panel.anchoredPosition = new Vector2(x, y);
    }

    internal void Destroy()
    {
        if (root != null)
        {
            Object.Destroy(root);
            root = null;
            panel = null;
            text = null;
            canvasRect = null;
        }
    }

    private void EnsureBuilt()
    {
        if (root != null)
        {
            return;
        }

        UIManager ui = UIManager.Instance;
        if (ui == null || ui.Canvas == null)
        {
            return;
        }

        root = new GameObject("SulfurCookingAssistantTooltip",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        canvasRect = root.GetComponent<RectTransform>();
        canvasRect.SetParent(ui.Canvas.transform, false);
        canvasRect.anchorMin = Vector2.zero;
        canvasRect.anchorMax = Vector2.one;
        canvasRect.offsetMin = Vector2.zero;
        canvasRect.offsetMax = Vector2.zero;

        canvas = root.GetComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 32760;

        CanvasGroup group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        GameObject panelObject = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(Outline));
        panel = panelObject.GetComponent<RectTransform>();
        panel.SetParent(root.transform, false);
        panel.anchorMin = new Vector2(0.5f, 0.5f);
        panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0f, 1f);
        panel.sizeDelta = new Vector2(430f, 200f);

        Image background = panelObject.GetComponent<Image>();
        background.color = new Color(0.055f, 0.045f, 0.035f, 0.96f);
        background.raycastTarget = false;

        Outline border = panelObject.GetComponent<Outline>();
        border.effectColor = new Color(0.72f, 0.56f, 0.18f, 0.85f);
        border.effectDistance = new Vector2(1.5f, -1.5f);

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.SetParent(panel, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(14f, 12f);
        textRect.offsetMax = new Vector2(-14f, -12f);

        text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = FindFont();
        text.fontSize = 15f;
        text.color = new Color(0.88f, 0.85f, 0.78f, 1f);
        text.alignment = TextAlignmentOptions.TopLeft;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        text.raycastTarget = false;
        text.richText = true;

        root.SetActive(false);
    }

    private static TMP_FontAsset FindFont()
    {
        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font != null)
        {
            return font;
        }

        foreach (TMP_Text existing in Object.FindObjectsByType<TMP_Text>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (existing != null && existing.font != null)
            {
                return existing.font;
            }
        }

        return null;
    }

    private static string BuildText(RecipeAvailability availability)
    {
        RecipeInfo recipe = availability.Recipe;
        StringBuilder builder = new StringBuilder(768);

        builder.Append("<size=12><color=#D6B44A>UNDISCOVERED RECIPE</color></size>\n");
        builder.Append("<size=20><b>").Append(Safe(recipe.ProductName)).Append("</b></size>");
        if (recipe.QuantityCreated > 1)
        {
            builder.Append("   <size=13><color=#CFC6B8>x")
                .Append(recipe.QuantityCreated).Append("</color></size>");
        }
        builder.Append("\n\n<size=13><color=#CFC6B8>Ingredients</color></size>\n");

        foreach (IngredientAvailability ingredient in availability.Ingredients)
        {
            builder.Append("<color=#E8D9B0>• ").Append(Safe(ingredient.Name)).Append("</color>");
            builder.Append("  x").Append(ingredient.Required);
            builder.Append("   <size=12><color=#928B7E>inventory ")
                .Append(ingredient.InInventory);

            List<string> containers = new List<string>(ingredient.InContainers.Keys);
            containers.Sort(System.StringComparer.OrdinalIgnoreCase);
            foreach (string container in containers)
            {
                builder.Append(", ").Append(Safe(container)).Append(' ')
                    .Append(ingredient.InContainers[container]);
            }

            builder.Append("</color></size>");

            int stillNeeded = Mathf.Max(0, ingredient.Required - ingredient.Total);
            if (stillNeeded > 0)
            {
                builder.Append("   <size=12><color=#FF8A66>need ")
                    .Append(stillNeeded).Append(" more</color></size>");
            }

            builder.Append('\n');
        }

        builder.Append('\n');
        if (availability.FullyInInventory)
        {
            builder.Append("<color=#8FD07A>Complete set is in your inventory.</color>");
        }
        else
        {
            List<string> missing = new List<string>();
            foreach (IngredientAvailability ingredient in availability.Ingredients)
            {
                if (ingredient.MissingCompletely > 0)
                {
                    missing.Add(Safe(ingredient.Name) + " x" + ingredient.MissingCompletely);
                }
            }

            if (missing.Count > 0)
            {
                builder.Append("<color=#FF8A66>Still needed to complete:</color> ")
                    .Append(string.Join(", ", missing.ToArray()))
                    .Append('\n');
            }

            Dictionary<string, List<string>> byContainer =
                new Dictionary<string, List<string>>();
            foreach (IngredientAvailability ingredient in availability.Ingredients)
            {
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

            if (byContainer.Count > 0)
            {
                builder.Append(missing.Count > 0
                    ? "<color=#E0BE55>Also in storage:</color>\n"
                    : "<color=#E0BE55>All ingredients are owned, but these are in storage:</color>\n");

                List<string> containerNames = new List<string>(byContainer.Keys);
                containerNames.Sort(System.StringComparer.OrdinalIgnoreCase);
                foreach (string container in containerNames)
                {
                    builder.Append("<color=#CFC6B8>").Append(Safe(container))
                        .Append(":</color> ")
                        .Append(string.Join(", ", byContainer[container].ToArray()))
                        .Append('\n');
                }
            }

            if (missing.Count == 0 && byContainer.Count == 0)
            {
                builder.Append("<color=#FF8A66>Some ingredients are still missing.</color>");
            }
        }

        return builder.ToString().TrimEnd();
    }

    private static string Safe(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "?";
        }

        // Keep localized names from being interpreted as TMP rich-text tags.
        return value.Replace("<", "(").Replace(">", ")");
    }
}
