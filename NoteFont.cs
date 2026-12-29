using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace LocalizationFramework;

/// <summary>
/// Most notes are written in a typewriter font that knows few letters with accents: it shows ã, ç and ê as a, c and e, and letters
/// like ł or ж come from Arial. A note whose translation needs those gets another font: Courier New, the typewriter font of Windows,
/// the one the language asks for, or the one the player has chosen. It can't be seen here whether somebody has put another typewriter font into the game's files, so for
/// that there is the choice "Game": the notes keep the font they have.
/// </summary>
internal static class NoteFont
{
    /// <summary>What the setting says for the font in the game's files.</summary>
    public const string Game = "Game";
    public const string Courier = "Courier New";
    private const string Typewriter = "DraconianTypewritter001";
    /// <summary>Letters it shows without their accent, so that words are spelled wrong, and « », which it draws as empty space.</summary>
    private const string Wrong = "àâãçèêòôõùûšÀÂÃÇÈÊÌÎÒÔÕÙÛ«»";
    /// <summary>Letters it shows as they should be.</summary>
    private const string Right = "áäåæéëíïñóöøœúüýÿÁÄÅÆÉËÍÏÑÓÖØÚÜÝŸ¿¡";
    private const float Larger = 1.2f; // Courier's letters are that much lower at the same size

    private static readonly Dictionary<(IntPtr, int), FontStyle> Styles = new();
    /// <summary>The fonts made so far, by the name of the installed font or the path of the file. Null for one that can't be used.</summary>
    private static readonly Dictionary<string, Font> Made = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>What the names asked for so far have led to: an installed font, the path of a file, or null.</summary>
    private static readonly Dictionary<string, string> Found = new(StringComparer.OrdinalIgnoreCase);
    private static bool _reported;

    /// <summary>Another font or language has been chosen: the next note that is opened gets it, and what was missing is looked for again.</summary>
    public static void Reset()
    {
        _reported = false;
        Found.Clear();
        foreach (var name in Made.Where(m => m.Value is null).Select(m => m.Key).ToArray()) Made.Remove(name);
    }

    /// <summary>The game has just put a note on the screen: its English text, its font and its size.</summary>
    public static void Choose(newspaper note)
    {
        var page = note.TextObject;
        if (!Util.Alive(page)) return;
        var key = (page.Pointer, page.GetInstanceID());
        if (Styles.Remove(key, out var before)) page.fontStyle = before; // the game sets the rest anew for every note, but not this
        var name = Plugin.NotesFont.Value.Trim();
        if (name.Length == 0 || name.Equals(Courier, StringComparison.OrdinalIgnoreCase)) name = Language.NotesFont ?? Courier; // nothing chosen
        if (name.Equals(Game, StringComparison.OrdinalIgnoreCase) || Language.Words == null || page.font?.name != Typewriter) return;
        var text = Language.Words.Of(page.m_Text);
        if (text == null || !Needs(text)) return;
        var font = Chosen(ref name);
        if (font is null) return;
        Styles[key] = page.fontStyle;
        page.font = font;
        if (name == Courier) page.fontStyle = FontStyle.Bold; // the plain one is very thin
        if (name.StartsWith("Courier", StringComparison.OrdinalIgnoreCase)) page.fontSize = (int)Math.Round(page.fontSize * Larger);
        if (_reported) return;
        _reported = true;
        Plugin.L.LogInfo($"Notes with letters the typewriter font doesn't have are shown in {(Path.IsPathRooted(name) ? $"{Path.GetFileName(name)} from {Path.GetDirectoryName(name)}" : name)}, letters {page.fontSize} high");
    }

    /// <summary>Whether the typewriter font spoils this text: any letter without its accent, or more than one in a hundred from Arial.</summary>
    internal static bool Needs(string text)
    {
        int other = 0;
        foreach (var c in text)
        {
            if (Wrong.IndexOf(c) >= 0) return true;
            if (c is > '~' and < '\u2000' && char.IsLetter(c) && Right.IndexOf(c) < 0) other++;
        }
        return other * 100 > text.Length;
    }

    /// <summary>The font of that name, or Courier New if there is none. Null if that can't be used either.</summary>
    private static Font Chosen(ref string name)
    {
        if (!name.Equals(Courier, StringComparison.OrdinalIgnoreCase))
        {
            var place = Look(name);
            if (place != null && Make(place) is { } font)
            {
                name = place;
                return font;
            }
            if (place == null && !_reported)
                Plugin.L.LogWarning($"There is no font \"{name}\" for the notes, so they stay in {Courier}. Put its file (.ttf or .otf) into {Fonts} and set NotesFont to the name of the file");
        }
        name = Courier;
        return Make(name);
    }

    private static string Fonts => Path.Combine(Path.GetDirectoryName(typeof(NoteFont).Assembly.Location) ?? ".", "Fonts");

    /// <summary>Where the font of that name is: a file that came with the language or lies in the mod's folder, or a font of Windows.</summary>
    private static string Look(string name)
    {
        if (Found.TryGetValue(name, out var place)) return place;
        place = FontFile.Find(name, Language.Folder, Fonts);
        // The engine would take any other font for a name it doesn't know, without a word.
        place ??= Array.Find((string[])Font.GetOSInstalledFontNames(), n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        // It only knows the family names of fonts that are installed for all users. The others can be read as files.
        place ??= FontFile.Find(name, Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"));
        return Found[name] = place;
    }

    private static Font Make(string place)
    {
        if (Made.TryGetValue(place, out var font) && (font is null || Util.Alive(font) && Util.Alive(font.material))) return font;
        try
        {
            font = Path.IsPathRooted(place) ? FromFile(place) : Installed(place);
            font.hideFlags = HideFlags.HideAndDontSave;
            if (!Util.Alive(font.material)) throw new InvalidOperationException("it can't be drawn"); // would show blocks instead of letters
            return Made[place] = font;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"The font {place} can't be used for the notes: {e.GetType().Name}: {e.Message}");
            return Made[place] = null;
        }
    }

    private static Font Installed(string name)
    {
        // What Font.CreateDynamicFontFromOSFont does. The game never uses that one, so only the engine's part of it is left.
        var font = new Font(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<Font>.NativeClassPtr));
        Font.Internal_CreateDynamicFont(font, new Il2CppStringArray(new[] { name }), 32);
        return font;
    }

    private static Font FromFile(string file)
    {
        var bytes = new FontFile(File.ReadAllBytes(file)).Bundle(Path.GetFileNameWithoutExtension(file), Courier);
        var bundle = AssetBundle.LoadFromMemory_Internal(new Il2CppStructArray<byte>(bytes), 0);
        if (!Util.Alive(bundle)) throw new InvalidOperationException("the game doesn't take it");
        try
        {
            var font = bundle.LoadAsset_Internal(FontFile.Asset, Il2CppType.Of<Font>())?.TryCast<Font>();
            return Util.Alive(font) ? font : throw new InvalidOperationException("the game doesn't find the font in it");
        }
        finally { bundle.Unload(false); } // the font stays
    }
}
