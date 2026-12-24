using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LocalizationFramework;

/// <summary>
/// Japanese, Chinese and Korean in the game's old text parts (prompts, dialogues, notes), which take the signs their font doesn't have
/// from Windows. The engine asks its own list of fonts for them, and the same sign is written in another way in Japan and in China. So
/// the game's fonts get fonts of the right country to ask first. And the signs are higher than the lines of the game's text font are
/// apart, so those move apart.
/// </summary>
internal static class AsianText
{
    /// <summary>
    /// The first is what a Japanese Windows writes its own menus in, and like the second and the last part of every Windows since 10.
    /// The second is so thin that it looks faint next to the game's letters.
    /// </summary>
    private static readonly string[] ForJapanese = { "Yu Gothic UI", "Yu Gothic", "Meiryo", "MS Gothic" };
    /// <summary>The first is part of every Windows since 7, the next two are common elsewhere.</summary>
    private static readonly string[] ForKorean = { "Malgun Gothic", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Gulim" };
    /// <summary>The first two are part of every Windows since 8, like the last one, a thin book font.</summary>
    private static readonly string[] ForChinese = { "Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "WenQuanYi Micro Hei", "SimHei", "SimSun" };
    private const float Apart = 1.1f; // from line to line, as a multiple of the letters' size

    /// <summary>The fonts that have been changed (address and number, because an address is used again later), with their own names.</summary>
    private static readonly Dictionary<IntPtr, (int Id, Font Font, string[] Names)> Changed = new();
    private static bool _failed, _reported, _atSpaces;

    /// <summary>The signs this font doesn't have come from a font made for the language from now on.</summary>
    public static void Prefer(Font font, Words words)
    {
        if (_failed || font is null) return;
        int id = font.GetInstanceID();
        if (Changed.TryGetValue(font.Pointer, out var known) && known.Id == id) return;
        var (signs, better) = words.Korean ? ("Korean letters", ForKorean) : words.Chinese ? ("Chinese signs", ForChinese) : ("Japanese signs", ForJapanese);
        try
        {
            string[] own = font.fontNames;
            Changed[font.Pointer] = (id, font, own); // first, because Rename may draw texts in this font, which come here again
            if (!font.dynamic) return;
            Rename(font, own.Concat(better.Except(own)).ToArray()); // its own name stays the first one
            if (_reported) return;
            _reported = true;
            string[] here = Font.GetOSInstalledFontNames();
            Plugin.L.LogInfo($"{signs}: \"{font.name}\" asks {string.Join(", ", ((string[])font.fontNames).Skip(own.Length))}; on this computer there is " +
                (string.Join(", ", better.Where(here.Contains)) is { Length: > 0 } some ? some : "none of them, so they stay as the engine chooses them"));
        }
        catch (Exception e)
        {
            _failed = true;
            Plugin.L.LogWarning($"{signs} stay as the engine chooses them: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>Another language: the fonts get their own names back.</summary>
    public static void Forget()
    {
        foreach (var (_, font, names) in Changed.Values)
            try { if (Util.Alive(font) && font.dynamic) Rename(font, names); }
            catch (Exception e) { Util.Warn("font names", e); }
        Changed.Clear();
        _reported = false;
    }

    private static void Rename(Font font, string[] names)
    {
        font.fontNames = new Il2CppStringArray(names);
        // The engine has just emptied the sheet with the font's letters, but doesn't tell the texts that are on the screen already.
        // This is how it tells them when a sheet gets larger: they are drawn again.
        Font.InvokeTextureRebuilt_Internal(font);
    }

    /// <summary>Moves the lines of a text apart if they are too close together for these signs. Returns how it was, or null if nothing changed.</summary>
    public static float? Spread(FontData look)
    {
        var font = look?.m_Font;
        if (font is null || font.fontSize <= 0 || font.lineHeight <= 0) return null;
        float before = look.m_LineSpacing, line = font.lineHeight / (float)font.fontSize;
        if (before * line >= Apart) return null;
        look.m_LineSpacing = Apart / line;
        return before;
    }

    /// <summary>
    /// The menus' text parts (TextMesh Pro) end a line between any two Korean letters, as they do in Japanese. But Korean has spaces
    /// between its words, and lines end there. The setting is about Korean letters only, so it can stay like this.
    /// </summary>
    public static void EndLinesAtSpaces()
    {
        if (_atSpaces) return;
        _atSpaces = true;
        try { TMP_Settings.instance.m_UseModernHangulLineBreakingRules = true; }
        catch (Exception e) { Plugin.L.LogWarning($"Lines in the menus may end in the middle of a Korean word: {e.GetType().Name}: {e.Message}"); }
    }
}
