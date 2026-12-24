using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace LocalizationFramework;

/// <summary>
/// Japanese in the game's old text parts (prompts, dialogues, notes), which take the signs their font doesn't have from Windows.
/// The engine asks its own list of fonts for them, and the first one there that knows Japanese is a Chinese font: it writes many
/// signs in another way. So the game's fonts get Japanese ones to ask first. And the signs are higher than the lines of the game's
/// text font are apart, so those move apart.
/// </summary>
internal static class Japanese
{
    /// <summary>
    /// The first is what a Japanese Windows writes its own menus in, and like the second and the last part of every Windows since 10.
    /// The second is so thin that it looks faint next to the game's letters.
    /// </summary>
    private static readonly string[] Better = { "Yu Gothic UI", "Yu Gothic", "Meiryo", "MS Gothic" };
    private const float Apart = 1.1f; // from line to line, as a multiple of the letters' size

    /// <summary>The fonts that have been changed (address and number, because an address is used again later), with their own names.</summary>
    private static readonly Dictionary<IntPtr, (int Id, Font Font, string[] Names)> Changed = new();
    private static bool _failed, _reported;

    /// <summary>The signs this font doesn't have come from a Japanese font from now on.</summary>
    public static void Prefer(Font font)
    {
        if (_failed || font is null) return;
        int id = font.GetInstanceID();
        if (Changed.TryGetValue(font.Pointer, out var known) && known.Id == id) return;
        try
        {
            string[] own = font.fontNames;
            Changed[font.Pointer] = (id, font, own); // first, because Rename may draw texts in this font, which come here again
            if (!font.dynamic) return;
            Rename(font, own.Concat(Better.Except(own)).ToArray()); // its own name stays the first one
            if (_reported) return;
            _reported = true;
            string[] here = Font.GetOSInstalledFontNames();
            Plugin.L.LogInfo($"Japanese signs: \"{font.name}\" asks {string.Join(", ", ((string[])font.fontNames).Skip(own.Length))}; on this computer there is " +
                (string.Join(", ", Better.Where(here.Contains)) is { Length: > 0 } some ? some : "none of them, so they stay as the engine chooses them"));
        }
        catch (Exception e)
        {
            _failed = true;
            Plugin.L.LogWarning($"Japanese signs stay as the engine chooses them: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>Another language: the fonts get their own names back.</summary>
    public static void Forget()
    {
        foreach (var (_, font, names) in Changed.Values)
            try { if (Util.Alive(font) && font.dynamic) Rename(font, names); }
            catch (Exception e) { Util.Warn("font names", e); }
        Changed.Clear();
    }

    private static void Rename(Font font, string[] names)
    {
        font.fontNames = new Il2CppStringArray(names);
        // The engine has just emptied the sheet with the font's letters, but doesn't tell the texts that are on the screen already.
        // This is how it tells them when a sheet gets larger: they are drawn again.
        Font.InvokeTextureRebuilt_Internal(font);
    }

    /// <summary>Moves the lines of a text apart if they are too close together for Japanese. Returns how it was, or null if nothing changed.</summary>
    public static float? Spread(FontData look)
    {
        var font = look?.m_Font;
        if (font is null || font.fontSize <= 0 || font.lineHeight <= 0) return null;
        float before = look.m_LineSpacing, line = font.lineHeight / (float)font.fontSize;
        if (before * line >= Apart) return null;
        look.m_LineSpacing = Apart / line;
        return before;
    }
}
