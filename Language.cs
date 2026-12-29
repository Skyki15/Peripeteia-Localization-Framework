using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LocalizationFramework;

/// <summary>The language in use, its files, and the list of texts that still need a translation.</summary>
internal static class Language
{
    public const string English = "English";
    private const string NewTexts = "_new texts.txt", NameFile = "name.txt", FontFileName = "font.txt", SignsFile = "signs.txt";
    private const int MostNewTexts = 3000;

    public static readonly string Root = Path.Combine(Path.GetDirectoryName(typeof(Language).Assembly.Location) ?? ".", "Languages");

    private static readonly Dictionary<string, string> Names = new(); // stays above All, which needs it

    /// <summary>English and the languages there were when the game started.</summary>
    public static readonly string[] All = Available();

    /// <summary>Null while the game stays English.</summary>
    public static Words Words { get; private set; }

    /// <summary>
    /// The words of the signs in the levels (the file "signs.txt"), apart from the others: on a sign "OPEN" says how a door is, in a
    /// prompt what to do. Null while the game stays English.
    /// </summary>
    public static Words SignWords { get; private set; }

    /// <summary>The folder of the language in use. Null while the game stays English.</summary>
    public static string Folder { get; private set; }

    /// <summary>The font the language wants for its notes: the first line of the "font.txt" in its folder. Null if it has none.</summary>
    public static string NotesFont { get; private set; }

    private static readonly HashSet<string> Listed = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<string> Fresh = new();
    private static long _nextSave;

    /// <summary>What a language calls itself (Deutsch, 日本語): the first line of the "name.txt" in its folder, or else the folder's name.</summary>
    public static string NameOf(string language)
    {
        if (Names.TryGetValue(language, out var name)) return name;
        name = FirstLine(Path.Combine(Root, language, NameFile)) ?? language;
        return Names[language] = name.Length > 30 ? name[..30] : name;
    }

    /// <summary>The first line of a file that isn't empty. Null if there is none.</summary>
    private static string FirstLine(string file)
    {
        try { return File.Exists(file) ? File.ReadLines(file).Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>English, and every folder in "Languages" (the folder "English" only holds the flag), in the order of their own names.</summary>
    public static string[] Available()
    {
        var folders = Directory.Exists(Root) ? Directory.GetDirectories(Root).Select(Path.GetFileName) : Enumerable.Empty<string>();
        return new[] { English }.Concat(folders.Where(f => !f.Equals(English, StringComparison.OrdinalIgnoreCase)).OrderBy(NameOf, StringComparer.OrdinalIgnoreCase)).ToArray();
    }

    public static void Load(string name)
    {
        SaveNewTexts();
        Words = SignWords = null;
        Folder = NotesFont = null;
        Listed.Clear();
        if (name.Equals(English, StringComparison.OrdinalIgnoreCase))
        {
            Plugin.L.LogInfo("Language: English (the game's own texts)");
            return;
        }
        try
        {
            Folder = Path.Combine(Root, name);
            NotesFont = FirstLine(Path.Combine(Folder, FontFileName));
            var files = Directory.GetFiles(Folder, "*.txt").Where(f => Path.GetFileName(f).ToLowerInvariant() is not (NameFile or FontFileName))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
            var words = new Words { Missing = AddNewText };
            var signs = new Words(); // what is missing here is looked for in the others, which report it
            foreach (var file in files)
            {
                var its = Path.GetFileName(file);
                (its.Equals(SignsFile, StringComparison.OrdinalIgnoreCase) ? signs : words).Read(its, File.ReadAllLines(file));
            }
            Words = words;
            SignWords = signs;
            Plugin.L.LogInfo($"Language: {name}, {words.Count} texts and {words.PatternCount} lines with gaps from {files.Length} files, {signs.Count + signs.PatternCount} texts for signs" +
                (words.SpecialLetters.Count == 0 ? "" : ", special letters: " + string.Join(" ", words.SpecialLetters.OrderBy(c => c))));
            var problems = signs.Problems.Concat(words.Problems).ToArray();
            foreach (var problem in problems.Take(20)) Plugin.L.LogWarning(problem);
            if (problems.Length > 20) Plugin.L.LogWarning($"... and {problems.Length - 20} more lines that can't be used");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Plugin.L.LogError($"The files of \"{name}\" can't be read, so the game stays English: {e.Message}");
        }
    }

    private static void AddNewText(string text)
    {
        if (text.Contains(" = ") || text.StartsWith('#')) return; // couldn't be read back from the file
        if (!Plugin.ListNewTexts.Value || Listed.Count >= MostNewTexts || !Listed.Add(Words.Numberless(text))) return;
        Fresh.Add(Words.AsLine(text));
    }

    /// <summary>Now and then while playing: adds what is new to the list (what's in it already is never touched).</summary>
    public static void Tick()
    {
        if (Fresh.Count == 0 || Environment.TickCount64 < _nextSave) return;
        _nextSave = Environment.TickCount64 + 15000;
        SaveNewTexts();
    }

    private static void SaveNewTexts()
    {
        if (Fresh.Count == 0 || Folder == null) return;
        try
        {
            var file = Path.Combine(Folder, NewTexts);
            if (!File.Exists(file))
                Fresh.InsertRange(0, new[]
                {
                    "# Texts the game has shown that have no translation yet. The mod adds them while you play.",
                    "# Write the translation behind the = and it is used from the next start on.", ""
                });
            File.AppendAllLines(file, Fresh);
        }
        catch (Exception e) { Util.Warn("new texts", e); }
        Fresh.Clear();
    }
}
