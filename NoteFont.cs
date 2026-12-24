using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace LocalizationFramework;

/// <summary>
/// Most notes are written in a typewriter font that knows few letters with accents: it shows ã, ç and ê as a, c and e, and letters
/// like ł or ж come from Arial. A note whose translation needs those gets another typewriter font, Courier New of Windows.
/// </summary>
internal static class NoteFont
{
    private const string Typewriter = "DraconianTypewritter001";
    /// <summary>Letters it shows without their accent, so that words are spelled wrong, and « », which it draws as empty space.</summary>
    private const string Wrong = "àâãçèêòôõùûšÀÂÃÇÈÊÌÎÒÔÕÙÛ«»";
    /// <summary>Letters it shows as they should be.</summary>
    private const string Right = "áäåæéëíïñóöøœúüýÿÁÄÅÆÉËÍÏÑÓÖØÚÜÝŸ¿¡";
    private const float Larger = 1.2f; // Courier's letters are that much lower at the same size

    private static readonly Dictionary<(IntPtr, int), FontStyle> Styles = new();
    private static Font _courier;
    private static bool _failed, _reported;

    /// <summary>The game has just put a note on the screen: its English text, its font and its size.</summary>
    public static void Choose(newspaper note)
    {
        var page = note.TextObject;
        if (!Util.Alive(page)) return;
        var key = (page.Pointer, page.GetInstanceID());
        if (Styles.Remove(key, out var before)) page.fontStyle = before; // the game sets the rest anew for every note, but not this
        if (_failed || Language.Words == null || page.font?.name != Typewriter) return;
        var text = Language.Words.Of(page.m_Text);
        if (text == null || !Needs(text)) return;
        var font = Courier();
        if (font is null) return;
        Styles[key] = page.fontStyle;
        page.font = font;
        page.fontStyle = FontStyle.Bold; // the plain one is very thin
        page.fontSize = (int)Math.Round(page.fontSize * Larger);
        if (_reported) return;
        _reported = true;
        Plugin.L.LogInfo($"Notes with letters the typewriter font doesn't have are shown in {string.Join(", ", font.fontNames)}, letters {page.fontSize} high");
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

    private static Font Courier()
    {
        if (Util.Alive(_courier)) return _courier;
        try
        {
            // What Font.CreateDynamicFontFromOSFont does. The game never uses that one, so only the engine's part of it is left.
            var font = new Font(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<Font>.NativeClassPtr));
            Font.Internal_CreateDynamicFont(font, new Il2CppStringArray(new[] { "Courier New" }), 32);
            font.hideFlags = HideFlags.HideAndDontSave;
            if (!Util.Alive(font.material)) throw new InvalidOperationException("it can't be drawn"); // would show blocks instead of letters
            return _courier = font;
        }
        catch (Exception e)
        {
            _failed = true;
            Plugin.L.LogWarning($"No other font for the notes, some letters lack their accent there: {e.GetType().Name}: {e.Message}");
            return null;
        }
    }
}
