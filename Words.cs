using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalizationFramework;

/// <summary>
/// The words of one language: reads its text files and finds the translation of what the game is about to show.
/// It knows nothing about the game or Unity, so it can be tested on its own.
/// </summary>
internal sealed class Words
{
    /// <summary>A line with gaps, like "Press {key} to pick up {item}".</summary>
    private sealed class Pattern
    {
        public Regex Fits;
        public List<string> Gaps;
        public string Translation;
        public int Weight; // how much of it is fixed text: the most exact pattern is tried first
    }

    private static readonly Regex Gap = new(@"\{([A-Za-z][A-Za-z0-9_]*)\}", RegexOptions.CultureInvariant);
    private const int MaxDepth = 4, MaxCache = 5000, MostLinesTogether = 12, ShortestStart = 8;
    private const string CutOff = "[...]";
    /// <summary>A space at which no line may end.</summary>
    public const char FixedSpace = '\u00A0';

    private readonly Dictionary<string, string> _whole = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _untranslated = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Pattern> _patterns = new();
    private readonly Dictionary<string, string> _cache = new();
    private int _letters, _kana, _hangul, _signs, _spaced, _close;

    /// <summary>Lines that can't be used, in words for whoever wrote the file.</summary>
    public readonly List<string> Problems = new();
    /// <summary>All letters in the translations that aren't plain English ones.</summary>
    public readonly HashSet<char> SpecialLetters = new();
    /// <summary>Japanese, Korean or Chinese: their signs fill a whole square and are in none of the game's fonts.</summary>
    public bool Asian => 4 * (_kana + _hangul + _signs) > _letters;
    /// <summary>Chinese and Japanese share many signs, but only Japanese is written with kana between them.</summary>
    public bool Chinese => Asian && _signs > 10 * (_kana + _hangul);
    public bool Japanese => Asian && !Chinese && _kana > _hangul;
    public bool Korean => Asian && !Chinese && _hangul > _kana;
    /// <summary>French: "Qui es-tu ?", with a space before ? ! and :.</summary>
    public bool Spaced => _spaced > _close;
    /// <summary>Spanish: "¿Quién eres?", with a mark in front of the question as well.</summary>
    public bool Opening => SpecialLetters.Contains('¿');
    /// <summary>Called once for every text that has no translation yet.</summary>
    public Action<string> Missing;

    public int Count => _whole.Count;
    public int PatternCount => _patterns.Count;

    /// <summary>Reads one file: a line is "English text = translation", # starts a comment, \n stands for a line break.</summary>
    public void Read(string file, IEnumerable<string> lines)
    {
        int number = 0;
        foreach (var raw in lines)
        {
            number++;
            var line = raw.Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line[0] == '#') continue;
            int at = line.IndexOf(" = ", StringComparison.Ordinal);
            if (at < 0 && line.EndsWith(" =", StringComparison.Ordinal)) at = line.Length - 2;
            if (at <= 0)
            {
                Problems.Add($"{file}, line {number}: there is no \" = \" between the English text and the translation");
                continue;
            }
            var english = Plain(Breaks(line[..at]));
            var translation = at + 3 <= line.Length ? Breaks(line[(at + 3)..].Trim()) : "";
            if (translation.Length == 0)
            {
                _untranslated.Add(Numberless(english));
                continue;
            }
            foreach (var c in Gap.Replace(translation, ""))
            {
                if (c > '~') SpecialLetters.Add(c);
                if (char.IsLetter(c)) _letters++;
                if (c is >= '\u3041' and <= '\u30FA') _kana++;
                else if (IsHangul(c)) _hangul++;
                else if (c is >= '\u4E00' and <= '\u9FFF') _signs++;
            }
            for (int i = 1; i < translation.Length; i++)
                if ("?!:".IndexOf(translation[i]) < 0) { }
                else if (translation[i - 1] == FixedSpace) _spaced++;
                else if (char.IsLetter(translation[i - 1])) _close++;
            if (Gap.IsMatch(english)) AddPattern(file, number, english, translation);
            else if (_whole.TryGetValue(english, out var other) && other != translation)
                Problems.Add($"{file}, line {number}: \"{Short(english)}\" has a different translation further up, that one is used");
            else _whole[english] = translation;
        }
        _patterns.Sort((a, b) => b.Weight.CompareTo(a.Weight));
        _cache.Clear();
    }

    private void AddPattern(string file, int number, string english, string translation)
    {
        var gaps = new List<string>();
        var regex = new StringBuilder("^");
        int from = 0, weight = 0;
        foreach (Match m in Gap.Matches(english))
        {
            // A gap never goes over the end of a line. At the start of a line it holds a name, not half a sentence:
            // "{gun} Mag" shouldn't catch "They say it has a very large mag".
            regex.Append(Fixed(english[from..m.Index])).Append(m.Index == 0 ? @"((?:\S+ ){0,4}?\S+?)" : @"([^\n]+?)");
            weight += m.Index - from;
            from = m.Index + m.Length;
            gaps.Add(m.Groups[1].Value);
        }
        regex.Append(Fixed(english[from..])).Append('$');
        weight += english.Length - from;
        var unknown = Gap.Matches(translation).Select(m => m.Groups[1].Value).FirstOrDefault(g => !gaps.Contains(g));
        if (unknown != null || weight == 0)
        {
            Problems.Add(unknown != null
                ? $"{file}, line {number}: {{{unknown}}} is in the translation, but not in the English text"
                : $"{file}, line {number}: there is no text next to the {{}}");
            return;
        }
        _patterns.Add(new Pattern
        {
            Fits = new Regex(regex.ToString(), RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
            Gaps = gaps, Translation = translation, Weight = weight
        });
    }

    /// <summary>The translation of a text, or null if there is none (then the English one stays).</summary>
    public string Of(string text)
    {
        if (!HasLetter(text)) return null;
        if (_cache.TryGetValue(text, out var known)) return known;
        var missed = new List<string>();
        var found = HasWord(text) ? Find(text, 0, missed) : Exactly(text);
        if (_cache.Count >= MaxCache) _cache.Clear();
        _cache[text] = found;
        foreach (var m in missed)
            if (!_untranslated.Contains(Numberless(m))) Missing?.Invoke(m);
        return found;
    }

    /// <summary>Only the whole text, no patterns, and nothing is reported as missing.</summary>
    public string Exactly(string text) =>
        HasLetter(text) && _whole.TryGetValue(Plain(text), out var hit) ? Framed(text, hit) : null;

    private string Find(string text, int depth, List<string> missed)
    {
        if (_whole.TryGetValue(Plain(text), out var hit)) return Framed(text, hit);
        if (text.TrimEnd().EndsWith(CutOff, StringComparison.Ordinal)) return Shortened(text); // not listed: the whole entry is
        if (depth < MaxDepth)
        {
            var found = ByPattern(text, depth, missed) ?? ByLine(text, depth, missed) ?? WithoutEnd(text, depth, missed);
            if (found != null) return found;
        }
        missed.Add(text.Trim());
        return null;
    }

    /// <summary>The diary's list shows the start of every entry: "Where am I? What is this ditch? Nee [...]".</summary>
    private string Shortened(string text)
    {
        var start = Plain(text)[..^CutOff.Length].TrimEnd();
        if (start.Length < ShortestStart) return null;
        string other = null;
        int sure = int.MaxValue; // two entries can start alike in English: then only what their translations have in common is certain
        foreach (var (english, translation) in _whole)
        {
            if (!english.StartsWith(start, StringComparison.OrdinalIgnoreCase)) continue;
            var next = Plain(translation);
            other ??= next;
            if (next != other) sure = Math.Min(sure, Alike(next, other));
        }
        if (other == null) return null;
        int fits = 0; // Japanese, Chinese and Korean signs are twice as wide as other letters
        for (int width = 0; fits < other.Length && (width += IsAsian(other[fits]) ? 2 : 1) <= start.Length; fits++) { }
        if (sure >= ShortestStart) fits = Math.Min(fits, sure);
        if (fits == other.Length) return Framed(text, other);
        int end = other.LastIndexOf(' ', fits); // between two words, and not longer than the English one; Japanese and Chinese have no spaces
        return Framed(text, other[..(end < fits / 2 || IsAsian(other[fits]) && !IsHangul(other[fits]) ? fits : end)] + " " + CutOff);
    }

    /// <summary>How many letters two texts have in common at the start.</summary>
    private static int Alike(string a, string b)
    {
        int n = 0;
        while (n < a.Length && n < b.Length && a[n] == b[n]) n++;
        return n;
    }

    /// <summary>"Press F to pick up Beer": the line with gaps that fits, with the translated words in the gaps.</summary>
    private string ByPattern(string text, int depth, List<string> missed)
    {
        var tidy = Tidy(text);
        foreach (var p in _patterns)
        {
            var m = p.Fits.Match(tidy);
            if (!m.Success) continue;
            return Framed(text, Gap.Replace(p.Translation, g =>
            {
                var value = m.Groups[p.Gaps.IndexOf(g.Groups[1].Value) + 1].Value;
                if (!HasWord(value)) return value;
                // Keys and calibres ("Mouse0", "9x19mm") are nothing to translate: not for the list of missing texts.
                return Find(value, depth + 1, value.Any(char.IsDigit) ? new List<string>() : missed) ?? value;
            }));
        }
        return null;
    }

    /// <summary>Several texts under each other, like a name, a description and a prompt: each on its own.</summary>
    private string ByLine(string text, int depth, List<string> missed)
    {
        var lines = text.Split('\n');
        if (lines.Length < 2) return null;
        var missedHere = new List<string>();
        var done = new List<string>();
        bool any = false;
        for (int i = 0; i < lines.Length;)
        {
            // Lines that belong together (a description with line breaks) first, the longest piece wins.
            int taken = 0;
            for (int n = Math.Min(lines.Length - i, MostLinesTogether); n > 1 && taken == 0; n--)
            {
                var piece = string.Join("\n", lines, i, n);
                if (!HasWord(piece) || !_whole.TryGetValue(Plain(piece), out var hit)) continue;
                done.Add(Framed(piece, hit));
                taken = n;
            }
            if (taken == 0)
            {
                var line = HasWord(lines[i]) ? Find(lines[i], depth + 1, missedHere) : null;
                done.Add(line ?? lines[i]);
                any |= line != null;
                taken = 1;
            }
            else any = true;
            i += taken;
        }
        if (!any) return null; // nothing known: listed as one text, not line by line
        missed.AddRange(missedHere);
        return string.Join("\n", done);
    }

    /// <summary>"Beer." or "Money:" when only the word itself is in the files.</summary>
    private string WithoutEnd(string text, int depth, List<string> missed)
    {
        var trimmed = text.TrimEnd();
        if (trimmed.Length < 3 || trimmed.IndexOf('\n') >= 0 || ".:!?".IndexOf(trimmed[^1]) < 0) return null;
        // The inventory puts a dot behind every name, also behind "Juice?" and "Oh God...": those have to be known as they are.
        if (!char.IsLetterOrDigit(trimmed[^2]) && (trimmed[^1] != '.' || !_whole.ContainsKey(Plain(trimmed[..^1])))) return null;
        var word = Find(trimmed[..^1], depth + 1, new List<string>());
        if (word == null) return null;
        char mark = trimmed[^1];
        if (mark == '.' && word.Length > 0 && ".?!…。？！".IndexOf(word[^1]) >= 0) return word + text[trimmed.Length..]; // it has its end already
        if (word.Length > 0 && (IsAsian(word[^1]) && !IsHangul(word[^1]) || Chinese && word[^1] > '~')) mark = "。：！？"[".:!?".IndexOf(mark)];
        if (Opening && mark is '?' or '!' && "¿¡".IndexOf(word.TrimStart().FirstOrDefault()) < 0)
            word = word.Insert(word.Length - word.TrimStart().Length, mark == '?' ? "¿" : "¡");
        return word + (Spaced && mark != '.' ? FixedSpace.ToString() : "") + mark + text[trimmed.Length..];
    }

    private static bool IsAsian(char c) => c >= '\u2E80';
    /// <summary>Korean letters. That language has spaces between its words and ends its sentences with . ! ? like English.</summary>
    private static bool IsHangul(char c) => c is >= '\uAC00' and <= '\uD7A3';

    /// <summary>
    /// For the font White Rabbit (dialogues, prompts, HUD), which draws « and » like ": straight marks stand close to the words in French too.
    /// </summary>
    public static string Straight(string text) =>
        text.IndexOf(FixedSpace) < 0 ? text : text.Replace("«" + FixedSpace, "\"").Replace(FixedSpace + "»", "\"");
    /// <summary>What the game calls the font White Rabbit; some menus have a second and a third version of it.</summary>
    public const string WhiteRabbit = "whitrabt";

    /// <summary>One space instead of any line breaks and spaces in a row, none at the ends: how the texts are compared.</summary>
    public static string Plain(string text)
    {
        var sb = new StringBuilder(text.Length);
        bool space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
            if (space) sb.Append(' ');
            space = false;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>For the list of missing texts: a countdown is one text, not one for every second.</summary>
    public static string Numberless(string text) => Regex.Replace(Plain(text), @"\d+", "#");

    /// <summary>Like Plain, but the ends of the lines stay.</summary>
    private static string Tidy(string text) => string.Join("\n", text.Trim().Split('\n').Select(Plain));

    /// <summary>A fixed piece of a line with gaps: any empty space in it fits any other.</summary>
    private static string Fixed(string text) => Regex.Replace(Regex.Escape(text), @"(\\ )+", @"\s+");

    /// <summary>The translation with the same empty space around it as the English text (the menus use it for the layout).</summary>
    private static string Framed(string text, string translation)
    {
        int start = 0, end = text.Length;
        while (start < end && char.IsWhiteSpace(text[start])) start++;
        while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
        return start == 0 && end == text.Length ? translation : text[..start] + translation + text[end..];
    }

    private static bool HasLetter(string text) => text != null && text.Any(char.IsLetter);

    /// <summary>There is something to translate: two letters next to each other.</summary>
    public static bool HasWord(string text)
    {
        if (text == null) return false;
        for (int i = 1; i < text.Length; i++)
            if (char.IsLetter(text[i]) && char.IsLetter(text[i - 1])) return true;
        return false;
    }

    /// <summary>A text as a line for a language file.</summary>
    public static string AsLine(string english) => english.Replace("\r", "").Replace("\n", "\\n") + " = ";

    private static string Breaks(string text) => text.Replace("\\n", "\n");
    private static string Short(string text) => text.Length <= 40 ? text : text[..40] + "...";
}
