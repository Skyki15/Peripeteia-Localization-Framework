using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace LocalizationFramework;

/// <summary>
/// Shows the game's texts in another language. A language is a folder with text files and a picture of its flag, nothing else.
/// </summary>
[BepInPlugin(Guid, Name, Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "community.peripeteia.localizationframework";
    public const string Name = "Localization Framework";
    public const string Version = "1.0.0";

    internal static ManualLogSource L;
    internal static ConfigEntry<string> Chosen;
    internal static ConfigEntry<bool> ListNewTexts;

    public override void Load()
    {
        L = Log;
        // "Hidden" keeps both out of the Mod Configurator: the language has its own place, the flag on the main menu.
        Chosen = Config.Bind("General", "Language", Language.English, new ConfigDescription(
            "The language of the game's texts, English = the game as it is. You choose it with the flag on the main menu. " +
            "Every language is a folder in BepInEx\\plugins\\LocalizationFramework\\Languages.", new AcceptableValueList<string>(Language.All), "Hidden"));
        ListNewTexts = Config.Bind("General", "ListNewTexts", true, new ConfigDescription(
            "For translators: texts the game shows that have no translation yet are added to \"_new texts.txt\" in the folder of the language.", null, "Hidden"));

        Language.Load(Chosen.Value);
        Patches.Apply();
        Chosen.SettingChanged += (_, _) =>
        {
            Language.Load(Chosen.Value);
            Letters.Reset();
            AsianText.Forget();
            Patches.Redraw();
            FlagMenu.Reset();
        };
        Log.LogInfo($"{Name} {Version} loaded.");
    }
}
