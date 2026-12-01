using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SulfurCookingAssistant;

[BepInPlugin(Guid, Name, Version)]
[BepInProcess("Sulfur.exe")]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Guid = "sulfur.cooking_assistant";
    public const string Name = "Sulfur Cooking Assistant";
    public const string Version = "1.0.30";

    internal static ManualLogSource Log { get; private set; }

    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<bool> ShowTooltips;
    internal static ConfigEntry<bool> ShowMissingOnHover;
    internal static ConfigEntry<bool> ShowBaseCount;

    private Harmony harmony;

    private void Awake()
    {
        Log = Logger;

        Enabled = Config.Bind("General", "Enabled", true,
            "Outline owned ingredients that complete an undiscovered cooking recipe.");
        ShowTooltips = Config.Bind("General", "ShowTooltips", true,
            "Append cooking-guide details to the game's own item tooltip.");
        ShowMissingOnHover = Config.Bind("General", "ShowMissingOnHover", true,
            "Also show an undiscovered recipe and its missing ingredients when hovering an ingredient that is not outlined yet.");
        ShowBaseCount = Config.Bind("General", "ShowBaseCount", true,
            "Show how many of the hovered item are stored in base storage.");

        if (!Enabled.Value)
        {
            Log.LogInfo("Disabled by config.");
            return;
        }

        harmony = new Harmony(Guid);
        harmony.PatchAll(typeof(Plugin).Assembly);
        gameObject.AddComponent<CookingAssistantController>();

        Log.LogInfo(Name + " " + Version + " loaded.");
    }

    private void OnDestroy()
    {
        if (harmony != null)
        {
            harmony.UnpatchSelf();
            harmony = null;
        }
    }
}














