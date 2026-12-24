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
/// é, ł...) is drawn from the font that comes with the mod, on more sheets, when it is needed, and Korean and Chinese from the fonts
/// every Windows has for them. Only in memory: no game file is changed.
/// Unity's other text parts take missing letters from the fonts of Windows by themselves.
/// </summary>
internal static class Letters
{
    /// <summary>What a menu font can show by now.</summary>
    private sealed class Known
    {
        public readonly HashSet<char> Has = new();
        /// <summary>For a Chinese text: the signs it shares with Japanese are written a little differently.</summary>
        public bool Chinese;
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
    /// <summary>Marks that are as wide as a sign in Chinese, so they come from the same font there.</summary>
    private const string ChineseMarks = "“”‘’…—·";
    /// <summary>A sign that only a font made for mainland China has: the first font with it is asked first for Chinese texts.</summary>
    private const char OnlyChinese = '这';

    private static readonly Dictionary<IntPtr, Known> Fonts = new();
    private static readonly Dictionary<IntPtr, Sheet> Sheets = new();
    private static readonly HashSet<string> Reported = new();
    private static readonly HashSet<string> Failed = new(), FailedSpare = new();
    /// <summary>The square signs drawn so far for each menu font, in the Chinese form and in the other one.</summary>
    private static readonly Dictionary<IntPtr, Dictionary<(char Sign, bool Chinese), Glyph>> Signs = new();
    /// <summary>The spare fonts read so far, by file. Null for a file that can't be used.</summary>
    private static readonly Dictionary<string, SpareFont> Spares = new(StringComparer.OrdinalIgnoreCase);
    private static string[] _forChinese, _forAll; // the files, in the order they are asked
    private static int _drawn, _drawnReported;
    private static double _drawnMs;

    /// <summary>After a change of language or level: look at the fonts again.</summary>
    public static void Reset() => Fonts.Clear();

    /// <summary>Makes sure the font can show this text, and returns it with a stand-in for what it still can't show.</summary>
    public static string Fit(TMP_FontAsset font, string text, Words words)
    {
        var wanted = words.SpecialLetters;
        if (font is null || !text.Any(c => c > '~')) return text;
        if (text.IndexOf(Words.FixedSpace) >= 0 && font.name.StartsWith(Words.WhiteRabbit, StringComparison.Ordinal)) text = Words.Straight(text);
        if (!Fonts.TryGetValue(font.Pointer, out var known))
        {
            Fonts[font.Pointer] = known = new Known { Chinese = words.Chinese };
            known.Instead = Prepare(font, wanted, known);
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

    private static Dictionary<char, string> Prepare(TMP_FontAsset font, HashSet<char> wanted, Known known)
    {
        var shown = known.Has;
        var instead = new Dictionary<char, string>();
        try
        {
            var glyphs = new Dictionary<uint, Glyph>();
            var table = font.m_GlyphTable;
            for (int i = 0; i < table.Count; i++) glyphs[table[i].index] = table[i];
            var has = new Dictionary<uint, uint>();
            var characters = font.m_CharacterTable;
            Signs.TryGetValue(font.Pointer, out var signs);
            for (int i = 0; i < characters.Count; i++)
            {
                var c = characters[i];
                if (signs != null && c.unicode <= char.MaxValue)
                {
                    // Drawn for the language before this one, perhaps in the other form: then it takes the right one, or waits for it.
                    if (signs.TryGetValue(((char)c.unicode, known.Chinese), out var right)) PointAt(c, right);
                    else if (signs.ContainsKey(((char)c.unicode, !known.Chinese))) continue;
                }
                has[c.unicode] = c.glyphIndex;
            }
            bool ownMarks = known.Chinese && ForChinese() != null;
            if (wanted.Contains(Words.FixedSpace) && !has.ContainsKey(Words.FixedSpace) && has.TryGetValue(' ', out var space))
            {
                // The space before a French ? looks like the font's own one. TextMesh Pro sees by its number that no line may end there.
                characters.Add(new TMP_Character(Words.FixedSpace, glyphs[space]));
                has[Words.FixedSpace] = space;
                font.ReadFontAssetDefinition(); // makes its lookup tables again
            }

            var build = new List<char>();
            foreach (var c in wanted.OrderBy(c => c))
            {
                if (has.ContainsKey(c)) continue;
                char letter = Dots.Base(c);
                if (letter != '\0' && has.ContainsKey(letter) && has.ContainsKey('.') && !Failed.Contains(font.name)) build.Add(c);
                else if (Fixed(c) is { } other && !(ownMarks && ChineseMarks.IndexOf(c) >= 0)) instead[c] = other; // everything else comes from the spare fonts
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
    /// The files to take letters from: the mod's own font, then any other one somebody has put next to it, and then the Korean and the
    /// Chinese ones of Windows, which are too large to come with the mod. The bold ones go better with the menus' strong letters.
    /// </summary>
    private static void FindFonts()
    {
        if (_forAll != null) return;
        var folder = Path.Combine(Path.GetDirectoryName(typeof(Letters).Assembly.Location) ?? ".", "Fonts");
        var own = Path.Combine(folder, "MPLUS1p-Medium.ttf");
        var others = !Directory.Exists(folder) ? new string[0] : Directory.GetFiles(folder)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".ttf" or ".ttc" && !f.Equals(own, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        string[] In(params string[] names) => names.Select(n => Path.Combine(windows, n)).ToArray();
        _forChinese = others.Concat(In("msyhbd.ttc", "msyh.ttc", "msyhbd.ttf", "msyh.ttf", "simhei.ttf", "simsun.ttc")).ToArray();
        _forAll = new[] { own }.Concat(others).Concat(In("malgunbd.ttf", "malgun.ttf")).ToArray();
    }

    /// <summary>A spare font, or null if it can't be used. A file is only read when somebody asks for it.</summary>
    private static SpareFont Spare(string file)
    {
        if (Spares.TryGetValue(file, out var font)) return font;
        if (file != _forAll[0] && !File.Exists(file)) return Spares[file] = null; // not every computer has every one of them
        try
        {
            font = new SpareFont(File.ReadAllBytes(file));
            Plugin.L.LogInfo($"Letters the menu fonts don't have come from {Path.GetFileName(file)}{(Spares.Values.Any(f => f != null) ? " too" : "")}");
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"{Path.GetFileName(file)} can't be used for letters the menu fonts don't have: {e.Message}");
        }
        return Spares[file] = font;
    }

    /// <summary>The font for Chinese texts, or null if this computer has none.</summary>
    private static SpareFont ForChinese()
    {
        FindFonts();
        return _forChinese.Select(Spare).FirstOrDefault(f => f != null && f.Has(OnlyChinese));
    }

    /// <summary>Whether a sign fills a square. The marks only do that in Chinese.</summary>
    private static bool IsSquare(char c, bool chinese) => c >= '\u2E80' || chinese && ChineseMarks.IndexOf(c) >= 0;
    private static bool IsHangul(char c) => c is >= '\uAC00' and <= '\uD7A3';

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
        if (letters.Any(c => IsHangul(c) && !known.Has.Contains(c)) && Reported.Add("Korean"))
            Plugin.L.LogWarning("The menus can't show Korean letters: this computer lacks the font Malgun Gothic (malgun.ttf). Any other .ttf font with Korean letters works too, in the mod's folder \"Fonts\"");
        if (known.Chinese && letters.Any(c => IsSquare(c, false) && !known.Has.Contains(c)) && Reported.Add("Chinese"))
            Plugin.L.LogWarning("The menus can't show all Chinese signs: this computer lacks the font Microsoft YaHei (msyh.ttc). Any other .ttf font with Chinese signs works too, in the mod's folder \"Fonts\"");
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
        var fittings = new Dictionary<SpareFont, Fitting>();
        Fitting By(SpareFont spare, char c)
        {
            if (spare == null) return null;
            if (!fittings.TryGetValue(spare, out var fitting)) fittings[spare] = fitting = new Fitting(spare, capital, small, font.m_AtlasPadding, fades);
            return fitting.Has(c) ? fitting : null;
        }
        FindFonts();
        var chinese = known.Chinese ? ForChinese() : null;
        // The first of the spare fonts that has it, but Chinese signs all from one font if possible: M PLUS has only those that Japanese uses too.
        Fitting With(char c) => (IsSquare(c, known.Chinese) && !IsHangul(c) ? By(chinese, c) : null)
            ?? _forAll.Concat(IsSquare(c, false) ? _forChinese : new string[0]).Select(f => By(Spare(f), c)).FirstOrDefault(f => f != null);

        // Signs that are there already, but in the form for another language: those only have to point at the new drawing.
        if (!Signs.TryGetValue(font.Pointer, out var signs)) Signs[font.Pointer] = signs = new();
        var there = new Dictionary<char, TMP_Character>();
        if (letters.Any(c => signs.ContainsKey((c, !known.Chinese))))
            for (int i = 0; i < font.m_CharacterTable.Count; i++)
                if (font.m_CharacterTable[i] is { } c && c.unicode <= char.MaxValue && signs.ContainsKey(((char)c.unicode, !known.Chinese))) there[(char)c.unicode] = c;
        if (!Sheets.TryGetValue(font.Pointer, out var sheet) || sheet.Number >= font.m_AtlasTextures.Length || font.m_AtlasTextures[sheet.Number]?.Pointer != sheet.Texture.Pointer) sheet = null;

        var done = new List<char>();
        foreach (var c in letters)
        {
            if (With(c) is not { } match) continue;
            bool square = IsSquare(c, known.Chinese);
            var d = match.Draw(c, square);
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
            if (there.TryGetValue(c, out var before)) PointAt(before, glyph);
            else font.m_CharacterTable.Add(new TMP_Character(c, glyph));
            if (square) signs[(c, known.Chinese)] = glyph;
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

    /// <summary>Gives a letter another drawing.</summary>
    private static void PointAt(TMP_Character letter, Glyph glyph)
    {
        if (letter.m_GlyphIndex == glyph.index) return;
        letter.m_GlyphIndex = glyph.index;
        letter.m_Glyph = glyph;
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
