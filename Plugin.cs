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
    public const string Version = "1.2.1";

    internal static ManualLogSource L;
    internal static ConfigEntry<string> Chosen;
    internal static ConfigEntry<bool> ListNewTexts;
    internal static ConfigEntry<string> NotesFont;

    public override void Load()
    {
        L = Log;
        // "Hidden" keeps these two out of the Mod Configurator: the language has its own place, the flag on the main menu.
        Chosen = Config.Bind("General", "Language", Language.English, new ConfigDescription(
            "The language of the game's texts, English = the game as it is. You choose it with the flag on the main menu. " +
            "Every language is a folder in BepInEx\\plugins\\LocalizationFramework\\Languages.", new AcceptableValueList<string>(Language.All), "Hidden"));
        ListNewTexts = Config.Bind("General", "ListNewTexts", true, new ConfigDescription(
            "For translators: texts the game shows that have no translation yet are added to \"_new texts.txt\" in the folder of the language.", null, "Hidden"));
        NotesFont = Config.Bind("General", "NotesFont", NoteFont.Courier, new ConfigDescription(
            "The font for notes in letters the game's typewriter font doesn't have, like Russian ones. Type the name of a font file (.ttf or .otf) " +
            "you have put into BepInEx\\plugins\\LocalizationFramework\\Fonts, or of a font that is installed in Windows. " +
            $"{NoteFont.Game} = the font in the game's files (choose that if you have replaced it yourself). " +
            $"{NoteFont.Courier} = the font the language asks for, if it does. Notes you open after that have it."));

        Language.Load(Chosen.Value);
        Patches.Apply();
        Chosen.SettingChanged += (_, _) =>
        {
            Language.Load(Chosen.Value);
            Letters.Reset();
            AsianText.Forget();
            NoteFont.Reset();
            Patches.Redraw();
            FlagMenu.Reset();
        };
        NotesFont.SettingChanged += (_, _) => NoteFont.Reset();
        Log.LogInfo($"{Name} {Version} loaded.");
    }
}
