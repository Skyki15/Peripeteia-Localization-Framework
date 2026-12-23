using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace LocalizationFramework;

/// <summary>
/// Shows the game's texts in another language. A language is a folder with text files, nothing else.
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
        Chosen = Config.Bind("General", "Language", Language.English, new ConfigDescription(
            "The language of the game's texts, English = the game as it is. Every language is a folder in BepInEx\\plugins\\LocalizationFramework\\Languages. " +
            "Switching to English and back also reads the files again.", new AcceptableValueList<string>(Language.Available())));
        ListNewTexts = Config.Bind("General", "ListNewTexts", true,
            "For translators: texts the game shows that have no translation yet are added to \"_new texts.txt\" in the folder of the language.");

        Language.Load(Chosen.Value);
        Patches.Apply();
        Chosen.SettingChanged += (_, _) =>
        {
            Language.Load(Chosen.Value);
            Letters.Reset();
            Patches.Redraw();
        };
        Log.LogInfo($"{Name} {Version} loaded.");
    }
}
