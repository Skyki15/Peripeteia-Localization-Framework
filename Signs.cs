using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace LocalizationFramework;

/// <summary>
/// The signs and screens in the levels: 3D letters (TextMesh). The engine builds them when something is written on a sign and never
/// looks at the text again, so a sign can't be swapped only while it is drawn, like everything else. It keeps its translation, and the
/// mod remembers the English. Nothing notices: the game only writes on its signs, it doesn't read them, and its saves leave them out.
/// </summary>
internal static class Signs
{
    private sealed class Sign
    {
        public string English, Written; // what the game wants there, and what stands there
        public int Size;                // how the letters were before
        public float Scale;
        public FontStyle Style;
        public bool Finer;
    }

    /// <summary>By the number of the object. A level that is loaded again can bring the same numbers back, with the English texts.</summary>
    private static readonly Dictionary<int, Sign> Known = new();
    /// <summary>Smaller letters, for a line that would be too wide: the engine counts them in dots.</summary>
    private static readonly Regex SizeTag = new("<size=([0-9]{1,3})>", RegexOptions.CultureInvariant);
    private const int MoreDots = 4;
    private const char LastOfTheFont = '\u017F';
    private static bool _own;

    /// <summary>The game writes on a sign. Returns what has to stand there instead.</summary>
    public static string Write(TextMesh mesh, string text)
    {
        if (_own || Language.Words == null) return text;
        if (Known.Count == 0 && !Words.HasWord(text)) return text; // the numbers in the inventory are made the same way
        return Translate(mesh, text);
    }

    /// <summary>A level has been loaded, or another language chosen (again): goes over all the signs there are.</summary>
    public static void Look(bool again)
    {
        if (_own || Language.Words == null && Known.Count == 0) return;
        _own = true;
        try
        {
            var gone = new HashSet<int>(Known.Keys);
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<TextMesh>()))
            {
                var mesh = o.TryCast<TextMesh>();
                if (mesh is null) continue;
                int id = mesh.GetInstanceID();
                gone.Remove(id);
                string there = mesh.text, text = there;
                if (Known.TryGetValue(id, out var sign))
                {
                    bool same = there == sign.Written;
                    if (same && !again) continue;
                    Known.Remove(id);
                    if (same)
                    {
                        text = sign.English;
                        if (sign.Finer) (mesh.fontStyle, mesh.fontSize, mesh.characterSize) = (sign.Style, sign.Size, sign.Scale);
                    }
                }
                if (Language.Words != null) text = Translate(mesh, text);
                if (text != there) mesh.text = text;
            }
            foreach (int id in gone) Known.Remove(id);
        }
        catch (Exception e) { Util.Warn("signs", e); }
        finally { _own = false; }
    }

    private static string Translate(TextMesh mesh, string english)
    {
        var other = Words.HasWord(english) ? Language.SignWords.Of(english) ?? Language.Words.Of(english) : null;
        int id = mesh.GetInstanceID();
        if (!Known.TryGetValue(id, out var sign))
        {
            if (other == null) return english;
            Known[id] = sign = new Sign { Size = mesh.fontSize, Scale = mesh.characterSize, Style = mesh.fontStyle };
        }
        sign.English = english;
        if (other == null) return sign.Written = english; // a countdown writes numbers on the same sign
        Shown.Count("sign", english, other);
        if (!sign.Finer && other.Any(c => c > LastOfTheFont && char.IsLetter(c))) DrawFiner(mesh, sign);
        return sign.Written = sign.Finer ? SizeTag.Replace(other, m => $"<size={int.Parse(m.Groups[1].Value) * MoreDots}>") : other;
    }

    /// <summary>
    /// The signs' font has the letters of western and central Europe. Others come from Windows' fonts, and their lines are thinner. A
    /// screen only shows what is three quarters black: with the few dots these letters are made of (22 for the height), half of a
    /// Japanese sign would be gone. So such a sign gets bold letters of four times as many dots, as large as before.
    /// </summary>
    private static void DrawFiner(TextMesh mesh, Sign sign)
    {
        sign.Finer = true;
        var words = Language.Words;
        var font = mesh.font;
        if (words.Asian) AsianText.Prefer(font, words);
        mesh.fontStyle = words.Asian ? FontStyle.Bold : sign.Style | FontStyle.Bold; // no slanted Japanese signs
        mesh.fontSize = (sign.Size > 0 ? sign.Size : font.fontSize) * MoreDots;
        mesh.characterSize = sign.Scale / MoreDots;
    }
}
