using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace LocalizationFramework;

/// <summary>
/// The menu fonts are letter sheets that only hold the letters the game needs itself. This adds the ones a translation needs
/// (ä, ö, ü...), made of the font's own letters and dots, on a second sheet. Everything else that is missing (Russian, Japanese,
/// é, ł...) is drawn from the font that comes with the mod, on more sheets, when it is needed, and Korean from the font every Windows
/// has for it. Only in memory: no game file is changed.
/// Unity's other text parts take missing letters from the fonts of Windows by themselves.
/// </summary>
internal static class Letters
{
    /// <summary>What a menu font can show by now.</summary>
    private sealed class Known
    {
        public readonly HashSet<char> Has = new();
        /// <summary>What to write for letters it can't show.</summary>
        public Dictionary<char, string> Instead = new();
    }

    /// <summary>The last sheet with letters of the spare fonts, for one menu font: more letters go there until it is full.</summary>
    private sealed class Sheet
    {
        public Texture2D Texture;
        public int Number;
        public Il2CppStructArray<Color32> Pixels;
        public Rows Rows;
    }

    private const int AllAtOnce = 200; // an alphabet: all its letters are drawn at the start, not text by text

    private static readonly Dictionary<IntPtr, Known> Fonts = new();
    private static readonly Dictionary<IntPtr, Sheet> Sheets = new();
    private static readonly HashSet<string> Reported = new();
    private static readonly HashSet<string> Failed = new(), FailedSpare = new();
    private static readonly List<SpareFont> Spares = new();
    private static Queue<string> _fontFiles; // those not looked at yet
    private static int _drawn, _drawnReported;
    private static double _drawnMs;

    /// <summary>After a change of language or level: look at the fonts again.</summary>
    public static void Reset() => Fonts.Clear();

    /// <summary>Makes sure the font can show this text, and returns it with a stand-in for what it still can't show.</summary>
    public static string Fit(TMP_FontAsset font, string text, HashSet<char> wanted)
    {
        if (font is null || !text.Any(c => c > '~')) return text;
        if (!Fonts.TryGetValue(font.Pointer, out var known))
        {
            Fonts[font.Pointer] = known = new Known();
            known.Instead = Prepare(font, wanted, known.Has);
            if (wanted.Count <= AllAtOnce) Draw(font, wanted, known);
        }
        Draw(font, text, known);
        if (known.Instead.Count == 0) return text;
        var sb = new StringBuilder(text.Length + 4);
        foreach (var c in text)
            if (known.Instead.TryGetValue(c, out var other)) sb.Append(other);
            else sb.Append(c);
        return sb.ToString();
    }

    private static Dictionary<char, string> Prepare(TMP_FontAsset font, HashSet<char> wanted, HashSet<char> shown)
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
                else if (Fixed(c) is { } other) instead[c] = other; // everything else comes from the spare fonts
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

            foreach (var c in has.Keys) if (c <= char.MaxValue) shown.Add((char)c);
            if (failed == null) shown.UnionWith(build);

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

    // ------------------------------------------------------------------ the spare fonts

    /// <summary>
    /// The mod's own font, then any other .ttf somebody has put next to it, and then the Korean one of Windows, which is too large to
    /// come with the mod.
    /// </summary>
    private static IEnumerable<string> FontFiles()
    {
        var folder = Path.Combine(Path.GetDirectoryName(typeof(Letters).Assembly.Location) ?? ".", "Fonts");
        var own = Path.Combine(folder, "MPLUS1p-Medium.ttf");
        yield return own;
        if (Directory.Exists(folder))
            foreach (var other in Directory.GetFiles(folder, "*.ttf").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                if (!other.Equals(own, StringComparison.OrdinalIgnoreCase)) yield return other;
        foreach (var korean in new[] { "malgunbd.ttf", "malgun.ttf" }) // the bold one goes better with the menus' strong letters
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), korean);
    }

    /// <summary>The spare font with this number, or null when there are no more. A file is only read when somebody asks for it.</summary>
    private static SpareFont Spare(int number)
    {
        while (Spares.Count <= number)
        {
            _fontFiles ??= new Queue<string>(FontFiles());
            if (!_fontFiles.TryDequeue(out var file)) return null;
            try
            {
                Spares.Add(new SpareFont(File.ReadAllBytes(file)));
                Plugin.L.LogInfo($"Letters the menu fonts don't have come from {Path.GetFileName(file)}{(number == 0 ? "" : " too")}");
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"{Path.GetFileName(file)} can't be used for letters the menu fonts don't have: {e.Message}");
            }
        }
        return Spares[number];
    }

    /// <summary>Draws the letters of a text that the menu font doesn't have yet.</summary>
    private static void Draw(TMP_FontAsset font, IEnumerable<char> text, Known known)
    {
        List<char> missing = null;
        foreach (var c in text)
        {
            if (c <= '~' || known.Has.Contains(c) || known.Instead.ContainsKey(c)) continue;
            if (char.IsWhiteSpace(c) || char.IsControl(c)) known.Instead[c] = " "; // the wide space of Japanese, for example
            else (missing ??= new()).Add(c);
        }
        if (missing == null) return;

        long start = Stopwatch.GetTimestamp();
        var letters = missing.Distinct().OrderBy(c => c).ToList();
        try
        {
            if (!FailedSpare.Contains(font.name)) AddDrawn(font, letters, known);
        }
        catch (Exception e)
        {
            FailedSpare.Add(font.name);
            Plugin.L.LogWarning($"Font \"{font.name}\": could not draw more letters ({e.GetType().Name}: {e.Message})");
        }
        foreach (var c in letters) // not in the spare fonts either
            if (!known.Has.Contains(c)) known.Instead[c] = Similar(c);
        if (letters.Any(c => c is >= '\uAC00' and <= '\uD7A3' && !known.Has.Contains(c)) && Reported.Add("Korean"))
            Plugin.L.LogWarning("The menus can't show Korean letters: this computer lacks the font Malgun Gothic (malgun.ttf). Any other .ttf font with Korean letters works too, in the mod's folder \"Fonts\"");
        _drawnMs += (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }

    private static void AddDrawn(TMP_FontAsset font, List<char> letters, Known known)
    {
        float capital = 0, small = 0;
        uint indexH = 0, indexX = 0, index = 50000;
        for (int i = 0; i < font.m_CharacterTable.Count; i++)
        {
            var c = font.m_CharacterTable[i];
            if (c.unicode == 'H') indexH = c.glyphIndex;
            else if (c.unicode == 'x') indexX = c.glyphIndex;
        }
        for (int i = 0; i < font.m_GlyphTable.Count; i++)
        {
            var g = font.m_GlyphTable[i];
            if (g.index == indexH) capital = g.metrics.height;
            if (g.index == indexX) small = g.metrics.height;
            index = Math.Max(index, g.index + 1);
        }
        if (capital < 5) throw new InvalidOperationException("the font has no H to go by");

        int width = font.m_AtlasWidth, height = font.m_AtlasHeight, mode = (int)font.m_AtlasRenderMode;
        bool fades = (mode & 0x60) != 0; // SDF or SDFAA; the others are plain pictures of letters
        var fittings = new List<Fitting>();
        Fitting With(char c) // the first of the spare fonts that has it
        {
            for (int i = 0; ; i++)
            {
                if (i == fittings.Count)
                {
                    if (Spare(i) is not { } spare) return null;
                    fittings.Add(new Fitting(spare, capital, small, font.m_AtlasPadding, fades));
                }
                if (fittings[i].Has(c)) return fittings[i];
            }
        }
        if (!Sheets.TryGetValue(font.Pointer, out var sheet) || sheet.Number >= font.m_AtlasTextures.Length || font.m_AtlasTextures[sheet.Number]?.Pointer != sheet.Texture.Pointer) sheet = null;

        var done = new List<char>();
        foreach (var c in letters)
        {
            if (With(c) is not { } match) continue;
            var d = match.Draw(c);
            int w = d.W + 2 * d.Border, h = d.H + 2 * d.Border, x = 0, y = 0;
            if (sheet == null || !sheet.Rows.Place(w, h, out x, out y))
            {
                if (sheet != null) Show(sheet);
                sheet = NewSheet(font, width, height);
                if (!sheet.Rows.Place(w, h, out x, out y)) throw new InvalidOperationException($"a letter of {w} x {h} doesn't fit on a sheet of {width} x {height}");
            }
            for (int r = 0; r < h; r++)
                for (int i = 0; i < w; i++)
                {
                    byte a = d.Pixels[r * w + i];
                    if (a != 0) sheet.Pixels[(y + r) * width + x + i] = new Color32(a, a, a, a);
                }
            var glyph = new Glyph(index++, new GlyphMetrics(d.W, d.H, d.Left, d.Top, d.Advance), new GlyphRect(x + d.Border, y + d.Border, d.W, d.H), match.Scale, sheet.Number);
            font.m_GlyphTable.Add(glyph);
            font.m_CharacterTable.Add(new TMP_Character(c, glyph));
            known.Has.Add(c);
            done.Add(c);
        }
        if (done.Count == 0) return;
        Show(sheet);
        font.ReadFontAssetDefinition(); // makes its lookup tables again
        _drawn += done.Count;
        if (Reported.Add(font.name + " drawn"))
            Plugin.L.LogInfo($"Font \"{font.name}\" (H {capital:0.#}, x {small:0.#}, border {font.m_AtlasPadding}, mode {mode}): {done.Count} letters drawn from the spare fonts, sheet {sheet.Number}: {string.Concat(done.Take(40))}");
    }

    private static Sheet NewSheet(TMP_FontAsset font, int width, int height)
    {
        var sheets = font.m_AtlasTextures;
        var first = sheets[0];
        if (first.width != width || first.height != height) throw new InvalidOperationException($"the sheet is {first.width} x {first.height}, the font says {width} x {height}");
        var sheet = new Sheet
        {
            Texture = new Texture2D(width, height, first.format, false, true)
            {
                name = $"{first.name} (Localization Framework {sheets.Length})", hideFlags = HideFlags.HideAndDontSave, filterMode = first.filterMode, wrapMode = first.wrapMode
            },
            Number = sheets.Length, Pixels = new Il2CppStructArray<Color32>(width * height), Rows = new Rows(width, height)
        };
        AddSheet(font, sheet.Texture);
        return Sheets[font.Pointer] = sheet;
    }

    private static void Show(Sheet sheet)
    {
        sheet.Texture.SetPixels32(sheet.Pixels);
        sheet.Texture.Apply(false, false);
    }

    private static void AddSheet(TMP_FontAsset font, Texture2D sheet)
    {
        var sheets = font.m_AtlasTextures;
        var more = new Il2CppReferenceArray<Texture2D>(sheets.Length + 1);
        for (int i = 0; i < sheets.Length; i++) more[i] = sheets[i];
        more[sheets.Length] = sheet;
        font.hideFlags |= HideFlags.DontUnloadUnusedAsset; // or it comes back from the disk without the new letters
        font.m_AtlasTextures = more;
    }

    /// <summary>For the log, now and then: how many letters were drawn and how long that took.</summary>
    public static string Report()
    {
        if (_drawn == _drawnReported) return "";
        _drawnReported = _drawn;
        return $"; {_drawn} letters drawn in {_drawnMs:0.0} ms";
    }

    // ------------------------------------------------------------------ stand-ins

    /// <summary>Signs that are always written with plain ones, so they look like the rest of the menu font.</summary>
    private static string Fixed(char c) => "ß„“”’‘‚–—…".IndexOf(c) >= 0 ? Similar(c) : null;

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

        AddSheet(font, sheet);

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
