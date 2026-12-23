using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace LocalizationFramework;

/// <summary>
/// The menu fonts are letter sheets that only hold the letters the game needs itself. This adds the ones a translation needs
/// (ä, ö, ü...), made of the font's own letters and dots, on a second sheet. Only in memory: no game file is changed.
/// Unity's other text parts take missing letters from the fonts of Windows by themselves.
/// </summary>
internal static class Letters
{
    /// <summary>What to write for letters that a font can't show, for every font seen so far.</summary>
    private static readonly Dictionary<IntPtr, Dictionary<char, string>> Instead = new();

    private static readonly HashSet<string> Reported = new();
    private static readonly HashSet<string> Failed = new();

    /// <summary>After a change of language or level: look at the fonts again.</summary>
    public static void Reset() => Instead.Clear();

    /// <summary>Makes sure the font can show this text, and returns it with a stand-in for what it still can't show.</summary>
    public static string Fit(TMP_FontAsset font, string text, HashSet<char> wanted)
    {
        if (font is null || !text.Any(c => c > '~')) return text;
        if (!Instead.TryGetValue(font.Pointer, out var instead)) Instead[font.Pointer] = instead = Prepare(font, wanted);
        if (instead.Count == 0) return text;
        var sb = new StringBuilder(text.Length + 4);
        foreach (var c in text)
            if (instead.TryGetValue(c, out var other)) sb.Append(other);
            else sb.Append(c);
        return sb.ToString();
    }

    private static Dictionary<char, string> Prepare(TMP_FontAsset font, HashSet<char> wanted)
    {
        var instead = new Dictionary<char, string>();
        try
        {
            var glyphs = new Dictionary<uint, Glyph>();
            var table = font.m_GlyphTable;
            for (int i = 0; i < table.Count; i++) glyphs[table[i].index] = table[i];
            var has = new Dictionary<uint, uint>();
            var characters = font.m_CharacterTable;
            for (int i = 0; i < characters.Count; i++) has[characters[i].unicode] = characters[i].glyphIndex;

            var build = new List<char>();
            foreach (var c in wanted.OrderBy(c => c))
            {
                if (has.ContainsKey(c)) continue;
                char letter = Dots.Base(c);
                if (letter != '\0' && has.ContainsKey(letter) && has.ContainsKey('.') && !Failed.Contains(font.name)) build.Add(c);
                else if (Similar(c) is var other && other != c.ToString()) instead[c] = other;
            }

            string failed = null;
            if (build.Count > 0)
                try { Add(font, build, c => ShapeOf(glyphs[has[c]])); }
                catch (Exception e)
                {
                    failed = $"{e.GetType().Name}: {e.Message}";
                    Failed.Add(font.name);
                    foreach (var c in build) instead[c] = Similar(c);
                }

            if (build.Count == 0 && !Reported.Add(font.name)) return instead; // nothing new since the last level
            Reported.Add(font.name);
            var sheet = font.m_AtlasTextures[0];
            Plugin.L.LogInfo($"Font \"{font.name}\" ({has.Count} letters, sheet {sheet.width} x {sheet.height} {sheet.format}): " +
                (build.Count == 0 ? "nothing to add" : failed == null ? "added " + string.Join(" ", build) : $"could not add {string.Join(" ", build)} ({failed})") +
                (instead.Count == 0 ? "" : ", written differently: " + string.Join(", ", instead.Select(p => $"{p.Key} = {p.Value}"))));
        }
        catch (Exception e)
        {
            Util.Warn("font", e);
            foreach (var c in wanted) instead[c] = Similar(c);
        }
        return instead;
    }

    /// <summary>A letter that isn't in the font, written with plain ones.</summary>
    private static string Similar(char c)
    {
        switch (c)
        {
            case 'ß': return "ss";
            case 'ä': return "ae";
            case 'ö': return "oe";
            case 'ü': return "ue";
            case 'Ä': return "Ae";
            case 'Ö': return "Oe";
            case 'Ü': return "Ue";
            case 'ł': return "l";
            case 'Ł': return "L";
            case '„' or '“' or '”' or '«' or '»': return "\"";
            case '’' or '‘' or '‚': return "'";
            case '–' or '—': return "-";
            case '…': return "...";
        }
        try
        {
            var plain = c.ToString().Normalize(NormalizationForm.FormD); // é = e and an accent
            if (plain.Length > 1 && plain[0] <= '~') return plain[..1];
        }
        catch (ArgumentException) { }
        return c.ToString();
    }

    private static Shape ShapeOf(Glyph g)
    {
        var r = g.glyphRect;
        var m = g.metrics;
        return new Shape(r.x, r.y, r.width, r.height, m.width, m.height, m.horizontalBearingX, m.horizontalBearingY, m.horizontalAdvance);
    }

    /// <summary>Puts the new letters on a sheet of their own, as large as the first one (the font expects that), and tells the font about them.</summary>
    private static void Add(TMP_FontAsset font, List<char> letters, Func<char, Shape> shapeOf)
    {
        var sheets = font.m_AtlasTextures;
        var first = sheets[0];
        int width = font.m_AtlasWidth, height = font.m_AtlasHeight, border = font.m_AtlasPadding;
        if (first.width != width || first.height != height) throw new InvalidOperationException($"the sheet is {first.width} x {first.height}, the font says {width} x {height}");

        var (plans, pieces) = Dots.Arrange(letters, shapeOf, width, height, border);

        var sheet = new Texture2D(width, height, first.format, false, true)
        {
            name = first.name + " (Localization Framework)", hideFlags = HideFlags.HideAndDontSave, filterMode = first.filterMode, wrapMode = first.wrapMode
        };
        sheet.SetPixels32(new Il2CppStructArray<Color32>(width * height));
        sheet.Apply(false, true);
        foreach (var p in pieces)
            Graphics.CopyTexture(first, 0, 0, p.FromX, p.FromY, p.W, p.H, sheet, 0, 0, p.ToX, p.ToY);

        var more = new Il2CppReferenceArray<Texture2D>(sheets.Length + 1);
        for (int i = 0; i < sheets.Length; i++) more[i] = sheets[i];
        more[sheets.Length] = sheet;
        font.hideFlags |= HideFlags.DontUnloadUnusedAsset; // or it comes back from the disk without the new letters
        font.m_AtlasTextures = more;

        uint index = 50000;
        for (int i = 0; i < font.m_GlyphTable.Count; i++) index = Math.Max(index, font.m_GlyphTable[i].index + 1);
        for (int i = 0; i < letters.Count; i++, index++)
        {
            var s = plans[i];
            var glyph = new Glyph(index, new GlyphMetrics(s.Width, s.Height, s.Left, s.Top, s.Advance), new GlyphRect(s.X, s.Y, s.W, s.H), 1f, sheets.Length);
            font.m_GlyphTable.Add(glyph);
            font.m_CharacterTable.Add(new TMP_Character(letters[i], glyph));
        }
        font.ReadFontAssetDefinition(); // makes its lookup tables again
    }
}
